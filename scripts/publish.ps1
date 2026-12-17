# Builds WindowParakeet, with .NET included, into dist\WindowParakeet. Add -Installer to also make dist\WindowParakeet-Setup.exe.
param([switch]$Installer)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'dist\WindowParakeet'

$running = Get-Process WindowParakeet -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$out\*" }
if ($running) { throw 'Quit WindowParakeet from its tray icon first, then run this again.' }
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
# The app goes last. Both bring a WindowsBase.dll, and the command line tool's is an empty stand-in that would break the app.
foreach ($project in 'Cli', 'App') {
    dotnet publish (Join-Path $root "src\WindowParakeet.$project") -c Release -r win-x64 --self-contained true -o $out --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "Building $project failed." }
}
Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'NOTICE'), (Join-Path $root 'THIRD_PARTY_LICENSES.md') $out
Copy-Item (Join-Path $root 'licenses') $out -Recurse
"Built: $out"
if (-not $Installer) { return }

$places = @($env:ISCC, "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe")
$iscc = $places | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6.7 or later is needed to make the installer: winget install JRSoftware.InnoSetup' }
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version
& $iscc /Qp "/DAppVersion=$version" (Join-Path $root 'installer\WindowParakeet.iss')
if ($LASTEXITCODE -ne 0) { throw 'Making the installer failed.' }
"Installer: $(Join-Path $root 'dist\WindowParakeet-Setup.exe')"
