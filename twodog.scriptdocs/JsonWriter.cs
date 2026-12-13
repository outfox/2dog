using System.Globalization;
using System.Text;

namespace twodog.ScriptDocs;

/// <summary>Minimal JSON writer; netstandard2.0 analyzers cannot rely on System.Text.Json being loadable.</summary>
internal sealed class JsonWriter
{
    private readonly StringBuilder _json = new();
    private bool _comma;

    public JsonWriter BeginObject(string? name = null) => Open(name, '{');

    public JsonWriter EndObject() => Close('}');

    public JsonWriter BeginArray(string name) => Open(name, '[');

    public JsonWriter EndArray() => Close(']');

    public JsonWriter Property(string name, string value)
    {
        Name(name);
        String(value);
        return this;
    }

    public JsonWriter Property(string name, bool value)
    {
        Name(name);
        _json.Append(value ? "true" : "false");
        return this;
    }

    public override string ToString() => _json.ToString();

    private JsonWriter Open(string? name, char bracket)
    {
        if (name is null)
            Separator();
        else
            Name(name);
        _json.Append(bracket);
        _comma = false;
        return this;
    }

    private JsonWriter Close(char bracket)
    {
        _json.Append(bracket);
        _comma = true;
        return this;
    }

    private void Name(string name)
    {
        Separator();
        String(name);
        _json.Append(':');
    }

    private void Separator()
    {
        if (_comma)
            _json.Append(',');
        _comma = true;
    }

    private void String(string value)
    {
        _json.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': _json.Append("\\\""); break;
                case '\\': _json.Append("\\\\"); break;
                case '\n': _json.Append("\\n"); break;
                case '\r': _json.Append("\\r"); break;
                case '\t': _json.Append("\\t"); break;
                default:
                    if (c < ' ')
                        _json.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else
                        _json.Append(c);
                    break;
            }
        }

        _json.Append('"');
    }
}
