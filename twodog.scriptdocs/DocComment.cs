using System;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace twodog.ScriptDocs;

/// <summary>A member's XML doc comment, read from its syntax and converted to Godot's doc BBCode.</summary>
internal sealed class DocComment
{
    private static readonly Regex Whitespace = new(@"\s+");
    private readonly XElement? _root;
    private readonly Func<string, string?> _resolveCref;

    private DocComment(XElement? root, Func<string, string?> resolveCref)
    {
        _root = root;
        _resolveCref = resolveCref;
    }

    public bool IsEmpty => _root is null;

    public bool InheritsDoc => _root?.Elements("inheritdoc").Any() == true && _root.Element("summary") is null;

    /// <summary>Reads the <c>///</c> or <c>/** */</c> comment above a declaration; the compiler's
    /// documentation mode does not matter.</summary>
    public static DocComment Read(ISymbol symbol, Func<string, string?> resolveCref)
    {
        foreach (var reference in symbol.DeclaringSyntaxReferences)
        {
            var node = reference.GetSyntax();
            // Fields share the doc comment of their declaration statement.
            if (node is VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax field })
                node = field;

            var text = CommentText(node.GetLeadingTrivia());
            if (text.Length == 0)
                continue;

            try
            {
                return new DocComment(XElement.Parse("<doc>" + text + "</doc>", LoadOptions.PreserveWhitespace), resolveCref);
            }
            catch (XmlException)
            {
                // Malformed XML still documents something: keep it as plain text.
                return new DocComment(new XElement("doc", new XElement("summary", text)), resolveCref);
            }
        }

