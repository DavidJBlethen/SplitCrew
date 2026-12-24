# Runs self-tests in a SEPARATE copy of the game, never in the Steam folder. Build the test version into that copy first:
#   .\build.ps1 -Game C:\Games\CrashoutCrew-Test
#   .\test.ps1 -Game C:\Games\CrashoutCrew-Test -Runs 'Z:2,F:3'      (part:number of players, at most two at the same time)
# The test version uses its own saves, and controllers are simulated. Results and screenshots: splitcrew-test<part> in that copy.
param([Parameter(Mandatory)][string]$Game, [string]$Runs = 'Z:2,F:3')
$dll = Join-Path $Game 'BepInEx\plugins\SplitCrew.dll'
if ($Game -match 'steamapps') { throw 'Use a separate copy of the game, not the Steam folder.' }
# The release version knows nothing of the test saves: it would play on the real ones.
if (-not [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes($dll)).Contains('SPLITCREW_TEST') -and -not [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes($dll), 1, (Get-Item $dll).Length - 1).Contains('SPLITCREW_TEST')) { throw 'This copy has the release version of the mod. Run build.ps1 without -Release first.' }
if (@($Runs -split ',').Count -gt 2) { throw 'At most two parts at the same time.' }
$real = Join-Path $env:USERPROFILE 'AppData\LocalLow\Aggro Crab\CrashoutCrew\saves'
function Get-SaveState { (Get-ChildItem $real -Recurse -File -EA SilentlyContinue | Get-FileHash | % { "$($_.Path) $($_.Hash)" }) -join "`n" }
$full = if ($env:SPLITCREW_FULL -eq '1') { '1' } else { '0' }
$before = Get-SaveState; $env:SPLITCREW_TEST = '1'; $bad = $false
$run = foreach ($x in $Runs -split ',') { if ($bad) { break }; $part, $n = $x -split ':'
  Remove-Item "$Game\splitcrew-test$part" -Recurse -Force -EA SilentlyContinue
  $env:SPLITCREW_PART = $part; $env:SPLITCREW_COUNT = $n
  $proc = Start-Process "$Game\CrashoutCrew.exe" -ArgumentList '-screen-fullscreen',$full,'-screen-width',$(if ($full -eq '1') { '1920' } else { '1280' }),'-screen-height',$(if ($full -eq '1') { '1080' } else { '720' }),'-logFile',"`"$Game\player$part.log`"" -WorkingDirectory $Game -PassThru
  # The mod makes this folder as soon as it is running. Without it this would be a plain game on the real saves.
  $by = (Get-Date).AddSeconds(15); while (-not (Test-Path "$Game\splitcrew-test$part") -and (Get-Date) -lt $by) { Start-Sleep -Milliseconds 200 }
  if (-not (Test-Path "$Game\splitcrew-test$part")) { $proc.Kill(); $bad = $true; Write-Host "part $part started without the mod, stopped" }
  [pscustomobject]@{ Part = $part; N = $n; P = $proc } }
$end = (Get-Date).AddSeconds(80)
foreach ($r in $run) { $left = [int][math]::Max(1, ($end - (Get-Date)).TotalMilliseconds); if (-not $r.P.WaitForExit($left)) { "part $($r.Part) took too long, stopped"; $r.P.Kill() } }
foreach ($r in $run) { $t = Get-Content "$Game\splitcrew-test$($r.Part)\result.txt" -EA SilentlyContinue
  "== $($r.Part) with $($r.N): $(@($t | ? { $_ -match ' PASS ' }).Count) passed"; $t | ? { $_ -match 'FAIL|DONE|game clock' }
  Select-String -Path "$Game\player$($r.Part).log" -Pattern '^\w*Exception|\[(Error|Warning)' | Group-Object Line | Sort-Object Count -Descending | Select-Object -First 5 | % { "LOG $($_.Count) x $($_.Name)" } }
"real saves unchanged: " + ($before -eq (Get-SaveState))
