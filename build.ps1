# Builds GK64-RGB with the C# compiler that ships with Windows. Usage: .\build.ps1 [-Test] [-Probe] [-Shot]
param([switch]$Test, [switch]$Probe, [switch]$Shot)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$out = Join-Path $root 'bin'
New-Item -ItemType Directory -Force $out | Out-Null
$refs = 'System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Web.Extensions.dll','System.Xaml.dll',
        'WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll' | ForEach-Object { "/r:$fw\$_" }
$common = @('/nologo','/warn:4','/optimize+','/platform:x64') + $refs
$core = Get-ChildItem "$root\src\*.cs" | Where-Object { $_.Name -notin 'App.cs','MainWindow.cs','KeyWatcher.cs','Theme.cs' } | ForEach-Object FullName

function Invoke-Csc($argList) { & "$fw\csc.exe" @argList; if ($LASTEXITCODE) { throw 'Compile failed' } }

if ($Test) {
    Invoke-Csc ($common + "/out:$out\Tests.exe" + $core + (Get-ChildItem "$root\tests\*.cs" | ForEach-Object FullName))
    & "$out\Tests.exe"; exit $LASTEXITCODE
}
if ($Probe) {
    Invoke-Csc ($common + "/out:$out\Probe.exe" + $core + "$root\tools\Probe.cs"); exit 0
}
$icon = "$root\src\app.ico"
if ($Shot) {
    Invoke-Csc ($common + "/resource:$root\src\MainWindow.xaml,MainWindow.xaml" + "/main:Shot" + "/out:$out\Shot.exe" + (Get-ChildItem "$root\src\*.cs" | ForEach-Object FullName) + "$root\tools\Shot.cs"); exit 0
}
Invoke-Csc ($common + '/target:winexe' + "/win32icon:$icon" + "/resource:$icon,app.ico" + "/resource:$root\src\MainWindow.xaml,MainWindow.xaml" +
    "/win32manifest:$root\src\app.manifest" + "/out:$out\GK64-RGB.exe" + (Get-ChildItem "$root\src\*.cs" | ForEach-Object FullName))
Write-Output "Built $out\GK64-RGB.exe"
