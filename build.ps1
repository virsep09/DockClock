$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'

& $csc /nologo /codepage:65001 /optimize+ /target:exe /out:"$root\DockProbe.exe" `
    (Join-Path $root 'tools\Probe.cs') (Join-Path $root 'src\HidDock.cs') (Join-Path $root 'src\Wedge.cs')
if ($LASTEXITCODE -ne 0) { throw "probe build failed ($LASTEXITCODE)" }

$winforms = Join-Path $fw 'System.Windows.Forms.dll'
$drawing = Join-Path $fw 'System.Drawing.dll'

& $csc /nologo /codepage:65001 /optimize+ /target:exe /out:"$root\DockRenderTest.exe" `
    (Join-Path $root 'tools\RenderTests.cs') (Join-Path $root 'src\Wedge.cs') (Join-Path $root 'src\SyncSchedule.cs') "/r:$drawing"
if ($LASTEXITCODE -ne 0) { throw "render tests build failed ($LASTEXITCODE)" }

$icon = Join-Path $root 'app.ico'
& $csc /nologo /codepage:65001 /target:exe /out:"$root\IconGen.exe" (Join-Path $root 'tools\IconGen.cs') "/r:$drawing"
if ($LASTEXITCODE -ne 0) { throw "icon generator build failed ($LASTEXITCODE)" }
& "$root\IconGen.exe" $icon | Out-Null
if (-not (Test-Path -LiteralPath $icon)) { throw 'icon generation failed' }

& $csc /nologo /codepage:65001 /optimize+ /target:winexe /out:"$root\DockClock.build.exe" `
    (Join-Path $root 'src\Program.cs') (Join-Path $root 'src\MainForm.cs') (Join-Path $root 'src\Theme.cs') (Join-Path $root 'src\UiControls.cs') (Join-Path $root 'src\AutoStart.cs') (Join-Path $root 'src\HidDock.cs') (Join-Path $root 'src\Wedge.cs') (Join-Path $root 'src\SyncSchedule.cs') `
    "/r:$winforms" "/r:$drawing" "/win32icon:$icon"
if ($LASTEXITCODE -ne 0) { throw "gui build failed ($LASTEXITCODE)" }

Write-Output "built:"
Get-ChildItem $root -Filter *.exe | Select-Object Name, Length | Format-Table -AutoSize | Out-String
