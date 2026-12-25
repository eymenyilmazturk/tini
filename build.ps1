# Builds Tini.exe with the C# compiler that ships with Windows (.NET Framework 4.8). Nothing else to install.
#   .\build.ps1             builds build\Tini.exe
#   .\build.ps1 -Package    also builds the installer and the portable zip into dist\ (needs Inno Setup 6)
param([switch]$Package)
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'build'
$dist = Join-Path $PSScriptRoot 'dist'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$exe = Join-Path $out 'Tini.exe'

$refs = @()
$refs += 'PresentationCore', 'PresentationFramework', 'WindowsBase', 'UIAutomationTypes', 'UIAutomationProvider' | ForEach-Object { "/r:$fw\WPF\$_.dll" }
$refs += 'System.Runtime', 'System.Threading.Tasks', 'System.Runtime.InteropServices.WindowsRuntime' | ForEach-Object { "/r:$fw\$_.dll" }
$refs += 'Windows.Foundation', 'Windows.Media', 'Windows.Storage' | ForEach-Object { "/r:$env:WINDIR\System32\WinMetadata\$_.winmd" }
$refs += 'System.Xaml', 'System.Drawing', 'System.Windows.Forms' | ForEach-Object { "/r:$_.dll" }

New-Item -ItemType Directory -Force $out | Out-Null
$options = '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/unsafe', '/codepage:65001', "/out:$exe", "/win32icon:$src\app.ico", "/win32manifest:$src\app.manifest", "/resource:$src\Theme.xaml,Theme.xaml"
$sources = Get-ChildItem $src -Filter *.cs | ForEach-Object FullName
& "$fw\csc.exe" ($options + $refs + $sources)
if ($LASTEXITCODE) { throw 'Build failed.' }
$version = (Get-Item $exe).VersionInfo.FileVersion -replace '\.\d+$', ''
Write-Output "Built $exe ($version)"

if ($Package) {
    $iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw 'Inno Setup 6 was not found. Install it with: winget install JRSoftware.InnoSetup' }
    New-Item -ItemType Directory -Force $dist | Out-Null
    & $iscc /Qp "/DAppVersion=$version" "$PSScriptRoot\installer\Tini.iss"
    if ($LASTEXITCODE) { throw 'The installer could not be built.' }

    # An empty settings.ini next to the exe switches the app to portable mode.
    $portable = Join-Path $out 'portable'
    New-Item -ItemType Directory -Force $portable | Out-Null
    Copy-Item $exe, "$PSScriptRoot\LICENSE" $portable -Force
    Set-Content "$portable\settings.ini" '' -NoNewline
    Compress-Archive "$portable\*" "$dist\Tini-$version-portable.zip" -Force
    Get-ChildItem $dist | ForEach-Object { Write-Output "Packaged $($_.Name)" }
}
