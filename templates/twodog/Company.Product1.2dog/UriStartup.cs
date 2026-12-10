internal static class UriStartup
{
    internal static bool Prepare(string scheme, ref string[] args)
    {
        if (args is ["--register-uri"])
        {
            if (OperatingSystem.IsWindows())
                twodog.Engine.RegisterUriScheme(scheme, Environment.ProcessPath!);
            else
                Console.Error.WriteLine("Automatic URI registration requires Windows.");
            return false;
        }

        if (args is not ["--open-uri", ..])
            return true;

        if (args.Length != 2 || !twodog.Engine.DispatchUri(scheme, args[1]))
            return false;

        args = [];
        return true;
    }
}
