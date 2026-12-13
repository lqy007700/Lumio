# Runs only in a disposable Windows runner, never on a developer's desktop.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Installer lifecycle tests require a GitHub-hosted Windows runner.'
}
$full = (Resolve-Path artifacts/release/Lumio-Setup-x64.exe).Path
$lite = (Resolve-Path artifacts/release/Lumio-Lite-Setup-x64.exe).Path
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
$hashes = @{}
foreach ($edition in 'Full','Lite') {
    $infix = if ($edition -eq 'Lite') { '-Lite' } else { '' }
    $hashes[$edition] = (Get-FileHash "artifacts/package/$edition/Lumio.exe").Hash
    $dest = "artifacts/portable-test/$edition"
    Expand-Archive -LiteralPath "artifacts/release/Lumio$infix-Portable-x64.zip" -DestinationPath $dest
    if ((Get-FileHash "$dest/Lumio.exe").Hash -ne $hashes[$edition]) { throw "$edition portable executable differs" }
}
if ($hashes.Full -eq $hashes.Lite) { throw 'Edition binaries must differ' }

function Test-LumioUpdate([string]$Mode, [string]$Folder, [string]$Installer, [string]$Expected) {
    $target = Join-Path $Folder 'Lumio.exe'
    $arguments = @('/SP-', '/SILENT', '/NORESTART', '/NOCLOSEAPPLICATIONS', '/SUPPRESSMSGBOXES',
        "/LUMIOUPDATE=$Mode", "/DIR=`"$Folder`"")
    # The updated tray app is intentionally long-lived, so wait only for setup itself.
    $setup = Start-Process -FilePath $Installer -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (!$setup.WaitForExit(60000) -or $setup.ExitCode -ne 0) { throw "Update failed in $Mode mode" }
    if ((Get-FileHash -LiteralPath $target).Hash -ne $Expected) { throw "Wrong $Mode binary after update" }
    Start-Sleep -Seconds 3
    $started = Get-Process -Name Lumio -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $target }
    if (!$started) { throw "Updated $Mode app failed to restart" }
    $started | Stop-Process -Force
    $started.WaitForExit()
    Write-Host "Verified $Mode update and restart"
}

$portableDir = (New-Item -ItemType Directory -Path 'artifacts/portable-test/更新 测试').FullName
Copy-Item 'artifacts/package/Full/Lumio.exe' -Destination $portableDir
Test-LumioUpdate portable $portableDir $lite $hashes.Lite
if ((Test-Path $registration) -or (Test-Path $shortcut) -or
    @(Get-ChildItem -LiteralPath $portableDir -Force).Count -ne 1) { throw 'Portable update created extra files or registered an installation' }

# A private .NET root containing only the host, with no desktop runtime.
$previous = $env:DOTNET_ROOT_X64
try {
    $emptyRoot = New-Item -ItemType Directory -Path 'artifacts/no-desktop-runtime'
    Copy-Item -LiteralPath "$env:DOTNET_ROOT/host" -Destination $emptyRoot.FullName -Recurse
    $env:DOTNET_ROOT_X64 = $emptyRoot.FullName
    $log = Join-Path $emptyRoot.FullName 'setup.log'
    $probe = Start-Process -FilePath $lite -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/LOG=`"$log`"" -WindowStyle Hidden -Wait -PassThru
    if ($probe.ExitCode -eq 0 -or (Test-Path $app) -or (Test-Path $registration) -or
        !(Select-String -LiteralPath $log -SimpleMatch 'Lumio Lite runtime check failed' -Quiet)) {
        throw 'Lite did not stop cleanly when the desktop runtime was missing'
    }
    Write-Host 'Missing desktop runtime handled before installation'
    Invoke-Installer $full
    if ((Get-FileHash $app).Hash -ne $hashes.Full) { throw 'Full installation failed' }
} finally {
    $env:DOTNET_ROOT_X64 = $previous
}

foreach ($edition in 'Full','Lite','Lite','Full') {
    if ($edition -eq 'Lite') { Invoke-Installer $lite } else { Invoke-Installer $full }
    if ((Get-FileHash $app).Hash -ne $hashes[$edition] -or !(Test-Path $shortcut) -or
        (Get-ItemPropertyValue -Path $registration -Name DisplayName) -ne "Lumio $edition") {
        throw "$edition install or switch failed"
    }
    $check = Start-Process -FilePath $app -ArgumentList '--check-runtime' -WindowStyle Hidden -PassThru -Wait
    if ($check.ExitCode -ne 0) { throw "$edition did not start" }
    Write-Host "$edition installation and startup verified"
}
if (Test-LumioStartup) { throw 'Unexpected startup change' }
if (!(Test-Path $run)) { New-Item -Path $run -Force | Out-Null }
Set-ItemProperty -Path $run -Name Lumio -Value "`"$app`" --background"
if (!(Test-LumioStartup)) { throw 'Startup entry was not created for the uninstall test' }
Test-LumioUpdate installed $install $full $hashes.Full
if (!(Test-LumioStartup) -or !(Test-Path $uninstall) -or !(Test-Path $shortcut)) { throw 'Installed update lost registration' }
Test-LumioUpdate portable $portableDir $full $hashes.Full
if ((Get-ItemPropertyValue -Path $registration -Name InstallLocation).TrimEnd('\') -ne $install) {
    throw 'Portable update changed the installation path'
}
Invoke-Installer $uninstall
if ((Test-Path $app) -or (Test-Path $registration) -or (Test-Path $shortcut) -or
    (Test-LumioStartup)) { throw 'Uninstall cleanup failed' }
Write-Host 'Uninstall verified'
