[CmdletBinding()]
param(
    [string]$DotNet = 'dotnet',
    [string]$Iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    [string]$Tag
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

    & $DotNet publish Lumio/Lumio.csproj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:ContinuousIntegrationBuild=true -o $package
    if ($LASTEXITCODE) { throw 'dotnet publish failed' }
    $exe = Join-Path $package 'Lumio.exe'
    if ((Get-Item $exe).VersionInfo.FileVersion -ne "$version.0") { throw 'Unexpected published version' }
    $test = Start-Process -FilePath $exe -ArgumentList '--self-test','artifacts/package-tests' -WindowStyle Hidden -Wait -PassThru
    $log = Get-Content artifacts/package-tests/test.log -Encoding UTF8
    $log
    if ($test.ExitCode -ne 0 -or $log[-1] -ne 'OK') { throw 'Lumio self-test failed' }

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
    $zip = Join-Path $out 'Lumio-Portable-x64.zip'
    Compress-Archive -LiteralPath $exe,"$package/LICENSE.txt","$package/THIRD-PARTY-NOTICES.txt" -DestinationPath $zip -Force
    & $Iscc /Qp "/DAppVersion=$version" packaging/Lumio.iss
    if ($LASTEXITCODE) { throw 'Inno Setup compilation failed' }
    $setup = Join-Path $out 'Lumio-Setup-x64.exe'
    Get-FileHash -Algorithm SHA256 -LiteralPath $setup,$zip | ForEach-Object {
        '{0}  {1}' -f $_.Hash.ToLowerInvariant(), (Split-Path $_.Path -Leaf)
    } | Set-Content "$out/SHA256SUMS.txt" -Encoding ASCII
    Get-Content "$out/SHA256SUMS.txt"
} finally {
    Pop-Location
}
