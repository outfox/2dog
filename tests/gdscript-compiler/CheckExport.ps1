$ErrorActionPreference = 'Stop'
$runner = "$PSScriptRoot/Runner/Runner.csproj"
$output = "$PSScriptRoot/Runner/obj/pack-test"
dotnet build $runner -c Release
if ($LASTEXITCODE) { throw 'Runner build failed' }
dotnet msbuild $runner -t:TwoDogExportDesktopPack -p:Configuration=Release -p:TwoDogExportPack=true -p:TwoDogDesktopExportPreset=Web "-p:PublishDir=$output" -p:TwoDogEmbedPack=false
if ($LASTEXITCODE) { throw 'Pack export failed' }
dotnet run --no-build -c Release --project $runner -- verify-pack "$output/Runner.pck"
if ($LASTEXITCODE) { throw 'Packed game verification failed' }
