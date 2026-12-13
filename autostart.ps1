param([switch]$Disable)
$ErrorActionPreference = 'Stop'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$name = 'FlydigiDockClock'

if ($Disable) {
    Remove-ItemProperty -Path $run -Name $name -ErrorAction SilentlyContinue
    if ((Get-ItemProperty -Path $run -Name $name -ErrorAction SilentlyContinue).$name) {
        throw 'Startup entry still exists after removal.'
    }
    Write-Output 'Login startup disabled.'
    return
}

$exe = Join-Path $env:LOCALAPPDATA 'Programs\DockClock\DockClock.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw 'Run install.ps1 before enabling startup.' }
$value = '"' + $exe + '" --tray'
Set-ItemProperty -Path $run -Name $name -Value $value
$approved = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
if (Test-Path $approved) {
    $state = (Get-ItemProperty -Path $approved -Name $name -ErrorAction SilentlyContinue).$name
    if ($state -and $state.Length -gt 0 -and ($state[0] -eq 3 -or $state[0] -eq 7)) {
        $state[0] = 2
        Set-ItemProperty -Path $approved -Name $name -Value $state
    }
}
$actual = (Get-ItemProperty -Path $run -Name $name).$name
if ($actual -ne $value) { throw 'Startup entry verification failed.' }
Write-Output ('Login startup configured: ' + $actual)
