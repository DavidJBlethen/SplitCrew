# Builds SplitCrew.dll with the C# compiler that ships with Windows and installs it in the modded game folder. -Release leaves out the self-tests.
param([Parameter(Mandatory)][string]$Game, [string]$Out, [switch]$Release)
$man = Join-Path $Game 'CrashoutCrew_Data\Managed'
$core = Join-Path $Game 'BepInEx\core'
$out = if ($Out) { $Out } else { Join-Path $Game 'BepInEx\plugins' }
New-Item -ItemType Directory -Force $out | Out-Null
$refs = @(Get-ChildItem $man -Filter *.dll | Where-Object { $_.Name -notmatch '^(Mirror\.Examples|Mirror\.BouncyCastle|Unity\.VisualScripting|System\.EnterpriseServices)' } | ForEach-Object { "/r:`"$($_.FullName)`"" })
$refs += "/r:`"$core\BepInEx.dll`"", "/r:`"$core\0Harmony.dll`""
$rsp = Join-Path $env:TEMP 'splitcrew.rsp'
@('/nologo', '/nostdlib', '/target:library', '/optimize', '/warn:1', "/define:$(if ($Release) { 'RELEASE' } else { 'TEST' })", "/out:`"$out\SplitCrew.dll`"") + $refs + (Get-ChildItem $PSScriptRoot -Filter *.cs | Where-Object { -not ($Release -and $_.Name -like 'SelfTest*') } | ForEach-Object { "`"$($_.FullName)`"" }) | Set-Content $rsp -Encoding utf8
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /noconfig "@$rsp"
if ($LASTEXITCODE -eq 0) { "Built $out\SplitCrew.dll" }
exit $LASTEXITCODE

