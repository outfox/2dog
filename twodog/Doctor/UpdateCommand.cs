namespace twodog.cli;

/// <summary>
/// `2dog update`: brings a project's 2dog packages to the versions of the running tool. Literal versions left in
/// host csprojs move to the root Directory.Build.props first, then the props block and the game project's
/// Godot.NET.Sdk are set in lockstep; the tool never downgrades and never runs a git write.
/// </summary>
internal static class UpdateCommand
{
    /// <summary>Tests inject a fake runner for git, workload commands and restore.</summary>
    internal static IProcessRunner Runner { get; set; } = ProcessRunner.Default;

    public static int Run(ParsedCommand cmd, Report report)
    {
        var interactive = !cmd.NoInteractive && Tui.CanPrompt;
        var options = new ScaffoldOptions { ProjectPath = cmd.Options.ProjectPath };
        var project = ScaffoldCommand.Open(options);
        if (interactive)
        {
            Tui.Header();
            Tui.ShowProject(project);
        }

        if (!cmd.AllowDirty) RefuseDirtyTree(project.Dir);

        var model = ProjectModel.Load(project.Dir);
        var current = ProjectVersions.Current(model);
        RefuseDowngrade(current);

        var plan = new List<PlannedAction>();
        var warnings = new List<string>();
        // A host may be newer than the game; the shared versions (ASP.NET Core) must serve it too.
        var major = cmd.Options.DotNet ?? model.NewestDotNetMajor;
        PlanMigrations(plan, model);
        PlanEngineReferences(plan, model);
        if (cmd.Options.DotNet is { } target) PlanDotNet(plan, warnings, model, target);
        ScaffoldCommand.PlanRootBuildProps(plan, project.Dir, major);
        PlanPropsValues(plan, model, current, major, retarget: cmd.Options.DotNet is not null);
        PlanGodotSdk(plan, model, warnings);
        PlanGameBindings(plan, model);

        var hasProjectChanges = plan.Count > 0;
        var workloads = Workload.For(model.Hosts.Select(h => h.Kind)).ToList();
        foreach (var workload in workloads)
        {
            var install = cmd.Options.InstallRequested(workload) || cmd.Options.UpdateWorkloads;
            if (install)
                plan.Add(new PlannedAction($"check {workload.Id} and install if requested", ActionKind.Workload,
                    () => Workloads.EnsureInstalled(workload, project.Dir, install,
                        interactive ? Tui.OfferWorkloadInstall : null, Runner)));
        }

        // After the installations: `dotnet workload update` covers every installed workload, whatever the hosts.
        if (cmd.Options.UpdateWorkloads)
            plan.Add(new PlannedAction($"update installed workloads ({Workloads.UpdateCommand})", ActionKind.Workload,
                () => Workloads.Update(project.Dir, Runner)));
        else if (interactive && cmd.Options.Restore && workloads.Count > 0)
            plan.Add(new PlannedAction("offer updates for installed workloads", ActionKind.Workload,
                () => Workloads.Update(project.Dir, Runner, Tui.OfferWorkloadUpdate)));

        if (hasProjectChanges && cmd.Options.Restore)
            plan.Add(new PlannedAction("dotnet restore", ActionKind.Restore, () => Restore(project)));

        var result = ScaffoldCommand.Apply(plan, warnings, [], cmd.Options.DryRun,
            interactive ? Tui.ConfirmPlan : null,
            () => [("2dog doctor", "check the project after the update")],
            () => Out.Info("[green]Updated.[/] Run [bold]2dog doctor[/] to check the project."));
        JsonReport.Describe(report, project, [], result);
        return result.ExitCode;
    }

    /// <summary>cargo-fix style: an update rewrites tracked files, so it wants a clean tree to diff against.</summary>
    private static void RefuseDirtyTree(string projectDir)
    {
        ProcessResult status;
        try
        {
            status = Runner.Run(new ProcessRequest("git", ["status", "--porcelain", "--untracked-files=no"], projectDir,
                TimeSpan.FromSeconds(30)), Cancellation.Token);
        }
        catch (ToolException)
        {
            Out.Verbose("git not found - skipping the working tree check");
            return;
        }

        if (!status.Ok)
        {
            Out.Verbose("not a git repository - skipping the working tree check");
            return;
        }

        if (status.Output.Any(l => l.Trim().Length > 0))
            throw new ToolException("the git working tree has uncommitted changes - commit or stash them so the " +
                                    "update is easy to review, or pass --allow-dirty");
    }

