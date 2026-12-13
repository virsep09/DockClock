param(
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'

# Some sandboxed shells cannot write to the per-user %TEMP%; csc.exe insists on a
# temp folder, so keep it inside the repository's ignored obj/ directory.
$obj = Join-Path $root 'obj'
$temp = Join-Path $obj 'tmp'
if (-not (Test-Path -LiteralPath $temp)) { New-Item -ItemType Directory -Path $temp -Force | Out-Null }
$env:TMP = $temp
$env:TEMP = $temp

if (-not $Version) {
    $versionFile = Join-Path $root 'version.txt'
    if (Test-Path -LiteralPath $versionFile) {
        $Version = (Get-Content -LiteralPath $versionFile -Raw).Trim()
    } else {
        $Version = '1.0.0'
    }
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "版本号必须是 X.Y.Z 格式：$Version" }
$numericVersion = "$Version.0"

# One source of truth for the app version: version.txt (or -Version). The generated
# file also carries the Win32 version resource shown in Explorer and by Inno Setup.
$generated = Join-Path $obj 'AppVersion.g.cs'
$source = @"
using System.Reflection;

[assembly: AssemblyTitle("DockClock")]
[assembly: AssemblyDescription("Flydigi CD2 dock clock")]
[assembly: AssemblyProduct("DockClock")]
[assembly: AssemblyCompany("DockClock")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("$numericVersion")]
[assembly: AssemblyFileVersion("$numericVersion")]
[assembly: AssemblyInformationalVersion("$Version")]

namespace DockClock
{
    internal static class AppInfo
    {
        internal const string Version = "$Version";
        internal const string Repo = "virsep09/DockClock";
        internal static readonly string UserAgent = "DockClock/" + Version;
    }
}
"@
[System.IO.File]::WriteAllText($generated, $source, (New-Object System.Text.UTF8Encoding($false)))

$winforms = Join-Path $fw 'System.Windows.Forms.dll'
$drawing = Join-Path $fw 'System.Drawing.dll'
$serialization = Join-Path $fw 'System.Runtime.Serialization.dll'
$system = Join-Path $fw 'System.dll'

& $csc /nologo /codepage:65001 /optimize+ /target:exe /out:"$root\DockProbe.exe" `
    (Join-Path $root 'tools\Probe.cs') (Join-Path $root 'src\HidDock.cs') (Join-Path $root 'src\Wedge.cs') "/r:$system"
if ($LASTEXITCODE -ne 0) { throw "probe build failed ($LASTEXITCODE)" }

& $csc /nologo /codepage:65001 /optimize+ /target:exe /out:"$root\DockRenderTest.exe" `
    (Join-Path $root 'tools\RenderTests.cs') (Join-Path $root 'src\Wedge.cs') (Join-Path $root 'src\SyncSchedule.cs') "/r:$drawing"
if ($LASTEXITCODE -ne 0) { throw "render tests build failed ($LASTEXITCODE)" }

& $csc /nologo /codepage:65001 /optimize+ /target:exe /out:"$root\DockUpdateTest.exe" `
    (Join-Path $root 'tools\UpdateTests.cs') (Join-Path $root 'src\UpdateChecker.cs') $generated `
    "/r:$serialization" "/r:$system"
if ($LASTEXITCODE -ne 0) { throw "update tests build failed ($LASTEXITCODE)" }

$icon = Join-Path $root 'app.ico'
& $csc /nologo /codepage:65001 /target:exe /out:"$root\IconGen.exe" (Join-Path $root 'tools\IconGen.cs') "/r:$drawing"
if ($LASTEXITCODE -ne 0) { throw "icon generator build failed ($LASTEXITCODE)" }
& "$root\IconGen.exe" $icon | Out-Null
if (-not (Test-Path -LiteralPath $icon)) { throw 'icon generation failed' }

& $csc /nologo /codepage:65001 /optimize+ /target:winexe /out:"$root\DockClockUninstall.exe" `
    $generated (Join-Path $root 'src\UninstallLauncher.cs') `
    "/r:$winforms" "/r:$system" "/win32icon:$icon"
if ($LASTEXITCODE -ne 0) { throw "uninstaller build failed ($LASTEXITCODE)" }

& $csc /nologo /codepage:65001 /optimize+ /target:winexe /out:"$root\DockClock.build.exe" `
    $generated `
    (Join-Path $root 'src\Program.cs') (Join-Path $root 'src\MainForm.cs') (Join-Path $root 'src\Theme.cs') (Join-Path $root 'src\UiControls.cs') (Join-Path $root 'src\AutoStart.cs') (Join-Path $root 'src\HidDock.cs') (Join-Path $root 'src\Wedge.cs') (Join-Path $root 'src\SyncSchedule.cs') (Join-Path $root 'src\UpdateChecker.cs') (Join-Path $root 'src\UpdateDialog.cs') `
    "/r:$winforms" "/r:$drawing" "/r:$serialization" "/r:$system" "/win32icon:$icon"
if ($LASTEXITCODE -ne 0) { throw "gui build failed ($LASTEXITCODE)" }

Write-Output "built version $Version"
Get-ChildItem $root -Filter *.exe | Select-Object Name, Length | Format-Table -AutoSize | Out-String
