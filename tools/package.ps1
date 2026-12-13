[CmdletBinding()]
param(
    [string]$DotNet = 'dotnet',
    [string]$Iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    [string]$Tag,
    [switch]$Simulate
)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $version = ([xml](Get-Content Lumio/Lumio.csproj -Raw -Encoding UTF8)).Project.PropertyGroup.Version
    if ($version -notmatch '^\d+\.\d+\.\d+$' -or ($Tag -and $Tag -cne "v$version")) {
        throw "Tag $Tag must match project version v$version"
    }
    if (!(Test-Path -LiteralPath $Iscc)) { throw "Inno Setup 6 compiler not found at $Iscc. Pass -Iscc with its full path." }
    $root = (Get-Location).Path
    $package = Join-Path $root 'artifacts/package'
    $out = Join-Path $root 'artifacts/release'
    $tools = Join-Path $root 'artifacts/build-tools'
    New-Item -ItemType Directory -Force -Path $package,$out,$tools | Out-Null
    $translation = Join-Path $tools 'ChineseSimplified.isl'
    $expected = '7D544B9BB1D142CFA11F2E5D3CC8ABE2E55F8E066C5124E3772675AA236E1278'
    if (!(Test-Path -LiteralPath $translation)) {
        $url = 'https://raw.githubusercontent.com/jrsoftware/issrc/is-6_7_3/Files/Languages/Unofficial/ChineseSimplified.isl'
        Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $translation
    }
    if ((Get-FileHash -LiteralPath $translation).Hash -ne $expected) { throw 'Inno Setup translation checksum mismatch' }

    $sdkRoot = Split-Path (Get-Command $DotNet -CommandType Application).Source -Parent
    # Full runs last so the runtime pack notices below come from its restore.
    foreach ($edition in 'Lite','Full') {
        $target = Join-Path $package $edition
        $publishArgs = if ($edition -eq 'Full') {
            @('--self-contained','true','-p:IncludeNativeLibrariesForSelfExtract=true','-p:EnableCompressionInSingleFile=true')
        } else {
            @('--self-contained','false')
        }
        & $DotNet publish Lumio/Lumio.csproj -c Release -r win-x64 @publishArgs `
            -p:PublishSingleFile=true -p:DebugType=None -p:ContinuousIntegrationBuild=true -o $target
        if ($LASTEXITCODE) { throw "$edition publish failed" }
        $exe = Join-Path $target 'Lumio.exe'
        if ((Get-Item $exe).VersionInfo.FileVersion -ne "$version.0") { throw "Unexpected $edition version" }
        $testDir = "artifacts/package-tests/$edition"
        $previous = $env:DOTNET_ROOT_X64
        $previousErrors = $env:DOTNET_DISABLE_GUI_ERRORS
        try {
            $env:DOTNET_ROOT_X64 = $sdkRoot
            $env:DOTNET_DISABLE_GUI_ERRORS = '1'
            $testMode = if ($Simulate) { '--simulate' } else { '--self-test' }
            $test = Start-Process -FilePath $exe -ArgumentList $testMode,$testDir -WindowStyle Hidden -Wait -PassThru
            if ($test.ExitCode -ne 0) { throw "$edition self-test failed ($($test.ExitCode)), see $testDir/test.log" }
            $log = Get-Content "$testDir/test.log" -Encoding UTF8
            if ($log -notcontains "PASS  updater enabled for $edition") { throw "Incorrect updater edition for $edition" }
            $log
            if ($log[-1] -ne 'OK') { throw "$edition self-test incomplete" }
        } finally {
            $env:DOTNET_ROOT_X64 = $previous
            $env:DOTNET_DISABLE_GUI_ERRORS = $previousErrors
        }
    }
    # Gather the license and notices for the exact runtime packs selected by restore.
    $assets = Get-Content Lumio/obj/project.assets.json -Raw -Encoding UTF8 | ConvertFrom-Json
    $nuget = $assets.project.restore.packagesPath
    $runtimePacks = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies
    $notices = @('System.Management - Copyright (c) Microsoft Corporation (MIT)', '.NET runtime and Windows Desktop (MIT)')
    foreach ($pack in $runtimePacks) {
        if ($pack.name -notmatch '^Microsoft\.(NETCore|WindowsDesktop)\.App\.Runtime\.win-x64$') { continue }
        $runtimeVersion = $pack.version.TrimStart('[').Split(',')[0]
        $folder = Join-Path $nuget "$($pack.name)/$runtimeVersion"
        $notices += Get-ChildItem -LiteralPath $folder -File | Where-Object { $_.Name -match '^(LICENSE(\.TXT)?|THIRD-PARTY-NOTICES\.TXT)$' } | ForEach-Object { Get-Content $_.FullName -Raw -Encoding UTF8 }
    }
    if ($notices.Count -lt 5) { throw 'Runtime licenses are missing' }
    $management = $assets.libraries.PSObject.Properties.Value.path | Where-Object { $_ -like 'system.management/*' }
    $notices += Get-Content (Join-Path $nuget "$management/THIRD-PARTY-NOTICES.TXT") -Raw -Encoding UTF8
    $notices -join "`r`n`r`n" | Set-Content "$package/THIRD-PARTY-NOTICES.txt" -Encoding UTF8
    Copy-Item LICENSE "$package/LICENSE.txt" -Force
    $files = foreach ($edition in 'Full','Lite') {
        $infix = if ($edition -eq 'Lite') { '-Lite' } else { '' }
        $defines = @("/DAppVersion=$version")
        if ($edition -eq 'Lite') { $defines += '/DLite' }
        $zip = Join-Path $out "Lumio$infix-Portable-x64.zip"
        $setup = Join-Path $out "Lumio$infix-Setup-x64.exe"
        Compress-Archive -LiteralPath "$package/$edition/Lumio.exe","$package/LICENSE.txt","$package/THIRD-PARTY-NOTICES.txt" -DestinationPath $zip -Force
        & $Iscc /Q @defines packaging/Lumio.iss | Out-Host
        if ($LASTEXITCODE) { throw "$edition Inno Setup compilation failed" }
        $setup
        $zip
    }
    $fullSize = (Get-Item "$out/Lumio-Setup-x64.exe").Length
    $liteSize = (Get-Item "$out/Lumio-Lite-Setup-x64.exe").Length
    Write-Host ('Full {0} bytes, Lite {1} bytes, reduction {2:P2}' -f $fullSize,$liteSize,(1 - $liteSize/$fullSize))
    if ($liteSize * 10 -ge $fullSize) { throw 'Lite installer must be more than 90% smaller than Full' }
    Get-FileHash -Algorithm SHA256 -LiteralPath $files | ForEach-Object {
        '{0}  {1}' -f $_.Hash.ToLowerInvariant(), (Split-Path $_.Path -Leaf)
    } | Set-Content "$out/SHA256SUMS.txt" -Encoding ASCII
    Get-Content "$out/SHA256SUMS.txt"
    $manifest = [ordered]@{ version = $version }
    foreach ($name in 'Lumio-Setup-x64.exe','Lumio-Lite-Setup-x64.exe') {
        $manifest[$name] = @{
            size = (Get-Item -LiteralPath "$out/$name").Length
            sha256 = (Get-FileHash -LiteralPath "$out/$name" -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    }
    $manifest | ConvertTo-Json -Compress | Set-Content -LiteralPath "$out/update.json" -Encoding ASCII
    foreach ($edition in 'Full','Lite') {
        try {
            $env:DOTNET_ROOT_X64 = $sdkRoot
            $probe = Start-Process -FilePath "$package/$edition/Lumio.exe" -ArgumentList '--verify-update','artifacts/release' -WindowStyle Hidden -Wait -PassThru
            if ($probe.ExitCode -ne 0) { throw "$edition updater rejected the release" }
            Write-Host "$edition updater verified the release manifest, hash, size and installer version"
        } finally {
            $env:DOTNET_ROOT_X64 = $previous
        }
    }
} finally {
    Pop-Location
}