    /// <summary>The engine, natives and Godot line follow the tool; a newer companion is kept instead (see Targets).</summary>
    private static void RefuseDowngrade(Dictionary<string, PackageVersion> current)
    {
        foreach (var (name, value) in PropsPatcher.ToolValues.Take(3))
        {
            if (!current.TryGetValue(name, out var have) || PackageVersion.Parse(value) is not { } tool || have <= tool) continue;
            // `dnx 2dog` resolves stable releases only: a prerelease project names the tool it needs.
            throw new ToolException($"the project already uses {name} {have}, newer than this tool's {tool} - " +
                                    (have.IsPrerelease ? $"run a tool at least as new: dnx 2dog@{current.GetValueOrDefault("TwoDogVersion") ?? have} update"
                                        : "run the newest tool instead: dnx 2dog update"));
        }
    }

    private static void PlanMigrations(List<PlannedAction> plan, ProjectModel model)
    {
        foreach (var csproj in model.HostCsprojs.Concat(model.GameCsprojPath is { } game ? [game] : []))
        {
            var (newText, changes) = VersionRewriter.Migrate(csproj);
            if (newText == null) continue;
            var relative = Path.GetRelativePath(model.Dir, csproj).Replace('\\', '/');
            plan.Add(new PlannedAction($"switch {relative} to the shared version properties ({changes.Count} reference(s))",
                ActionKind.Patch, () => MsBuildXml.Write(csproj, newText)));
        }
    }

    private static void PlanEngineReferences(List<PlannedAction> plan, ProjectModel model)
    {
        var doublePrecision = BuildSettings.IsDouble(model.Dir);
        foreach (var csproj in model.HostCsprojs)
        {
            if (CsprojPatcher.MissingEngineFor(MsBuildXml.Load(csproj)) is not { } neutral) continue;
            var relative = Path.GetRelativePath(model.Dir, csproj).Replace('\\', '/');
            plan.Add(new PlannedAction($"add 2dog.engine to {relative} ({neutral} no longer brings it)", ActionKind.Patch, () =>
            {
                // Re-read: the version migration may have rewritten the same file earlier in the plan.
                if (CsprojPatcher.PatchEngineReference(csproj, doublePrecision) is { } text) MsBuildXml.Write(csproj, text);
            }));
        }
    }

    /// <summary>
    /// `--dotnet N`: the game, every host and the hosts' own SDK pins move together, so no host ends up older than
    /// the game. The root global.json is the user's: a pin that cannot build N is reported.
    /// </summary>
    private static void PlanDotNet(List<PlannedAction> plan, List<string> warnings, ProjectModel model, int major)
    {
        var files = model.HostCsprojs.Prepend(model.GameCsprojPath).OfType<string>()
            .Concat(model.Hosts.Select(h => Path.Combine(model.Dir, h.Folder, "global.json")).Where(File.Exists));
        foreach (var path in files)
        {
            var text = File.ReadAllText(path);
            if (DotNet.Retarget(text, major) == text) continue;
            var relative = Path.GetRelativePath(model.Dir, path).Replace('\\', '/');
            // Re-read at apply time: earlier steps of the plan may rewrite the same csproj.
            plan.Add(new PlannedAction($"retarget {relative} to .NET {major}", ActionKind.Patch, () => DotNet.RetargetFile(path, major)));
        }

        if (DotNet.RootPinWarning(model.RootGlobalJsonText, major) is { } pin) warnings.Add(pin);
        warnings.AddRange(DotNet.Caveats(major, model.Hosts.Select(h => h.Kind)));
    }

    /// <summary>
    /// The values the block should hold: the tool's for the project's .NET major, except that a companion (Avalonia,
    /// Windows App SDK, ASP.NET Core, Qt Bridge) the project already has at a newer version keeps it - a migrated
    /// literal must never go backwards. A floating tool value ("10.0.*") that already admits the project's version
    /// replaces it. Only a --dotnet move takes ASP.NET Core, which ships per .NET major, to the other major.
    /// </summary>
    internal static List<(string Name, string Value)> Targets(Dictionary<string, PackageVersion> current, ProjectModel model,
        int major = DotNet.Default, bool retarget = false) =>
        PropsPatcher.ToolValuesFor(major).Select(v => (v.Name, Kept(v, current, major, retarget) ?? v.Value)).ToList();

