# Builds HallowDoctor.exe with the C# compiler that ships with Windows (.NET Framework 4.8, C# 5) - nothing to install.
#   .\build.ps1          the app
#   .\build.ps1 -Tests   also tests\DoctorTests.exe: the bugcheck table, event parsing (1001 variants, 41, 6008, 7045, WHEA, memory test),
#                        cdb output parsing (made-up outputs in cdb's exact layout), Windows-vs-third-party module classification,
#                        the pattern finder on the 4 made-up crash fixtures, health parsers, report scrubbing, the helper protocol
#                        (copies only from a fake Minidump to its own folder, in a test mode that never asks for admin), pipe / status
#                        (counts only), the Event log tab (1.4: grouping, explanations, noise, incremental reads - made-up events
#                        through a fake source, never the real logs), 1.5: the stability history + chart layout and the driver-list
#                        appendix (made-up WMI rows, never the real WMI). Opt-in only: one read-only cdb run on a dump named by HALLOW_DOCTOR_LIVE_DUMP, local symbols only.
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'HallowDoctor.exe'
$refs = "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$wpf\UIAutomationProvider.dll", "$wpf\UIAutomationTypes.dll", "$fw\System.Xaml.dll",
    "$fw\System.Drawing.dll", "$fw\System.Runtime.Serialization.dll", "$fw\System.Core.dll", "$fw\Microsoft.CSharp.dll",
    "$fw\System.IO.Compression.dll", "$fw\System.IO.Compression.FileSystem.dll", "$fw\System.Web.Extensions.dll",
    "$fw\System.Management.dll", "$fw\System.Xml.dll", "$fw\System.Xml.Linq.dll"
# app.manifest: per-monitor DPI aware v2, runs as the user (asInvoker) - only the dump-copy helper asks for admin, when you click
$common = @('/nologo', '/optimize+', '/langversion:5', '/codepage:65001', "/win32icon:$src\hallow.ico", "/win32manifest:$src\app.manifest",
    "/resource:$src\Theme.xaml,HallowDoctor.Theme.xaml", "/resource:$src\hallow.ico,HallowDoctor.hallow.ico") + ($refs | ForEach-Object { "/reference:$_" })
$files = Get-ChildItem $src -Filter *.cs | ForEach-Object FullName
& "$fw\csc.exe" @($common + @('/target:winexe', "/out:$out", '/main:HallowDoctor.Program') + $files)
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
"Built $out ($([math]::Round((Get-Item $out).Length / 1KB)) KB)"
if ($Tests) {
    $t = Join-Path $PSScriptRoot 'tests\DoctorTests.exe'
    $testFiles = @(Get-ChildItem (Join-Path $PSScriptRoot 'tests') -Filter *.cs | ForEach-Object FullName)
    & "$fw\csc.exe" @($common + @('/target:exe', "/out:$t", '/main:HallowDoctor.Tests.Run') + $files + $testFiles)
    if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
    "Built $t"
}
