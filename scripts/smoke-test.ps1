# Installs a built installer, opens the app and uninstalls it again. Made for GitHub's machines: it removes any installed copy.
# -Speech also downloads the speech model and transcribes a sentence spoken by a Windows voice.
param([Parameter(Mandatory)][string]$Setup, [switch]$Speech)
$ErrorActionPreference = 'Stop'
if (-not $env:CI) { throw 'This replaces and removes an installed WindowParakeet, so it only runs on GitHub.' }
$app = Join-Path $env:LOCALAPPDATA 'Programs\WindowParakeet'
$env:WINDOWPARAKEET_HOME = Join-Path $env:RUNNER_TEMP 'parakeet-home'
$env:DOTNET_ROOT = 'C:\nowhere' # the app has to bring its own .NET

function Install {
    $p = Start-Process $Setup '/VERYSILENT /SUPPRESSMSGBOXES /TASKS=addtopath' -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "Setup ended with $($p.ExitCode)." }
}

Install
& "$app\windowparakeet-cli.exe" --version
if ($LASTEXITCODE -ne 0) { throw 'The command line tool does not start.' }
if ([Environment]::GetEnvironmentVariable('Path', 'User') -notlike "*$app*") { throw 'The command was not added to Path.' }

if ($Speech) {
    & "$app\windowparakeet-cli.exe" models download parakeet-v3 | Select-Object -Last 1
    if ($LASTEXITCODE -ne 0) { throw 'The speech model could not be downloaded.' }
    $wav = Join-Path $env:RUNNER_TEMP 'spoken.wav'
    # The voices need Windows PowerShell.
    powershell -NoProfile -Command "Add-Type -AssemblyName System.Speech; `$s = New-Object System.Speech.Synthesis.SpeechSynthesizer; `$s.SetOutputToWaveFile('$wav'); `$s.Speak('Please move our meeting to Thursday afternoon.'); `$s.Dispose()"
    $text = & "$app\windowparakeet-cli.exe" transcribe $wav | Out-String
    "Heard: $text"
    if ($text -notmatch 'meeting to Thursday') { throw 'The sentence was not recognised.' }
}

$running = Start-Process "$app\WindowParakeet.exe" -PassThru
Start-Sleep 15
$running.Refresh()
if ($running.HasExited) { throw "The app closed with $($running.ExitCode)." }
if ($running.MainWindowTitle -ne 'WindowParakeet') { throw 'The app did not show its window.' }
$log = Get-ChildItem "$env:WINDOWPARAKEET_HOME\logs" -ErrorAction SilentlyContinue | Get-Content
if ($log) { throw "The app logged a problem:`n$($log -join "`n")" }
if (-not (Get-Process msedgewebview2 -ErrorAction SilentlyContinue)) { throw 'The interface did not start.' }

# An update must not replace files under a running app.
$p = Start-Process $Setup '/VERYSILENT /SUPPRESSMSGBOXES' -Wait -PassThru
if ($p.ExitCode -eq 0) { throw 'Setup did not notice that the app is open.' }
Stop-Process $running -Force
Start-Sleep 2
Install

Start-Process "$app\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES' -Wait
Start-Sleep 3
if (Test-Path "$app\WindowParakeet.exe") { throw 'Uninstalling left the app behind.' }
if ([Environment]::GetEnvironmentVariable('Path', 'User') -like "*$app*") { throw 'Uninstalling left the command on Path.' }
if (-not (Test-Path "$env:WINDOWPARAKEET_HOME\windowparakeet.db")) { throw 'Uninstalling removed the library.' }
'Installing, opening, updating and uninstalling all work.'