    private static string? Kept((string Name, string Value) tool, Dictionary<string, PackageVersion> current, int major, bool retarget) =>
        current.TryGetValue(tool.Name, out var have)
        && !(retarget && tool.Name == "TwoDogAspNetCoreVersion" && have.Major != major)
        && (ToolVersions.Floor(tool.Value) is { } floor
            ? have > floor && !ToolVersions.Admits(tool.Value, have)
            : ToolVersions.CompareNuGet(have.ToString(), tool.Value) > 0)
            ? have.ToString()
            : null;

    /// <summary>Shared with `2dog add`: an existing block follows the tool there too, so new hosts resolve.</summary>
    internal static void PlanPropsValues(List<PlannedAction> plan, ProjectModel model, Dictionary<string, PackageVersion> current,
        int major, bool retarget = false)
    {
        var path = Path.Combine(model.Dir, PropsPatcher.FileName);
        var values = Targets(current, model, major, retarget);
        // Without a block yet, the plan lists the move away from the literal versions the hosts carry today.
        var block = model.PropsValues.Count > 0
            ? model.PropsValues
            : current.ToDictionary(kv => kv.Key, kv => kv.Value.ToString());
        var changes = values
            .Where(v => !block.TryGetValue(v.Name, out var have) || have != v.Value)
            .Select(v => block.TryGetValue(v.Name, out var have) ? $"{v.Name} {have} -> {v.Value}" : $"{v.Name} {v.Value}")
            .ToList();
        if (changes.Count == 0) return;

        // The file may be created by an earlier step of this same plan, so the patch runs at apply time.
        plan.Add(new PlannedAction($"set {PropsPatcher.FileName}: {string.Join(", ", changes)}", ActionKind.Patch, () =>
        {
            if (PropsPatcher.SetValues(path, values) is { } text) MsBuildXml.Write(path, text);
        }));
    }

    private static void PlanGodotSdk(List<PlannedAction> plan, ProjectModel model, List<string> warnings)
    {
        if (model.GameCsprojPath is not { } game || model.GameCsprojText is not { } text) return;
        var current = VersionRewriter.GodotSdkVersion(text);
        var newText = VersionRewriter.SetGodotSdkVersion(text, ToolVersions.GodotSdkVersion);
        if (newText == null) return;

        plan.Add(new PlannedAction($"set {model.GameCsprojName} Sdk to Godot.NET.Sdk/{ToolVersions.GodotSdkVersion} (was {current})",
            ActionKind.Patch, () => MsBuildXml.Write(game, VersionRewriter.SetGodotSdkVersion(File.ReadAllText(game), ToolVersions.GodotSdkVersion)!)));

        if (VersionRewriter.GodotLineChangeWarning(current, ToolVersions.GodotSdkVersion) is { } warning)
            warnings.Add(warning);
    }

    private static void PlanGameBindings(List<PlannedAction> plan, ProjectModel model)
    {
        if (model.GameCsprojPath is not { } game || CsprojPatcher.PatchBindings(game) == null) return;
        plan.Add(new PlannedAction($"configure fork bindings in {model.GameCsprojName}", ActionKind.Patch, () =>
        {
            // Earlier actions may update package versions and the SDK in the same file.
            if (CsprojPatcher.PatchBindings(game) is { } text) MsBuildXml.Write(game, text);
        }));
    }

    private static void Restore(ProjectContext project)
    {
        var (solution, exists) = SolutionOps.Locate(project.Dir, project.BaseName);
        var target = exists ? Path.GetFileName(solution) : project.BaseName + ".csproj";
        var result = Runner.Run(ProcessRunner.Dotnet(project.Dir, $"restoring {target}", TimeSpan.FromMinutes(10),
            "restore", target), Cancellation.Token);
        if (result.Ok) return;
        BuildLogAnalyzer.ReportFailure(result, ProjectModel.Load(project.Dir));
        // Thrown, not warned: the new versions do not resolve, so the update failed even though the files are written.
        throw new ToolException("dotnet restore failed - the version files are updated; fix the restore and run 'dotnet restore' again");
    }
}