        return new DocComment(null, resolveCref);
    }

    public string Section(string name) => _root?.Element(name) is { } element ? ToBbcode(element) : "";

    /// <summary>Text of a custom tag such as <c>&lt;deprecated&gt;</c>, or null when absent.</summary>
    public string? Tag(string name) => _root?.Element(name) is { } element ? ToBbcode(element) : null;

    public string Param(string name) =>
        _root?.Elements("param").FirstOrDefault(p => (string?)p.Attribute("name") == name) is { } element
            ? ToBbcode(element)
            : "";

    public (string Link, string Title)[] Links() =>
        _root?.Elements("seealso")
            .Select(e => ((string?)e.Attribute("href") ?? "", Collapse(e.Value).Trim()))
            .Where(l => l.Item1.Length > 0)
            .Select(l => (l.Item1, l.Item2.Length > 0 ? l.Item2 : l.Item1))
            .ToArray() ?? [];

    private static string CommentText(SyntaxTriviaList trivia)
    {
        var text = new StringBuilder();
        foreach (var piece in trivia)
        {
            var raw = piece.ToFullString();
            var kind = piece.Kind();
            if (kind is SyntaxKind.SingleLineDocumentationCommentTrivia
                || kind == SyntaxKind.SingleLineCommentTrivia && raw.StartsWith("///", StringComparison.Ordinal))
            {
                foreach (var line in raw.Split('\n'))
                {
                    var trimmed = line.TrimStart();
                    if (trimmed.StartsWith("///", StringComparison.Ordinal))
                        text.Append(trimmed.Substring(3)).Append('\n');
                }
            }
            else if (kind is SyntaxKind.MultiLineDocumentationCommentTrivia
                     || kind == SyntaxKind.MultiLineCommentTrivia && raw.StartsWith("/**", StringComparison.Ordinal))
            {
                var body = raw.Substring(3, Math.Max(0, raw.Length - 5));
                foreach (var line in body.Split('\n'))
                    text.Append(line.TrimStart().TrimStart('*')).Append('\n');
            }
        }

        return text.ToString().Trim();
    }

    private string ToBbcode(XElement element)
    {
        var writer = new BbcodeWriter();
        AppendNodes(writer, element);
        return writer.ToString();
    }

    private void AppendNodes(BbcodeWriter writer, XElement element)
    {
        foreach (var node in element.Nodes())
        {
            if (node is XText text)
                writer.Text(text.Value);
            else if (node is XElement child)
                AppendElement(writer, child);
        }
    }

    private void AppendElement(BbcodeWriter writer, XElement element)
    {
        switch (element.Name.LocalName)
        {
            case "para":
                writer.Break();
                AppendNodes(writer, element);
                writer.Break();
                break;
            case "br":
                writer.Break();
                break;
            case "c":
                writer.Raw(Code(element.Value));
                break;
            case "code":
                writer.CodeBlock(element.Value);
                break;
            case "b" or "strong":
                Wrap(writer, element, "b");
                break;
            case "i" or "em":
                Wrap(writer, element, "i");
                break;
            case "u":
                Wrap(writer, element, "u");
                break;
            case "paramref":
                writer.Raw("[param " + (string?)element.Attribute("name") + "]");
                break;
            case "typeparamref":
                writer.Raw(Code((string?)element.Attribute("name") ?? ""));
                break;
            case "see" or "seealso" or "a":
                AppendLink(writer, element);
                break;
            case "list":
                AppendList(writer, element);
                break;
            default:
                AppendNodes(writer, element);
                break;
        }
    }

    private void Wrap(BbcodeWriter writer, XElement element, string tag)
    {
        writer.Raw("[" + tag + "]");
        AppendNodes(writer, element);
        writer.Raw("[/" + tag + "]");
    }

    private void AppendLink(BbcodeWriter writer, XElement element)
    {
        var label = Collapse(element.Value).Trim();
        if ((string?)element.Attribute("langword") is { } langword)
        {
            writer.Raw(Code(langword));
        }
        else if ((string?)element.Attribute("href") is { } href)
        {
            writer.Raw("[url=" + href + "]" + Escape(label.Length > 0 ? label : href) + "[/url]");
        }
        else if ((string?)element.Attribute("cref") is { } cref)
        {
            if (label.Length > 0)
                writer.Text(label);
            else
                writer.Raw(_resolveCref(cref) ?? Code(CrefDisplay(cref)));
        }
        else
        {
            AppendNodes(writer, element);
        }
    }

    private void AppendList(BbcodeWriter writer, XElement list)
    {
        var numbered = (string?)list.Attribute("type") == "number";
        var index = 0;
        foreach (var item in list.Elements("item"))
        {
            writer.Break();
            writer.Raw(numbered ? ++index + ". " : "• ");
            if (item.Element("term") is { } term)
            {
                writer.Raw("[b]");
                AppendNodes(writer, term);
                writer.Raw("[/b]");
                if (item.Element("description") is not null)
                    writer.Raw(": ");
            }

            if (item.Element("description") is { } description)
                AppendNodes(writer, description);
            else if (item.Element("term") is null)
                AppendNodes(writer, item);
            writer.Break();
        }
    }

    internal static string CrefDisplay(string cref)
    {
        if (cref.Length > 2 && cref[1] == ':')
            cref = cref.Substring(2);
        var end = cref.IndexOfAny(['(', '{', '<']);
        return end >= 0 ? cref.Substring(0, end) : cref;
    }

    internal static string Escape(string text) => text.Replace("[", "[lb]");

    // Godot shows code spans verbatim up to the closing tag, so their text needs no escaping.
    private static string Code(string text) => "[code]" + Collapse(text) + "[/code]";

    private static string Collapse(string text) => Whitespace.Replace(text, " ");

    /// <summary>Builds BBCode paragraphs: collapses comment whitespace and keeps code blocks verbatim.</summary>
    private sealed class BbcodeWriter
    {
        private readonly StringBuilder _done = new();
        private readonly StringBuilder _paragraph = new();

        public void Text(string text)
        {
            text = Escape(Collapse(text));
            if (_paragraph.Length == 0 || _paragraph[_paragraph.Length - 1] == ' ')
                text = text.TrimStart();
            _paragraph.Append(text);
        }

        public void Raw(string bbcode) => _paragraph.Append(bbcode);

        public void Break()
        {
            var paragraph = _paragraph.ToString().Trim();
            _paragraph.Clear();
            if (paragraph.Length == 0)
                return;
            if (_done.Length > 0)
                _done.Append('\n');
            _done.Append(paragraph);
        }

        public void CodeBlock(string code)
        {
            Break();
            var lines = code.Replace("\r", "").Split('\n').SkipWhile(string.IsNullOrWhiteSpace).Reverse()
                .SkipWhile(string.IsNullOrWhiteSpace).Reverse().ToArray();
            var indent = lines.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart().Length)
                .DefaultIfEmpty(0).Min();
            _paragraph.Append("[codeblock]\n")
                .Append(string.Join("\n", lines.Select(l => l.Length >= indent ? l.Substring(indent) : l)))
                .Append("\n[/codeblock]");
            Break();
        }

        public override string ToString()
        {
            Break();
            return _done.ToString();
        }
    }
}
