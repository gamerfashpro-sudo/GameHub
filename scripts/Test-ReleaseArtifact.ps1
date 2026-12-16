[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ArchivePath,
    [Parameter(Mandatory = $true)]
    [string]$ChecksumPath,
    [Parameter(Mandatory = $true)]
    [string]$ManifestPath
)

$ErrorActionPreference = 'Stop'

$archive = (Resolve-Path -LiteralPath $ArchivePath).Path
$checksum = (Resolve-Path -LiteralPath $ChecksumPath).Path
$manifestFile = (Resolve-Path -LiteralPath $ManifestPath).Path

if ((Get-Item -LiteralPath $archive).Length -le 0) {
    throw "Release archive is empty: $archive"
}

$checksumLine = (Get-Content -LiteralPath $checksum -Raw).Trim()
if ($checksumLine -notmatch '^(?<hash>[0-9a-fA-F]{64})\s+\*?(?<file>.+)$') {
    throw "Checksum file has an invalid format: $checksum"
}
$expectedHash = $Matches.hash.ToLowerInvariant()
$checksumFileName = $checksumLine -replace '^[0-9a-fA-F]{64}\s+\*?', ''
if ([IO.Path]::GetFileName($checksumFileName) -ne [IO.Path]::GetFileName($archive)) {
    throw 'Checksum file refers to a different archive.'
}

$actualHash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actualHash -ne $expectedHash) {
    throw "SHA-256 mismatch. Expected $expectedHash, got $actualHash."
}

$manifest = Get-Content -LiteralPath $manifestFile -Raw | ConvertFrom-Json
if ($manifest.application -ne 'GameHub') { throw 'Manifest application is not GameHub.' }
if ($manifest.runtime -ne 'win-x64') { throw 'Manifest runtime is not win-x64.' }
if ($manifest.archiveSha256 -ne $actualHash) { throw 'Manifest archiveSha256 does not match the archive.' }

Add-Type -AssemblyName System.IO.Compression
$archiveStream = [IO.File]::OpenRead($archive)
$zip = [IO.Compression.ZipArchive]::new($archiveStream, [IO.Compression.ZipArchiveMode]::Read, $false)
try {
    $entries = @{}
    foreach ($entry in $zip.Entries) {
        $normalizedName = $entry.FullName.TrimStart('/')
        if ($entry.Length -gt 0) { $entries[$normalizedName] = $entry }
    }

    $required = @('GameHub.App.exe', 'GameHub.App.dll', 'GameHub.Core.dll', 'GameHub.Infrastructure.dll')
    foreach ($name in $required) {
        if (-not $entries.ContainsKey($name)) { throw "Archive is missing required payload: $name" }
    }

    # Read every file stream so corrupt compressed entries are detected, not just the ZIP directory.
    foreach ($entry in $zip.Entries) {
        if ($entry.FullName.EndsWith('/')) { continue }
        $entryStream = $entry.Open()
        try {
            $entryStream.CopyTo([IO.Stream]::Null)
        }
        finally {
            $entryStream.Dispose()
        }
    }
}
finally {
    $zip.Dispose()
}

Write-Host "Release artifact verified: $archive"
Write-Host "SHA-256: $actualHash"
Write-Host 'Required GameHub binaries are present and all ZIP entries are readable.'
