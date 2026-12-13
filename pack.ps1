param(
    [string]$Iscc,
    [string]$OutDir
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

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
        'D:\Tools\InnoSetup\ISCC.exe'
    )
    foreach ($path in $candidates) {
        if ($path -and (Test-Path -LiteralPath $path)) { return $path }
    }
    $cmd = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw '未找到 ISCC.exe。请先安装 Inno Setup，或用 -Iscc <路径> 指定。'
}

$isccPath = Find-Iscc $Iscc
Write-Output ("Inno Setup: " + $isccPath)

& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'build.ps1')
if ($LASTEXITCODE -ne 0) { throw 'app build failed' }

& $isccPath '/Q' (Join-Path $root 'packaging\DockClock.iss')
if ($LASTEXITCODE -ne 0) { throw 'installer compile failed' }

$artifact = Get-ChildItem (Join-Path $root 'dist') -Filter 'DockClock-Setup-*.exe' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $artifact) { throw '安装包没有生成' }
Write-Output ('安装包：' + $artifact.FullName)

if ($OutDir) {
    if (-not (Test-Path -LiteralPath $OutDir)) { New-Item -ItemType Directory -Path $OutDir | Out-Null }
    $target = Join-Path $OutDir $artifact.Name
    Copy-Item -LiteralPath $artifact.FullName -Destination $target -Force
    Write-Output ('已复制到：' + $target)

    # 某些沙箱目录会给文件打上强制完整性标签，导致安装包双击后无权创建临时目录。
    $acl = icacls $target | Out-String
    if ($acl -match 'Mandatory Level') {
        Write-Warning '目标文件带有强制完整性标签，可能无法直接双击运行，建议复制到普通目录后再试。'
    }
}
