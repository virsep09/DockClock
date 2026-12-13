param(
    [string]$Iscc,
    [string]$OutDir,
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

# ISCC and csc both use %TEMP%; sandboxed shells may not be able to write there.
$temp = Join-Path $root 'obj\tmp'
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

function Find-Iscc {
    param([string]$explicit)
    if ($explicit) {
        if (Test-Path -LiteralPath $explicit) { return (Resolve-Path -LiteralPath $explicit).Path }
        throw "找不到指定的 ISCC.exe：$explicit"
    }
    $candidates = @(
        $env:INNO_SETUP_ISCC,
        'C:\Program Files\Inno Setup 7\ISCC.exe',
        'C:\Program Files (x86)\Inno Setup 7\ISCC.exe',
        'C:\Program Files\Inno Setup 6\ISCC.exe',
        'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        'D:\Tools\InnoSetup\ISCC.exe'
    )
    foreach ($path in $candidates) {
        if ($path -and (Test-Path -LiteralPath $path)) { return $path }
    }
    $cmd = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    # Inno Setup does not always install into a standard folder; ask its uninstall entries.
    $registryRoots = @(
        'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall',
        'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall',
        'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'
    )
    $found = @()
    foreach ($registryRoot in $registryRoots) {
        foreach ($key in Get-ChildItem $registryRoot -ErrorAction SilentlyContinue) {
            $entry = Get-ItemProperty $key.PSPath -ErrorAction SilentlyContinue
            if ($entry -and $entry.DisplayName -like 'Inno Setup*' -and $entry.InstallLocation) {
                $found += (Join-Path $entry.InstallLocation 'ISCC.exe')
            }
        }
    }
    foreach ($path in $found) {
        if (Test-Path -LiteralPath $path) { return $path }
    }
    throw '未找到 ISCC.exe。请先安装 Inno Setup，或用 -Iscc <路径> 指定。'
}

$isccPath = Find-Iscc $Iscc
Write-Output ("Inno Setup: " + $isccPath)
Write-Output ("Version: " + $Version)

& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1') -Version $Version
if ($LASTEXITCODE -ne 0) { throw 'app build failed' }

& $isccPath '/Q' "/DAppVersion=$Version" (Join-Path $root 'packaging\DockClock.iss')
if ($LASTEXITCODE -ne 0) { throw 'installer compile failed' }

$artifact = Join-Path $root "dist\DockClock-Setup-$Version.exe"
if (-not (Test-Path -LiteralPath $artifact)) { throw "安装包没有生成：$artifact" }
$versionInfo = (Get-Item -LiteralPath $artifact).VersionInfo
Write-Output ("安装包：" + $artifact)
Write-Output ("文件版本：" + $versionInfo.FileVersion)

# Build-folder integrity labels are inherited by the setup. A low-integrity setup
# runs at low IL, where Inno Setup cannot create its %TEMP%\is-*.tmp directory.
# Provide two one-step escape hatches: a launcher that copies the setup to
# %LOCALAPPDATA% before starting it, and a ZIP that is extracted by Explorer at
# the destination's (normal) integrity.
$launcher = Join-Path $root 'dist\安装飞智底座时钟.cmd'
$launcherLines = @(
    '@echo off',
    'setlocal EnableExtensions',
    ('set "SRC=%~dp0DockClock-Setup-' + $Version + '.exe"'),
    ('set "DST=%LOCALAPPDATA%\DockClock-Setup-' + $Version + '.exe"'),
    'if not exist "%SRC%" goto missing',
    'if exist "%DST%" del /f /q "%DST%" >nul 2>&1',
    'copy /y "%SRC%" "%DST%" >nul',
    'if not exist "%DST%" goto copyfail',
    'icacls "%DST%" /setintegritylevel Medium >nul 2>&1',
    'start "" "%DST%"',
    'exit /b 0',
    ':missing',
    'echo Missing installer: "%SRC%"',
    'pause',
    'exit /b 1',
    ':copyfail',
    'echo Cannot copy the installer to "%DST%".',
    'echo Please copy the Setup file to Desktop or Downloads and run it there.',
    'pause',
    'exit /b 1'
)
[System.IO.File]::WriteAllLines($launcher, $launcherLines, (New-Object System.Text.UTF8Encoding($false)))
Write-Output ('双击启动器：' + $launcher)

$readme = Join-Path $root 'packaging\安装说明.txt'
$zip = Join-Path $root "dist\DockClock-Setup-$Version.zip"
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -LiteralPath @($artifact, $readme) -DestinationPath $zip -Force
Write-Output ('压缩包：' + $zip)

$acl = icacls $artifact | Out-String
if ($acl -match 'Mandatory Level') {
    Write-Warning '安装包继承了构建目录的完整性标记。不要直接双击 dist 里的 exe；请用“安装飞智底座时钟.cmd”或解压 ZIP 后运行。'
}

if ($OutDir) {
    if (-not (Test-Path -LiteralPath $OutDir)) { New-Item -ItemType Directory -Path $OutDir | Out-Null }
    foreach ($source in @($artifact, $launcher, $zip)) {
        Copy-Item -LiteralPath $source -Destination (Join-Path $OutDir (Split-Path -Leaf $source)) -Force
    }
    Write-Output ('已复制到：' + $OutDir)

    # 某些沙箱目录会给文件打上强制完整性标签，导致安装包双击后无权创建临时目录。
    $copiedAcl = icacls (Join-Path $OutDir (Split-Path -Leaf $artifact)) | Out-String
    if ($copiedAcl -match 'Mandatory Level') {
        Write-Warning '目标文件带有强制完整性标签，可能无法直接双击运行，建议使用启动器或解压 ZIP。'
    }
}
