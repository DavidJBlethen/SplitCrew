# Makes the zip for Thunderstore: .\pack.ps1 -Game 'C:\...\CrashoutCrew'   (-SkipBuild packs the DLL that is already in package\)
param([string]$Game, [switch]$SkipBuild)
$from = Join-Path $PSScriptRoot 'package'; $dll = Join-Path $from 'BepInEx\plugins\SplitCrew.dll'
if (-not $SkipBuild) { if (-not $Game) { throw 'Say where the game is: -Game <folder>' }; & "$PSScriptRoot\..\mod\build.ps1" -Game $Game -Out (Split-Path $dll) -Release; if ($LASTEXITCODE -ne 0) { throw 'The build failed.' } }
$version = (Get-Content "$from\manifest.json" -Raw | ConvertFrom-Json).version_number
if (-not (Select-String -Path "$PSScriptRoot\..\mod\SplitCrew.cs" -Pattern "`"SplitCrew`", `"$version`")" -SimpleMatch -Quiet)) { throw "manifest.json says $version, but mod\SplitCrew.cs has another version." }
Add-Type -A System.IO.Compression, System.IO.Compression.FileSystem
$zip = Join-Path $PSScriptRoot "SplitCrew-$version.zip"; if (Test-Path $zip) { Remove-Item $zip }
$z = [IO.Compression.ZipFile]::Open($zip, 'Create')
foreach ($f in 'manifest.json', 'README.md', 'CHANGELOG.md', 'icon.png', 'BepInEx/plugins/SplitCrew.dll') { $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, (Join-Path $from $f), $f, 'Optimal') }
$z.Dispose(); "Packed $zip"
