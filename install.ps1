$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot 'DockClock.build.exe'
$targetDir = Join-Path $env:LOCALAPPDATA 'Programs\DockClock'
$target = Join-Path $targetDir 'DockClock.exe'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$desktopLink = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Flydigi Dock Clock.lnk'

if (-not (Test-Path -LiteralPath $source)) { throw "Missing build: $source" }
if (-not (Test-Path -LiteralPath $targetDir)) { New-Item -ItemType Directory -Path $targetDir | Out-Null }
if (Get-Process DockClock -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $target }) {
    throw 'Close the installed DockClock before updating it.'
}
Copy-Item -LiteralPath $source -Destination $target -Force
if ((Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $target).Hash) {
    throw 'Installed executable verification failed.'
}
$sourceSettings = Join-Path $PSScriptRoot 'DockClock.ini'
$targetSettings = Join-Path $targetDir 'DockClock.ini'
if (-not (Test-Path -LiteralPath $targetSettings) -and (Test-Path -LiteralPath $sourceSettings)) {
    Copy-Item -LiteralPath $sourceSettings -Destination $targetSettings
}

$command = '"' + $target + '" --tray'
Set-ItemProperty -Path $run -Name 'FlydigiDockClock' -Value $command
if ((Get-ItemProperty -Path $run -Name 'FlydigiDockClock').FlydigiDockClock -ne $command) {
    throw 'Login startup verification failed.'
}
$approved = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
if (Test-Path $approved) {
    $state = (Get-ItemProperty -Path $approved -Name 'FlydigiDockClock' -ErrorAction SilentlyContinue).FlydigiDockClock
    if ($state -and $state.Length -gt 0 -and ($state[0] -eq 3 -or $state[0] -eq 7)) {
        $state[0] = 2
        Set-ItemProperty -Path $approved -Name 'FlydigiDockClock' -Value $state
    }
}

$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($desktopLink)
$shortcut.TargetPath = $target
$shortcut.WorkingDirectory = $targetDir
$shortcut.Description = 'Flydigi CD2 dock clock'
$shortcut.Save()
Write-Output "Installed: $target"
Write-Output "Startup: $command"
Write-Output "Desktop shortcut: $desktopLink"
