# Requires a local Release compiler, 2dog.import and editor libgodot.
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot/../.."
$dir = New-Item -ItemType Directory -Path "$PSScriptRoot/Runner/obj/incremental-$([guid]::NewGuid().ToString('N'))" -Force
$game = New-Item -ItemType Directory -Path "$dir/game"
Copy-Item "$PSScriptRoot/game/project.godot", "$PSScriptRoot/game/boot.tscn" -Destination $game
@'
<Project>
    <PropertyGroup>
        <GodotProjectDir>game</GodotProjectDir>
        <IntermediateOutputPath>obj/</IntermediateOutputPath>
        <RootNamespace>Probe</RootNamespace>
        <TwoDogEnableGdScript>true</TwoDogEnableGdScript>
    </PropertyGroup>
    <Import Project="$(RepoRoot)/twodog.gdscript/build/2dog.gdscript.targets" />
    <Target Name="Probe" DependsOnTargets="TwoDogIncludeGeneratedGdScript">
        <WriteLinesToFile File="sources.txt" Lines="@(Compile)" Overwrite="true" />
    </Target>
</Project>
'@ | Set-Content "$dir/probe.proj"

function Invoke-ProbeBuild([string]$mode, [string[]]$options = @(), [string]$expectedError = '') {
    $compile = $mode -ne 'contracts' -or $options.Count -gt 0
    $log = dotnet msbuild "$dir/probe.proj" -t:Probe -nologo -v:m "-p:RepoRoot=$root" "-p:TwoDogCompileGDScript=$compile" @options 2>&1
    if ($expectedError) {
        if (!$LASTEXITCODE -or !($log -match $expectedError)) { throw "Expected $expectedError. $log" }
        return
    }
    if ($LASTEXITCODE) { throw "Build failed. $log" }
    if ($log -match 'TDGD001') { throw "A closed file was flagged as an implicit lifetime. $log" }
    $sources = Get-Content "$dir/sources.txt"
    if ($sources -notmatch "[\\/]gd[\\/]$mode[\\/]") { throw "Wrong mode for $sources" }
    if ($mode -eq 'contracts' -and ($sources -match 'Compiled\.g\.cs')) { throw 'Compiled code still active' }
}

@'
extends Node
func vector(x: float) -> Vector3:
    return Vector3(x, x, x) * x
func save(path: String):
    var file = FileAccess.open(path, FileAccess.WRITE)
    if file == null:
        return
    file.store_string("hello")
    file.close()
'@ | Set-Content "$game/alpha.gd"
Invoke-ProbeBuild compile
$compiled = "$dir/obj/gd/compile"
if (!(Test-Path "$compiled/Alpha.Compiled.g.cs")) { throw 'Missing compiled script' }
$stamp = (Get-Item "$compiled/.generated.stamp").LastWriteTimeUtc
Invoke-ProbeBuild compile
if ((Get-Item "$compiled/.generated.stamp").LastWriteTimeUtc -ne $stamp) { throw 'Unchanged build regenerated scripts' }
Invoke-ProbeBuild contracts
Invoke-ProbeBuild contracts @('-p:Configuration=Editor')
Invoke-ProbeBuild contracts @('-p:UsingGodotNETSdk=true')
Invoke-ProbeBuild compile @('-p:TwoDogPrecision=double')
if (!(Select-String 'using GdReal = System.Double' "$compiled/Alpha.Compiled.g.cs")) { throw 'Double precision ignored' }
$changedNamespace = @('-p:TwoDogGdScriptNamespace=Changed')
Invoke-ProbeBuild compile $changedNamespace
if (!(Select-String 'namespace Changed' "$compiled/Alpha.Contract.g.cs")) { throw 'Namespace change ignored' }
Rename-Item "$game/alpha.gd" 'beta.gd'
Invoke-ProbeBuild compile $changedNamespace
if ((Test-Path "$compiled/Alpha.Compiled.g.cs") -or !(Test-Path "$compiled/Beta.Compiled.g.cs")) { throw 'Rename ignored' }
Rename-Item "$game/beta.gd" 'beta.txt'
Invoke-ProbeBuild compile $changedNamespace
if (Test-Path "$compiled/*.Compiled.g.cs") { throw 'Removal of last script ignored' }
@'
extends Node
func run():
    await ready
'@ | Set-Content "$game/async.gd"
Invoke-ProbeBuild compile
if (!(Select-String 'await GdCoroutine.Await' "$compiled/Async.Compiled.g.cs")) { throw 'Missing await' }
@'
@tool
class_name ToolBase
extends Node
'@ | Set-Content "$game/tool_base.gd"
'extends "res://tool_base.gd"' | Set-Content "$game/derived.gd"
@'
extends Node
const Child = preload("res://derived.gd")
'@ | Set-Content "$game/consumer.gd"
@'
extends Node
var nodes: Array[ToolBase]
'@ | Set-Content "$game/typed.gd"
Invoke-ProbeBuild compile
if ((Get-Content "$compiled/compiled.txt" -Raw).Trim() -ne 'res://async.gd') {
    throw "Fallback must include derived, preloading and typed scripts but leave the independent script compiled."
}
if (!(Test-Path "$compiled/Consumer.Contract.g.cs")) { throw 'Fallback lost its proxy contract' }
Invoke-ProbeBuild compile @('-p:TwoDogCompileGDScriptStrict=true') TDGD003
Invoke-ProbeBuild compile @('-p:TwoDogGDScriptErrors=Throw')
if (Select-String 'GdRuntime.ReportError' "$compiled/Async.Compiled.g.cs") { throw 'Throw mode ignored' }
Write-Output 'Incremental GDScript checks passed.'
