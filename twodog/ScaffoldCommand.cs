using System.Text.RegularExpressions;

namespace twodog.cli;

/// <summary>
/// The one scaffolding engine behind `new` and `add`: plans a list of actions, then prints (--dry-run) or applies it.
/// </summary>
/// <remarks>
/// Only creates files or edits *.csproj / project.godot / *.sln(x) / Directory.Build.props / .gitignore in place; never
/// moves, renames or deletes, except the opt-in .sln-to-.slnx migration and the --rename fix for spaced names.
/// </remarks>
internal static class ScaffoldCommand
{

    /// <summary>
    /// Resolves what the run operates on: the project directory, its base name and the hosts it already has.
    /// Validated up front so the interactive layer can offer a sensible host selection before planning.
    /// </summary>
    public static ProjectContext Open(ScaffoldOptions options)
    {
        // No trailing separator: paths are compared and printed relative to this.
        var projectDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.ProjectPath ?? "."));
        var projectGodot = Path.Combine(projectDir, "project.godot");

        if (options.CreateProject)
        {
            if (File.Exists(projectGodot))
                throw new ToolException($"{projectDir} already holds a Godot project - use '2dog add' to add hosts to it");
            var name = Hosts.SanitizeName(options.NameOverride)
                       ?? throw new ToolException(options.NameOverride is null
                           ? "a project name is required to create a new project"
                           : $"'{options.NameOverride}' is not a usable project name - it needs a letter or a digit");
            if (name != options.NameOverride)
                Out.Note($"project name adjusted: '{options.NameOverride}' -> '{name}' " +
                         "(it names folders, assemblies and namespaces: letters, digits, '.' and '_' survive, " +
                         "'-' becomes '_', C# keywords get a '_' prefix)");
            return new ProjectContext
            {
                Dir = projectDir,
                BaseName = name,
                ExistingFolders = Subdirectories(projectDir),
                IsNew = true,
            };
        }

        if (!File.Exists(projectGodot))
            throw new ToolException($"no project.godot in {projectDir} - point 2dog at a Godot project directory, " +
                                    "or run '2dog new <Name>' to create one");

        var godot = new GodotProjectFile(projectGodot);
        var existingHosts = HostScan.Find(projectDir);
        var rename = ResolveSpacedName(options, projectDir, godot, existingHosts);
        var baseName = rename?.NewName ?? DeriveBaseName(options, projectDir, godot);
        if (Hosts.NamespaceName(baseName) is var ns && ns != baseName)
            Out.Note($"'{baseName}' is not a valid C# namespace; the code 2dog sets up uses namespace '{ns}' " +
                     "(folders and assemblies keep the project's name)");
        return new ProjectContext
        {
            Dir = projectDir,
            BaseName = baseName,
            Godot = godot,
            ExistingHosts = existingHosts,
            ExistingFolders = Subdirectories(projectDir),
            Rename = rename,
        };
    }

    /// <summary>
    /// The project's .NET restore identity ([dotnet] assembly_name, else the sole root csproj) when it contains
    /// whitespace, else null. Whitespace makes `dotnet publish` of a host silently drop the game's NuGet deps.
    /// </summary>
    internal static string? SpacedIdentity(string projectDir, GodotProjectFile godotProject)
    {
        var name = godotProject.Get("dotnet", "project/assembly_name");
        if (name == null)
        {
            var rootCsprojs = Directory.EnumerateFiles(projectDir, "*.csproj")
                .Select(Path.GetFileNameWithoutExtension)
                .Cast<string>()
                .ToList();
            if (rootCsprojs.Count == 1) name = rootCsprojs[0];
        }

        return name != null && name.Any(char.IsWhiteSpace) ? name : null;
    }

    /// <summary>
    /// Refuses to scaffold against a whitespace-containing .NET name and resolves --rename into the fix. The fix
    /// is only offered while no hosts exist: afterwards every host csproj carries the old name too.
    /// </summary>
    internal static RenameOperation? ResolveSpacedName(
        ScaffoldOptions options, string projectDir, GodotProjectFile godotProject, List<ExistingHost> existingHosts)
    {
        var spaced = SpacedIdentity(projectDir, godotProject);
        if (spaced == null)
        {
            if (options.RenameTo != null)
                throw new ToolException("--rename is only for projects whose .NET name contains whitespace; " +
                                        "this project's name is fine. Use --name to override the base name.");
            return null;
        }

        var suggested = Hosts.SanitizeName(spaced);
        if (existingHosts.Count > 0)
        {
            var message = SpacedNameMessage(spaced, suggested, existingHosts);
            if (options.RenameTo != null)
                message = "--rename only works before any 2dog hosts exist - this project already has " +
                          $"{existingHosts.Count} host(s) whose csprojs carry the old name.\n" + message;
            throw new ToolException(message);
        }

        if (options.RenameTo is null)
            throw new SpacedNameException(SpacedNameMessage(spaced, suggested, existingHosts),
                spaced, suggested, canOfferRename: true);

        var newName = Hosts.SanitizeName(options.RenameTo);
        if (newName is null || newName != options.RenameTo.Trim())
            throw new ToolException($"--rename '{options.RenameTo}' is not a usable name - " +
                                    "only letters, digits, '.' and '_', no C# keywords");
        if (options.NameOverride != null && options.NameOverride != newName)
            throw new ToolException($"--name '{options.NameOverride}' conflicts with --rename '{newName}' - " +
                                    "--rename already sets the project's name");
        if (File.Exists(Path.Combine(projectDir, newName + ".csproj")))
            throw new ToolException($"cannot rename to '{newName}': {newName}.csproj already exists");

        return new RenameOperation(spaced, newName,
            CsprojExists: File.Exists(Path.Combine(projectDir, spaced + ".csproj")));
    }

    /// <summary>The refusal message: why, the manual checklist, and the way out.</summary>
    private static string SpacedNameMessage(string spaced, string? suggested, List<ExistingHost> existingHosts)
    {
        suggested ??= "MyGame";
        var steps = new List<string>
        {
            "close the Godot editor",
            $"rename '{spaced}.csproj' to '{suggested}.csproj'",
            $"set [dotnet] project/assembly_name=\"{suggested}\" in project.godot",
            $"point any solution entry at {suggested}.csproj",
        };
        if (existingHosts.Count > 0)
            steps.Add($"in each host csproj, update the ProjectReference to ../{suggested}.csproj " +
                      "and any TrimmerRootAssembly/RootNamespace using the old name");
        steps.Add("re-run 2dog add");

        var message =
            $"project name '{spaced}' contains whitespace - .NET publish silently drops such a project's NuGet " +
            "packages from hosts that reference it (dotnet/sdk bug), so 2dog refuses to set up hosts for it.\n" +
            "Fix the .NET identity by hand (Godot's display name may keep its spaces):\n" +
            string.Join("\n", steps.Select((s, i) => $"  {i + 1}. {s}"));
        if (existingHosts.Count == 0)
            message += $"\nOr let 2dog do it: 2dog add --rename {suggested}";
        return message;
    }

    private static List<string> Subdirectories(string dir) =>
        Directory.Exists(dir)
            ? Directory.EnumerateDirectories(dir).Select(d => Path.GetFileName(d)).ToList()
            : [];

    /// <summary>
    /// Runs a scaffold. <paramref name="confirm"/>, when given, sees the planned actions and decides whether to apply.
    /// Actions apply in order with no rollback: a failure names its step, earlier steps stand, later ones never run.
    /// </summary>
    public static ScaffoldResult Run(ProjectContext project, ScaffoldOptions options,
        Func<IReadOnlyList<ActionReport>, bool>? confirm = null, IProcessRunner? workloadRunner = null,
        IEnvironment? environment = null)
    {
        var projectDir = project.Dir;
        var baseName = project.BaseName;

        var plan = new List<PlannedAction>();
        var warnings = new List<string>();
        var skipped = new List<string>();

        if (project.IsNew)
            PlanNewProject(plan, skipped, options, projectDir, baseName);

        var godotCsproj = Path.Combine(projectDir, baseName + ".csproj");
        var newHosts = options.Hosts;
        var existingHosts = project.ExistingHosts;
        var allHostFolders = existingHosts.Select(h => h.Folder)
            .Concat(newHosts.Select(h => h.Folder))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var wantsWeb = newHosts.Any(h => Hosts.IsWebLike(h.Kind)) || existingHosts.Any(h => Hosts.IsWebLike(h.Kind));
        var wantsAndroid = newHosts.Any(h => h.Kind is HostKind.Android or HostKind.Maui) || existingHosts.Any(h => h.Kind is HostKind.Android or HostKind.Maui);
        // MAUI hosts build for iOS on a Mac, so they get the preset too.
        var wantsIos = newHosts.Any(h => h.Kind is HostKind.Ios or HostKind.Maui) || existingHosts.Any(h => h.Kind is HostKind.Ios or HostKind.Maui);
        if (newHosts.Any(h => h.Kind is HostKind.Android or HostKind.Maui))
            warnings.AddRange(AndroidSdk.Inspect(environment ?? SystemEnvironment.Instance).Warnings);
        if (newHosts.Any(h => h.Kind == HostKind.Ios) && !(environment ?? SystemEnvironment.Instance).IsMacOS)
            warnings.Add("iOS hosts build on macOS with Xcode only (the iOS SDK, clang, codesign and Mono's AOT compiler " +
                         "ship with it). Use Pair to Mac from Windows, or a macOS CI runner.");
        // Every host csproj the solution should list; the Blazor host contributes its nested client project too.
        var allHostProjects = allHostFolders.Select(f => Path.Combine(projectDir, f, f + ".csproj"))
            .Concat(existingHosts.Concat(newHosts.Select(h => new ExistingHost(h.Kind, h.Folder)))
                .Where(h => h.Kind == HostKind.Blazor)
                .Select(h => Path.Combine(projectDir, Hosts.BlazorClientProject(h.Folder))))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Existing root files are worth a word when 2dog is first added ("your file was left alone"), but not
        // when adding hosts to a project 2dog already set up.
        var retrofitting = !project.IsNew && existingHosts.Count == 0;

        // The rename runs first: the riskiest step (a file move the editor may block) fails before anything else
        // is touched, and every later action sees the new name.
        string? renamedFrom = null;
        if (project.Rename is { } rename)
        {
            PlanRename(plan, project, rename, projectDir);
            if (rename.CsprojExists) renamedFrom = Path.Combine(projectDir, rename.OldName + ".csproj");
        }

        // New hosts follow the game's framework: a host older than the game cannot reference it (NU1201).
        var major = DotNet.Supporting(DotNet.OfFile(renamedFrom ?? godotCsproj)) ?? options.DotNet ?? DotNet.Default;
        if (options.WebThreads is not null && !newHosts.Any(h => Hosts.SupportsWebThreads(h.Kind)))
            warnings.Add("--web-threads sets up new Web and Blazor hosts only - an existing host switches with " +
                         "WasmEnableThreads in its csproj (the Blazor host in its Client project)");
        warnings.AddRange(DotNet.Caveats(major, newHosts.Select(h => h.Kind)));

        PlanGodotCsproj(plan, warnings, project, godotCsproj, allHostFolders, renamedFrom,
            options.DoublePrecision ?? BuildSettings.IsDouble(projectDir), major);
        PlanRootBuildTargets(plan, warnings, projectDir, retrofitting);
        PlanRootBuildProps(plan, projectDir, major);
        PlanPropsValues(plan, projectDir, major);
        var wantsMaui = newHosts.Any(h => h.Kind == HostKind.Maui) || existingHosts.Any(h => h.Kind == HostKind.Maui);
        PlanRootGlobalJson(plan, warnings, projectDir, wantsWeb, retrofitting, wantsMaui,
            newHosts.Where(h => Hosts.IsTestHost(h.Kind)).Select(h => h.Folder).ToList(), major);
        PlanExportPresets(plan, projectDir, wantsWeb, wantsAndroid, wantsIos);
        PlanXrShaders(plan, project, newHosts);
        PlanHosts(plan, skipped, options, projectDir, baseName, newHosts, major);
        if (newHosts.Select(h => h.Kind).Concat(existingHosts.Select(h => h.Kind))
            .Any(kind => kind is HostKind.Desktop or HostKind.Web or HostKind.WebXr))
            PlanDist(plan, project);
        PlanAgentSkill(plan, skipped, options, projectDir, newHosts);
        BuildSettings.Plan(plan, project, options, allHostProjects.Prepend(godotCsproj));
        PlanSolution(plan, options, projectDir, baseName, godotCsproj, allHostProjects, newHosts, existingHosts,
            workloadRunner ?? ProcessRunner.Default);

        return Apply(plan, warnings, skipped, options.DryRun, confirm,
            () => NextStepRows(newHosts), () => PrintNextSteps(project, newHosts));
    }

    /// <summary>
    /// Prints warnings and skips, then prints (--dry-run), confirms and applies a plan in order with no rollback:
    /// a failure names its step, earlier steps stand, later ones never run. Shared with `2dog update`.
    /// </summary>
    internal static ScaffoldResult Apply(
        List<PlannedAction> plan, IReadOnlyList<string> warnings, IReadOnlyList<string> skipped, bool dryRun,
        Func<IReadOnlyList<ActionReport>, bool>? confirm,
        Func<List<(string Command, string Comment)>>? nextSteps = null, Action? onApplied = null)
    {
        foreach (var warning in warnings)
            Out.Warning(warning);
        foreach (var skip in skipped)
            Out.Skip($"{skip} (exists; use --force to overwrite)");

        var reports = plan.Select(a => new ActionReport(a.Description, a.Kind, ActionStatus.Planned)).ToList();
        ScaffoldResult Result(bool cancelled = false, (string, Exception)? failure = null) => new()
        {
            Actions = reports,
            Skipped = skipped,
            Warnings = warnings,
            NextSteps = failure is null && !dryRun && !cancelled ? nextSteps?.Invoke() ?? [] : [],
            DryRun = dryRun,
            Cancelled = cancelled,
            Failure = failure,
        };

        if (plan.Count == 0)
        {
            Out.Info("[green]Nothing to do[/] - the project already has everything that was asked for.");
            return Result();
        }

        if (dryRun)
        {
            foreach (var action in plan)
                Out.Would(action.Description);
            Out.Blank();
            Out.Info($"Dry run: [bold]{DoctorRenderer.Plural(plan.Count, "change")}[/] planned, nothing changed.");
            return Result();
        }

        if (confirm != null && !confirm(reports))
        {
            Out.Info("[yellow]Cancelled[/] - nothing changed.");
            return Result(cancelled: true);
        }

        for (var i = 0; i < plan.Count; i++)
        {
            Out.Action(plan[i].Description);
            try
            {
                plan[i].Apply();
                reports[i] = reports[i] with { Status = ActionStatus.Applied };
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                reports[i] = reports[i] with { Status = ActionStatus.Failed };
                for (var j = i + 1; j < plan.Count; j++)
                    reports[j] = reports[j] with { Status = ActionStatus.NotRun };
                ReportFailure(reports, i, ex);
                return Result(failure: (plan[i].Description, ex));
            }
        }

        onApplied?.Invoke();
        return Result();
    }

    private static void ReportFailure(List<ActionReport> reports, int failed, Exception ex)
    {
        var (message, hint) = FriendlyError.Describe(ex);
        Out.ErrorLine($"step {failed + 1}/{reports.Count} failed: {reports[failed].Description}: {message}");
        if (hint != null) Out.Hint(hint);
        Out.Verbose(ex.ToString());

        var applied = reports.Where(r => r.Status == ActionStatus.Applied).Select(r => r.Description).ToList();
        if (applied.Count > 0)
            Out.Note($"{applied.Count} earlier step(s) stand: {string.Join("; ", applied)}");
        var remaining = reports.Count - failed - 1;
        if (remaining > 0)
            Out.Note($"{remaining} later step(s) did not run");
        Out.Hint("fix the cause and re-run the same command - existing files are skipped, --force overwrites; " +
                 "run '2dog doctor' to check the project");
    }

    // internal for unit tests
    internal static string DeriveBaseName(ScaffoldOptions options, string projectDir, GodotProjectFile godotProject)
    {
        var rootCsprojs = Directory.EnumerateFiles(projectDir, "*.csproj")
            .Select(Path.GetFileNameWithoutExtension)
            .Cast<string>()
            .ToList();

        if (options.NameOverride is { } forced)
        {
            var name = Hosts.SanitizeName(forced)
                       ?? throw new ToolException($"--name '{forced}' is not a usable name - it needs a letter or a digit");
            if (godotProject.Get("dotnet", "project/assembly_name") is { } existing && existing != name)
                throw new ToolException(
                    $"--name '{name}' conflicts with project.godot's assembly_name '{existing}'; " +
                    "the Godot editor requires the csproj to be named after the assembly name.");
            return name;
        }

        // 1. [dotnet] project/assembly_name is authoritative: Godot resolves
        //    res://<assembly_name>.csproj from it.
        if (godotProject.Get("dotnet", "project/assembly_name") is { } assemblyName)
        {
            if (rootCsprojs.Count > 0 && !rootCsprojs.Contains(assemblyName))
                throw new ToolException(
                    $"project.godot names the assembly '{assemblyName}' but no {assemblyName}.csproj exists " +
                    $"(found: {string.Join(", ", rootCsprojs)}). Fix the mismatch (the Godot editor requires " +
                    "res://<assembly_name>.csproj), then re-run.");
            return assemblyName;
        }

        // 2. A single existing csproj names the project.
        switch (rootCsprojs.Count)
        {
            case 1:
                return rootCsprojs[0];
            case > 1:
                throw new ToolException(
                    $"multiple csproj files at the project root ({string.Join(", ", rootCsprojs)}) and no " +
                    "[dotnet] assembly_name in project.godot to pick one; pass --name.");
        }

        // 3. Godot's display name, then the directory name.
        return Hosts.SanitizeName(godotProject.Get("application", "config/name"))
               ?? Hosts.SanitizeName(Path.GetFileName(projectDir))
               ?? throw new ToolException("could not derive a project name; pass --name");
    }

    // A REPL host is where coding agents work in the live game: give them the guide with it.
    private static void PlanAgentSkill(List<PlannedAction> plan, List<string> skipped, ScaffoldOptions options, string projectDir,
        IReadOnlyList<HostSpec> newHosts)
    {
        if (newHosts.All(h => h.Kind != HostKind.Repl)) return;
        var target = Path.Combine(projectDir, SkillCommand.Repl.SkillFile);
        if (File.Exists(target) && !options.Force)
        {
            skipped.Add(SkillCommand.Repl.SkillFile);
            return;
        }
        plan.Add(new PlannedAction($"create {SkillCommand.Repl.SkillFile}", ActionKind.CreateFile, () =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, SkillCommand.Repl.Skill);
        }));
    }

    private static void PlanNewProject(
        List<PlannedAction> plan, List<string> skipped, ScaffoldOptions options, string projectDir, string baseName)
    {
        if (!Directory.Exists(projectDir))
            plan.Add(new PlannedAction($"create directory {projectDir}", ActionKind.CreateDir, () => Directory.CreateDirectory(projectDir)));

        foreach (var (relativePath, content) in TemplateAssets.NewProjectFiles(baseName))
        {
            var target = Path.Combine(projectDir, relativePath);
            if (File.Exists(target) && !options.Force)
            {
                skipped.Add(relativePath);
                continue;
            }

            plan.Add(new PlannedAction($"create {relativePath}", ActionKind.CreateFile, () =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, content);
            }));
        }
    }

    private static void PlanGodotCsproj(
        List<PlannedAction> plan, List<string> warnings, ProjectContext project,
        string godotCsproj, List<string> hostFolders, string? renamedFrom = null,
        bool doublePrecision = false, int major = DotNet.Default)
    {
        // With a rename planned the csproj still sits at the old path at plan time: read from there, write to the
        // new path where the earlier rename action put it.
        var readPath = renamedFrom ?? godotCsproj;
        if (!File.Exists(readPath))
        {
            // GDScript-only or brand-new project: scaffold the csproj and declare the assembly so the editor finds
            // it (res://<name>.csproj).
            var content = SetHostExcludes(TemplateAssets.GodotCsproj(project.BaseName, doublePrecision, major), hostFolders);
            plan.Add(new PlannedAction(
                $"create {Path.GetFileName(godotCsproj)} (Godot.NET.Sdk/{ToolVersions.GodotSdkVersion})", ActionKind.CreateFile,
                () => MsBuildXml.Write(godotCsproj, content)));

            // A new project's project.godot already declares [dotnet]; a
            // planned rename owns the assembly_name write itself.
            if (project.Godot is { } godot && !godot.HasSection("dotnet") && project.Rename is null)
                plan.Add(new PlannedAction(
                    $"append [dotnet] assembly_name=\"{project.BaseName}\" to project.godot", ActionKind.GodotConfig,
                    () => godot.AppendDotnetSection(project.BaseName)));
            return;
        }

        // The Godot.NET.Sdk follows the tool (never downgraded): the hosts being added are built for that Godot line.
        var result = CsprojPatcher.Patch(readPath, hostFolders, upgradeGodotSdk: true);
        warnings.AddRange(result.Warnings);
        if (result.NewContent is { } newContent)
            plan.Add(new PlannedAction(
                $"patch {Path.GetFileName(godotCsproj)} ({string.Join("; ", result.Added)})", ActionKind.Patch,
                () => MsBuildXml.Write(godotCsproj, newContent)));
    }

    /// <summary>
    /// The spaced-name fix (--rename): move the csproj, set assembly_name, repoint the solution. Sequential
    /// announced actions with no rollback; a failure names its step and earlier steps stand.
    /// </summary>
    private static void PlanRename(
        List<PlannedAction> plan, ProjectContext project, RenameOperation rename, string projectDir)
    {
        var oldCsproj = Path.Combine(projectDir, rename.OldName + ".csproj");
        var newCsproj = Path.Combine(projectDir, rename.NewName + ".csproj");

        if (rename.CsprojExists)
            plan.Add(new PlannedAction($"rename {rename.OldName}.csproj to {rename.NewName}.csproj", ActionKind.Rename, () =>
            {
                try
                {
                    File.Move(oldCsproj, newCsproj);
                }
                catch (IOException ex)
                {
                    var (message, hint) = FriendlyError.Describe(ex);
                    throw new ToolException($"could not rename {rename.OldName}.csproj: {message}" +
                                            (hint is null ? "" : $" - {hint}"));
                }
            }));

        plan.Add(new PlannedAction($"set [dotnet] assembly_name=\"{rename.NewName}\" in project.godot", ActionKind.GodotConfig,
            () => project.Godot!.SetAssemblyName(rename.NewName)));

        foreach (var solution in Directory.EnumerateFiles(projectDir, "*.sln")
                     .Concat(Directory.EnumerateFiles(projectDir, "*.slnx"))
                     .Where(s => SolutionOps.ContainsProject(s, rename.OldName + ".csproj")))
            plan.Add(new PlannedAction(
                $"point {Path.GetFileName(solution)} at {rename.NewName}.csproj", ActionKind.Solution,
                () =>
                {
                    if (!SolutionOps.RenameProject(solution, rename.OldName, rename.NewName))
                        Out.Note($"{Path.GetFileName(solution)} no longer references " +
                                 $"{rename.OldName}.csproj - nothing to update.");
                }));
    }

    /// <summary>
    /// Rewrites the template csproj's DefaultItemExcludes (which lists every host folder) to the host folders this
    /// project actually gets.
    /// </summary>
    internal static string SetHostExcludes(string csproj, IReadOnlyList<string> hostFolders)
    {
        var value = "$(DefaultItemExcludes)" + string.Concat(hostFolders.Select(f => $";{f}/**"));
        return Regex.Replace(csproj, "<DefaultItemExcludes>.*?</DefaultItemExcludes>",
            $"<DefaultItemExcludes>{value}</DefaultItemExcludes>", RegexOptions.Singleline);
    }

    private static void PlanRootGlobalJson(
        List<PlannedAction> plan, List<string> warnings, string projectDir, bool wantsWeb, bool retrofitting, bool wantsMaui,
        IReadOnlyList<string> newTestHosts, int major)
    {
        if (!wantsWeb && !wantsMaui && newTestHosts.Count == 0) return;

        // global.json applies at or below its directory, so a root pin is what lets the web host publish from
        // there, and its test runner is what lets MTP test hosts run under `dotnet test` from the root. An existing
        // global.json is the user's SDK policy - never touch it, not even with --force.
        var path = Path.Combine(projectDir, "global.json");
        if (File.Exists(path))
        {
            if (newTestHosts.Count > 0 && !DotnetInfo.SelectsTestingPlatform(File.ReadAllText(path)))
                warnings.Add("global.json does not select Microsoft.Testing.Platform - left untouched. `dotnet test` " +
                             $"from the project root fails for {string.Join(", ", newTestHosts)} until it contains " +
                             "\"test\": { \"runner\": \"Microsoft.Testing.Platform\" }.");
            if (retrofitting && wantsWeb)
                warnings.Add("global.json already exists - left untouched. Publishing the web host from the " +
                             $"project root needs it to pin a .NET {major} SDK with the wasm-tools workload " +
                             "(publishing from inside the web host folder works regardless: its own global.json wins there).");
            else if (retrofitting && wantsMaui)
                warnings.Add($"global.json already exists - left untouched. MAUI builds from the project root need a .NET {major} SDK " +
                             "with the MAUI workloads; building from inside the MAUI host folder uses its own SDK pin.");
            return;
        }

        plan.Add(new PlannedAction(wantsWeb ? "create global.json (pins a wasm-capable SDK for the whole project)"
            : wantsMaui ? $"create global.json (pins a .NET {major} SDK for MAUI workloads)"
            : "create global.json (selects Microsoft.Testing.Platform for dotnet test)", ActionKind.CreateFile,
            () => File.WriteAllText(path, TemplateAssets.RootGlobalJson(major))));
    }

    private static void PlanRootBuildTargets(
        List<PlannedAction> plan, List<string> warnings, string projectDir, bool retrofitting)
    {
        // An existing Directory.Build.targets is user-owned; the template's cleanup target is only created for
        // projects without one.
        var path = Path.Combine(projectDir, "Directory.Build.targets");
        if (File.Exists(path))
        {
            if (retrofitting)
                warnings.Add("Directory.Build.targets already exists - left untouched. Add the TwoDogDeepClean target manually if you want clean to remove all configuration outputs.");
            return;
        }

        plan.Add(new PlannedAction("create Directory.Build.targets (shared clean target)", ActionKind.CreateFile,
            () => File.WriteAllText(path, TemplateAssets.RootBuildTargets())));
    }

    /// <summary>
    /// The version properties every host csproj references live in the root Directory.Build.props: created from the
    /// template, or appended as one labelled block to a user-owned file (an announced in-place edit).
    /// </summary>
    internal static void PlanRootBuildProps(List<PlannedAction> plan, string projectDir, int major)
    {
        var path = Path.Combine(projectDir, PropsPatcher.FileName);
        if (!File.Exists(path))
        {
            plan.Add(new PlannedAction($"create {PropsPatcher.FileName} (2dog package versions)", ActionKind.CreateFile,
                () => File.WriteAllText(path, TemplateAssets.RootBuildProps(major))));
            return;
        }

        if (PropsPatcher.AppendBlock(path, major) is not { } patched) return;
        plan.Add(new PlannedAction($"append the 2dog version block to your {PropsPatcher.FileName}", ActionKind.Patch,
            () => MsBuildXml.Write(path, patched)));
    }

    /// <summary>
    /// Adding hosts raises the shared versions they need and preserves newer versions.
    /// </summary>
    private static void PlanPropsValues(List<PlannedAction> plan, string projectDir, int major)
    {
        if (!File.Exists(Path.Combine(projectDir, PropsPatcher.FileName))) return;
        var model = ProjectModel.Load(projectDir);
        if (model.PropsValues.Count == 0) return;
        UpdateCommand.PlanPropsValues(plan, model, ProjectVersions.Current(model), Math.Max(major, model.NewestDotNetMajor),
            matchToolVersions: false);
    }

    /// <summary>The WebXR host renders nothing without [xr] shaders/enabled.web=true in project.godot.</summary>
    private static void PlanXrShaders(List<PlannedAction> plan, ProjectContext project, IReadOnlyList<HostSpec> newHosts)
    {
        if (newHosts.All(h => h.Kind != HostKind.WebXr)) return;
        if (project.Godot?.Get("xr", "shaders/enabled.web") == "true") return;
        var path = Path.Combine(project.Dir, "project.godot");
        // A new project's project.godot is created earlier in this same plan, so it is opened at apply time.
        plan.Add(new PlannedAction("set [xr] shaders/enabled.web=true in project.godot (WebXR)", ActionKind.GodotConfig,
            () => (project.Godot ?? new GodotProjectFile(path)).Set("xr", "shaders/enabled.web", "true", raw: true)));
    }

    private static void PlanExportPresets(List<PlannedAction> plan, string projectDir, bool wantsWeb, bool wantsAndroid, bool wantsIos)
    {
        // The engine refuses `--export-pack` without a root export_presets.cfg; web publish uses the 'Web' preset,
        // desktop publishes the per-OS presets, the mobile builds their platform's preset.
        var path = Path.Combine(projectDir, ExportPresetOps.FileName);
        if (!File.Exists(path))
        {
            // Even without a web host, matching dotnet-new output: the template
            // always ships all presets, so adding a host later just works.
            plan.Add(new PlannedAction($"create {ExportPresetOps.FileName} (web, desktop, Android and iOS export presets)", ActionKind.CreateFile,
                () =>
                {
                    File.WriteAllText(path, TemplateAssets.ExportPresets());
                    Out.Note($"the new {ExportPresetOps.FileName} presets export all resources, so the .pck also packs " +
                             "unused and editor-only assets; narrow each preset's export filter in the Godot editor " +
                             "to keep it small.");
                }));
            return;
        }

        // Desktop presets are needed regardless of the host mix: every layout
        // has a desktop host, and its publish exports the pck through them.
        var text = File.ReadAllText(path);
        var missing = ExportPresetOps.DesktopPresetNames
            .Where(name => !ExportPresetOps.HasPreset(text, name));
        if (wantsWeb && !ExportPresetOps.HasPreset(text, ExportPresetOps.WebPresetName))
            missing = missing.Prepend(ExportPresetOps.WebPresetName);
        if (wantsAndroid && !ExportPresetOps.HasPreset(text, ExportPresetOps.AndroidPresetName))
            missing = missing.Append(ExportPresetOps.AndroidPresetName);
        if (wantsIos && !ExportPresetOps.HasPreset(text, ExportPresetOps.IosPresetName))
            missing = missing.Append(ExportPresetOps.IosPresetName);

        foreach (var preset in missing)
        {
            // Re-read inside the action: earlier appends in the same plan must
            // be visible so each preset gets the next free index.
            plan.Add(new PlannedAction($"append '{preset}' export preset to {ExportPresetOps.FileName}", ActionKind.Patch,
                () => File.AppendAllText(path, ExportPresetOps.AppendText(File.ReadAllText(path), preset))));
        }
    }

    private static void PlanHosts(
        List<PlannedAction> plan, List<string> skipped, ScaffoldOptions options,
        string projectDir, string baseName, IReadOnlyList<HostSpec> hosts, int major)
    {
        foreach (var host in hosts)
        foreach (var (relativePath, content) in TemplateAssets.HostFiles(host.Kind, baseName, host.Folder,
                     options.DoublePrecision ?? BuildSettings.IsDouble(projectDir), options.WebThreads == true, major))
        {
            var target = Path.Combine(projectDir, relativePath);
            if (File.Exists(target) && !options.Force)
            {
                skipped.Add(relativePath);
                continue;
            }

            plan.Add(new PlannedAction($"create {relativePath}", ActionKind.CreateFile, () =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllBytes(target, content);
            }));
        }
    }

    private static void PlanDist(List<PlannedAction> plan, ProjectContext project)
    {
        var distGdIgnore = Path.Combine(project.Dir, "dist", ".gdignore");
        if (!File.Exists(distGdIgnore))
            plan.Add(new PlannedAction("create dist/.gdignore", ActionKind.CreateFile, () =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(distGdIgnore)!);
                File.WriteAllText(distGdIgnore, TemplateAssets.DistGdIgnore());
            }));

        if (project.IsNew) return; // The root template already includes the rules.

        var path = Path.Combine(project.Dir, ".gitignore");
        var exists = File.Exists(path);
        var text = exists ? File.ReadAllText(path) : "";
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var ignoredDir = Array.FindLastIndex(lines, line => line is "dist" or "/dist" or "dist/" or "/dist/");
        var reopen = ignoredDir > Array.FindLastIndex(lines, line => line is "!dist/" or "!/dist/");
        var output = Array.FindLastIndex(lines, line => line is "/dist/**" or "dist/**" or "/dist/*" or "dist/*");
        var marker = Array.FindLastIndex(lines, line => line is "!/dist/.gdignore" or "!dist/.gdignore");
        if (!reopen && output >= 0 && marker > output) return;

        var newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var append = text.Length > 0 && !text.EndsWith('\n') ? newline : "";
        // Git cannot re-include a file if its parent directory is ignored.
        if (reopen) append += "!/dist/" + newline;
        if (output < 0) append += "/dist/**" + newline;
        append += "!/dist/.gdignore" + newline;
        plan.Add(new PlannedAction(exists ? "ignore dist output in .gitignore" : "create .gitignore",
            exists ? ActionKind.Patch : ActionKind.CreateFile, () => File.AppendAllText(path, append)));
    }

    private static void PlanSolution(
        List<PlannedAction> plan, ScaffoldOptions options, string projectDir, string baseName,
        string godotCsproj, IReadOnlyList<string> allHostProjects, IReadOnlyList<HostSpec> newHosts,
        IReadOnlyList<ExistingHost> existingHosts, IProcessRunner workloadRunner)
    {
        var (solutionPath, exists) = SolutionOps.Locate(projectDir, baseName);
        if (!exists)
        {
            // `Locate` uses the historic .sln extension for its hypothetical
            // path. New 2dog solutions are .slnx.
            solutionPath = Path.ChangeExtension(solutionPath, ".slnx");
        }
        else if (solutionPath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase))
        {
            var classicSolutionPath = solutionPath;
            solutionPath = Path.ChangeExtension(classicSolutionPath, ".slnx");
            var classicName = Path.GetFileName(classicSolutionPath);
            plan.Add(new PlannedAction($"back up {classicName} as {classicName}.old (numbered if needed), then migrate to {Path.GetFileName(solutionPath)}", ActionKind.Solution,
                () => SolutionOps.MigrateToSlnx(classicSolutionPath)));
        }
        var solutionName = Path.GetFileName(solutionPath);

        if (!exists)
            plan.Add(new PlannedAction($"create {solutionName}", ActionKind.Solution,
                () => SolutionOps.CreateSolution(solutionPath)));

        var allProjects = new List<string> { godotCsproj };
        allProjects.AddRange(allHostProjects);
        var missing = allProjects
            .Where(p => !exists || !SolutionOps.ContainsProject(solutionPath, Path.GetFileName(p)))
            .ToList();
        if (missing.Count > 0)
            plan.Add(new PlannedAction(
                $"add {missing.Count} project(s) to {solutionName}", ActionKind.Solution,
                () => SolutionOps.AddProjects(solutionPath, missing)));

        // Existing hosts too: a solution created above has no exclusions yet, `dotnet sln add` rewrites the file,
        // and older runs could not adjust every layout.
        var toExclude = newHosts.Where(h => Hosts.ExcludedFromSolutionBuild(h.Kind))
            .Concat(existingHosts.Where(h => Hosts.ExcludedFromSolutionBuild(h.Kind))
                .Select(h => new HostSpec(h.Kind, h.Folder))
                .Where(h => !exists || SolutionProjects(h).Any(p => !SolutionOps.IsExcludedFromSolutionBuild(solutionPath, p))));
        foreach (var host in toExclude)
        {
            var relatives = SolutionProjects(host);
            var (why, note) = host.Kind switch
            {
                HostKind.WinUi => ("only builds on Windows; built via dotnet run", "fails to build on non-Windows systems"),
                HostKind.Blazor => ("needs wasm-tools; built via dotnet run", "requires the wasm-tools workload"),
                HostKind.Maui => ("needs MAUI workloads; built directly with a target framework", "requires MAUI workloads"),
                HostKind.Qt => ("needs CMake, Ninja and a C++ toolchain; built via dotnet run", "requires CMake, Ninja and a C++ toolchain"),
                HostKind.Android => ("needs the android workload; built via dotnet publish", "requires the android workload"),
                HostKind.Ios => ("needs the ios workload and a Mac with Xcode; built via dotnet build", "requires the ios workload"),
                _ => ("needs wasm-tools; built via dotnet publish", "requires the wasm-tools workload"),
            };
            plan.Add(new PlannedAction(
                $"exclude {host.Folder} from plain solution builds ({why})", ActionKind.Solution,
                () =>
                {
                    // The wasm and Android hosts have no Editor configuration; the WinUI and Qt hosts do.
                    foreach (var relative in relatives)
                        if (!SolutionOps.ExcludeFromSolutionBuild(solutionPath, relative,
                                mapEditorToDebug: !Hosts.HasEditorConfiguration(host.Kind)))
                            Out.Note($"could not adjust {solutionName} build configs for {relative}; " +
                                     $"solution-wide builds will include it ({note}).");
                }));
        }

        var hasProjectChanges = plan.Count > 0;
        // Run after global.json has been created, so both probes and installation use the project's SDK.
        var selectedWorkloads = Workload.For(newHosts.Select(h => h.Kind)).ToHashSet();
        foreach (var workload in Workload.For(newHosts.Select(h => h.Kind).Concat(existingHosts.Select(h => h.Kind))))
            if (options.InstallRequested(workload) || selectedWorkloads.Contains(workload) && options.Restore && options.ConfirmWorkloadInstall != null)
                plan.Add(new PlannedAction($"check {workload.Id} and install if requested", ActionKind.Workload,
                    () => Workloads.EnsureInstalled(workload, projectDir, options.InstallRequested(workload),
                        options.ConfirmWorkloadInstall, workloadRunner)));

        // Workload checks and installation alone do not change the project's restore inputs.
        if (options.Restore && hasProjectChanges)
            plan.Add(new PlannedAction($"dotnet restore {solutionName}", ActionKind.Restore, () =>
            {
                var result = SolutionOps.Restore(solutionPath, workloadRunner);
                if (result.Ok)
                {
                    Out.Verbose($"restored in {result.Elapsed.TotalSeconds:0.0} s");
                    return;
                }

                BuildLogAnalyzer.ReportFailure(result, ProjectModel.Load(projectDir));
                throw new ToolException("dotnet restore failed - the project files are created; fix the restore and run 'dotnet restore' again");
            }));
    }

    /// <summary>
    /// The solution entries a host owns, separator-agnostic (SolutionOps matches / or \ in the file). The Blazor
    /// server builds its wasm client, so both projects leave plain solution builds together.
    /// </summary>
    private static string[] SolutionProjects(HostSpec host) => host.Kind is HostKind.Blazor
        ? [$"{host.Folder}/{host.Folder}.csproj", Hosts.BlazorClientProject(host.Folder)]
        : [$"{host.Folder}/{host.Folder}.csproj"];

    private static void PrintNextSteps(ProjectContext project, IReadOnlyList<HostSpec> hosts)
    {
        // Relative-path comparison, not full-path equality: a trailing separator or case-insensitive filesystem
        // would otherwise suggest `cd` into the directory the user is already in.
        var relative = Path.GetRelativePath(".", project.Dir);
        var cd = relative is "." or "" ? null : $"cd {QuoteIfNeeded(relative)}";
        Out.NextSteps(cd, NextStepRows(hosts));
    }

    private static List<(string Command, string Comment)> NextStepRows(IReadOnlyList<HostSpec> hosts) =>
        hosts.Select(host => host.Kind switch
        {
            HostKind.Desktop => ($"dotnet run --project {host.Folder}", "generic .NET host"),
            HostKind.Editor => ($"dotnet run --project {host.Folder}", "Godot editor (Editor configuration)"),
            HostKind.Tests => ($"dotnet test {host.Folder}", "xUnit tests (headless Godot)"),
            HostKind.Repl => ($"dotnet run --project {host.Folder}", "interactive C# REPL (live Godot)"),
            HostKind.NUnit => ($"dotnet test {host.Folder}", "NUnit tests (headless Godot)"),
            HostKind.GdUnit => ($"dotnet test {host.Folder}", "GdUnit GDScript tests"),
            HostKind.Web => ($"dotnet publish {host.Folder}", "browser bundle (needs wasm-tools workload)"),
            HostKind.WebXr => ($"dotnet publish {host.Folder}", "WebXR browser bundle (needs wasm-tools workload)"),
            HostKind.WinForms => ($"dotnet run --project {host.Folder}", "WinForms host (Windows only)"),
            HostKind.WinUi => ($"dotnet run --project {host.Folder}", "WinUI 3 host (Windows only)"),
            HostKind.Avalonia => ($"dotnet run --project {host.Folder}", "Avalonia host (cross-platform GUI)"),
            HostKind.Qt => ($"dotnet run --project {host.Folder}", "Qt Quick host (needs CMake, Ninja and a C++ toolchain)"),
            HostKind.Blazor => ($"dotnet run --project {host.Folder}", "Blazor Web App host (needs wasm-tools workload)"),
            HostKind.Maui => ($"dotnet run --project {host.Folder}", "MAUI host (Windows, Android and iOS; needs MAUI workloads)"),
            HostKind.Android => ($"dotnet publish {host.Folder}", "Android APK (needs the android workload)"),
            HostKind.Ios => ($"dotnet build {host.Folder} -r iossimulator-arm64", "iOS app in the Simulator (macOS with Xcode; needs the ios workload)"),
            _ => (host.Folder, ""),
        }).ToList();

    private static string QuoteIfNeeded(string path) => path.Contains(' ') ? $"\"{path}\"" : path;
}
