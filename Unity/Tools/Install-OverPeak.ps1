#requires -Version 5.1
<#
.SYNOPSIS
Install the supplied OverPeak 0.72 base and ARM64 split together.
.EXAMPLE
.\Install-OverPeak.ps1 -Xapk '.\OverPeak+_+Action+Game_0.72_APKPure.xapk' -AdbPath 'C:\platform-tools\adb.exe'
.EXAMPLE
.\Install-OverPeak.ps1 -VerifyOnly
.NOTES
Default input is the only XAPK beside this script. By default adb.exe must be on PATH.
Use -Serial when multiple devices are attached. Installation can update an existing
copy with the same signing certificate. No uninstall, data clear or downgrade is attempted.
Hashes check the supplied file pair only. They do not establish publisher authenticity.
#>
[CmdletBinding()]
param(
    [Parameter(Position=0)][string]$Xapk,
    [string]$AdbPath = 'adb.exe',
    [string]$Serial,
    [switch]$VerifyOnly
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$expected = @(
    @{Name='com.rusergames.overpeak.apk'; Size=300589414; Hash='7a5a91d07ce871c9d8ed463f5a70b6e2197848558ce0e27b63edde2ce8faa645'}
    @{Name='config.arm64_v8a.apk'; Size=37471044; Hash='8e29d83ce225567b67193ba7b117d2fb6347f89792e14abc9ec94ab5f2cdc48c'}
)
if (-not $Xapk) {
    $files = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.xapk' -File)
    if ($files.Count -ne 1) { throw 'Specify -Xapk with the path to the OverPeak 0.72 XAPK.' }
    $Xapk = $files[0].FullName
}
if (-not (Test-Path -LiteralPath $Xapk -PathType Leaf)) { throw "File missing: $Xapk" }
$archive = (Get-Item -LiteralPath $Xapk).FullName
Add-Type -AssemblyName System.IO.Compression.FileSystem
$work = Join-Path ([IO.Path]::GetTempPath()) ('OverPeak-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work
try {
    $apks = @()
    $zip = [System.IO.Compression.ZipFile]::OpenRead($archive)
    try {
        $entries = @($zip.Entries | Where-Object { $_.FullName -like '*.apk' })
        if ($entries.Count -ne 2) { throw 'Expected exactly two APK files for OverPeak 0.72.' }
        foreach ($spec in $expected) {
            $found = @($entries | Where-Object { $_.FullName -ceq $spec.Name })
            if ($found.Count -ne 1 -or $found[0].Length -ne $spec.Size) {
                throw "Missing, duplicate or wrong size: $($spec.Name)"
            }
            $dest = Join-Path $work $spec.Name
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($found[0], $dest)
            if ((Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -ne $spec.Hash) {
                throw "SHA-256 mismatch: $($spec.Name). Installation stopped."
            }
            $apks += $dest
            Write-Host "Verified $($spec.Name)"
        }
    } finally { $zip.Dispose() }
    if ($VerifyOnly) { Write-Host 'Verification complete. No device contacted.'; return }

    $adb = Get-Command -Name $AdbPath -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $adb) { throw 'adb.exe not found. Supply -AdbPath with the full path to Android Platform Tools adb.exe.' }
    $exe = $adb.Source
    $devices = @(& $exe devices)
    if ($LASTEXITCODE -ne 0) { throw 'ADB could not list devices.' }
    $online = @($devices | ForEach-Object { if ($_ -match '^(\S+)\s+device\s*$') { $Matches[1] } })
    if (-not $Serial) {
        if ($online.Count -ne 1) {
            throw "Connect one device, enable USB debugging and approve this PC, or specify -Serial. ADB output: $($devices -join ' ')"
        }
        $Serial = $online[0]
    }
    if ($online -cnotcontains $Serial) { throw "Device $Serial is not online and authorized. Check adb devices." }
    $sdk = & $exe -s $Serial shell getprop ro.build.version.sdk
    if ($LASTEXITCODE -ne 0 -or "$sdk" -notmatch '^\d+$' -or [int]$sdk -lt 25) {
        throw 'Could not confirm Android API 25 or newer on this device.'
    }
    $abis = & $exe -s $Serial shell getprop ro.product.cpu.abilist
    if ($LASTEXITCODE -ne 0 -or ("$abis" -split ',') -notcontains 'arm64-v8a') {
        throw "This APK pair requires arm64-v8a. Reported ABIs: $abis"
    }
    Write-Host "Installing OverPeak 0.72 on $Serial. Approve the installation on the phone if prompted."
    & $exe -s $Serial install-multiple -r @apks
    if ($LASTEXITCODE -ne 0) {
        throw 'Android rejected installation. See ADB output above. A newer version or a different signing certificate can block updates. Nothing was uninstalled.'
    }
    Write-Host 'Installation succeeded. Open OverPeak on your device.'
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction Continue
}
