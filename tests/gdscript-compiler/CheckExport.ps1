param([switch]$Publish)
$ErrorActionPreference = 'Stop'
$runner = "$PSScriptRoot/Runner/Runner.csproj"
$output = "$PSScriptRoot/Runner/obj/pack-test"
dotnet build $runner -c Release
if ($LASTEXITCODE) { throw 'Runner build failed' }
# Check each Godot export preset on the desktop runner. App packaging runs on the platform CI jobs.
foreach ($preset in 'Web', 'Android', 'iOS') {
    dotnet msbuild $runner -t:TwoDogExportDesktopPack -p:Configuration=Release -p:TwoDogExportPack=true "-p:TwoDogDesktopExportPreset=$preset" "-p:PublishDir=$output/$preset" -p:TwoDogEmbedPack=false
    if ($LASTEXITCODE) { throw "$preset pack export failed" }
    dotnet run --no-build -c Release --project $runner -- verify-pack "$output/$preset/Runner.pck"
    if ($LASTEXITCODE) { throw "$preset pack verification failed" }
}

if ($Publish) {
    foreach ($mode in 'PublishSingleFile', 'PublishAot') {
        $publishDir = "$output/$mode"
        $rid = [System.Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
        dotnet publish $runner -c Release -r $rid --self-contained "-p:$mode=true" -p:PublishTrimmed=true -o $publishDir
        if ($LASTEXITCODE) { throw "$mode publish failed" }
        $exe = if ($IsWindows) { 'Runner.exe' } else { 'Runner' }
        & "$publishDir/$exe" verify-pack "$output/Web/Runner.pck"
        if ($LASTEXITCODE) { throw "$mode pack verification failed" }
    }
}
