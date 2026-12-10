using System;
using System.IO;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace twodog;

public partial class Engine
{
    /// <summary>Raised synchronously on the thread that dispatches the URI.</summary>
    public static event Action<Uri>? UriOpened;

    /// <summary>Delivers an absolute URI for the expected scheme. Preserves its original string.</summary>
    public static bool DispatchUri(string scheme, string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.Scheme, scheme, StringComparison.OrdinalIgnoreCase))
            return false;

        UriOpened?.Invoke(uri);
        return true;
    }

    /// <summary>Handles desktop URI startup switches. Continue normal startup only when true is returned.</summary>
    public static bool PrepareUriStartup(string scheme, ref string[] args)
    {
        if (args is ["--register-uri"])
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("Automatic URI registration requires Windows.");
            var executable = Environment.ProcessPath;
            if (executable is null || string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Run the published host executable to register its URI scheme.");
            RegisterUriScheme(scheme, executable);
            return false;
        }

        if (args is not ["--open-uri", ..])
            return true;

        if (args.Length != 2 || !DispatchUri(scheme, args[1]))
            return false;

        args = [];
        return true;
    }

    /// <summary>Registers a desktop executable to receive --open-uri and the URL for the current Windows user.</summary>
    [SupportedOSPlatform("windows")]
    public static void RegisterUriScheme(string scheme, string executablePath)
    {
        if (!Uri.CheckSchemeName(scheme))
            throw new ArgumentException("Expected a URI scheme name.", nameof(scheme));
        if (!Path.IsPathFullyQualified(executablePath) || !File.Exists(executablePath))
            throw new ArgumentException("Expected the absolute path of an installed executable.", nameof(executablePath));

        using var protocol = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + scheme);
        protocol.SetValue("", "URL:" + scheme);
        protocol.SetValue("URL Protocol", "");
        using var command = protocol.CreateSubKey(@"shell\open\command");
        command.SetValue("", $"\"{executablePath}\" --open-uri \"%1\"");
    }
}
