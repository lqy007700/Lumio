# Runs only in a disposable Windows runner, never on a developer's desktop.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Installer lifecycle tests require a GitHub-hosted Windows runner.'
}
$setup = (Resolve-Path artifacts/release/Lumio-Setup-x64.exe).Path
$install = Join-Path $env:LOCALAPPDATA 'Programs/Lumio'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Lumio.lnk'
$app = Join-Path $install 'Lumio.exe'
$uninstall = Join-Path $install 'unins000.exe'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$registration = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{CFBE98AA-8201-48BD-9F81-F18665F351B4}_is1'
function Test-LumioStartup {
    if (!(Test-Path -LiteralPath $run)) { return $false }
    return (Get-Item -LiteralPath $run).GetValueNames() -contains 'Lumio'
}
function Invoke-Installer([string]$File) {
    $p = Start-Process -FilePath $File -ArgumentList '/VERYSILENT','/NORESTART','/SUPPRESSMSGBOXES' -WindowStyle Hidden -PassThru -Wait
    if ($p.ExitCode -ne 0) { throw "Installer exit code $($p.ExitCode)" }
}
if ((Test-Path $install) -or (Test-Path $registration) -or (Test-Path $shortcut)) { throw 'Expected a clean runner' }
$expected = (Get-FileHash artifacts/package/Lumio.exe).Hash
Expand-Archive -LiteralPath artifacts/release/Lumio-Portable-x64.zip -DestinationPath artifacts/portable-test
if ((Get-FileHash artifacts/portable-test/Lumio.exe).Hash -ne $expected) { throw 'Portable app differs from tested executable' }
foreach ($operation in 'Install','Reinstall') {
    Invoke-Installer $setup
    if ((Get-FileHash $app).Hash -ne $expected -or !(Test-Path $registration) -or !(Test-Path $shortcut)) {
        throw "$operation failed"
    }
    Write-Host "$operation verified"
}
if (Test-LumioStartup) { throw 'Unexpected startup change' }
if (!(Test-Path $run)) { New-Item -Path $run -Force | Out-Null }
Set-ItemProperty -Path $run -Name Lumio -Value "`"$app`" --background"
if (!(Test-LumioStartup)) { throw 'Startup entry was not created for the uninstall test' }
Invoke-Installer $uninstall
if ((Test-Path $app) -or (Test-Path $registration) -or (Test-Path $shortcut) -or
    (Test-LumioStartup)) { throw 'Uninstall cleanup failed' }
Write-Host 'Uninstall verified'
