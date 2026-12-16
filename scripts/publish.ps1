# Builds WindowParakeet into dist\WindowParakeet. Add -Install to install it for the current user.
param([switch]$Install)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'dist\WindowParakeet'

$running = Get-Process WindowParakeet -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$out\*" }
if ($running) { throw 'Quit WindowParakeet from its tray icon first, then run this again.' }
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
foreach ($project in 'App', 'Cli') {
    dotnet publish (Join-Path $root "src\WindowParakeet.$project") -c Release -r win-x64 --self-contained false -o $out --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "Building $project failed." }
}
Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD_PARTY_LICENSES.md') $out
"Built: $out"
if (-not $Install) { return }

$target = Join-Path $env:LOCALAPPDATA 'Programs\WindowParakeet'
if (Get-Process WindowParakeet -ErrorAction SilentlyContinue) { throw 'Quit WindowParakeet from its tray icon first, then run this again.' }
# Only program files live here. Transcripts and settings are in %LOCALAPPDATA%\WindowParakeet and are not touched.
if (Test-Path $target) { Remove-Item $target -Recurse -Force }
New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
Copy-Item $out $target -Recurse

# Reuse speech models already downloaded into this checkout, instead of downloading them again.
$models = Join-Path $env:LOCALAPPDATA 'WindowParakeet\models'
foreach ($folder in Get-ChildItem (Join-Path $root 'models') -Directory -ErrorAction SilentlyContinue) {
    $copy = Join-Path $models $folder.Name
    if (-not (Test-Path $copy)) { New-Item -ItemType Directory -Force $models | Out-Null; Copy-Item $folder.FullName $copy -Recurse }
}

$shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\WindowParakeet.lnk'))
$shortcut.TargetPath = Join-Path $target 'WindowParakeet.exe'
$shortcut.WorkingDirectory = $target
$shortcut.Save()
"Installed: $target"
'Open WindowParakeet from the Start menu.'
