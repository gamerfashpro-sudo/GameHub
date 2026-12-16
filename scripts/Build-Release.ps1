[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$OutputDirectory = 'artifacts',
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

if (-not $IsWindows -and $env:OS -ne 'Windows_NT') {
    throw 'GameHub uses WinUI 3 and must be built on Windows 10/11.'
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $repoRoot
try {
    $outputRoot = Join-Path $repoRoot $OutputDirectory
    $version = '0.1.0'
    $releaseName = "GameHub-v$version"
    $publishDirectory = Join-Path $outputRoot 'GameHub-win-x64'
    $archivePath = Join-Path $outputRoot "$releaseName.zip"
    $checksumPath = "$archivePath.sha256"
    $manifestPath = Join-Path $outputRoot "$releaseName.manifest.json"

    New-Item -ItemType Directory -Force -Path $outputRoot | Out-Null
    if (Test-Path $publishDirectory) { Remove-Item $publishDirectory -Recurse -Force }
    if (Test-Path $archivePath) { Remove-Item $archivePath -Force }
    if (Test-Path $checksumPath) { Remove-Item $checksumPath -Force }
    if (Test-Path $manifestPath) { Remove-Item $manifestPath -Force }

    dotnet --info
    if ($LASTEXITCODE -ne 0) { throw 'The .NET SDK is unavailable.' }

    dotnet restore GameHub.sln
    if ($LASTEXITCODE -ne 0) { throw 'NuGet restore failed.' }

    dotnet build GameHub.sln --configuration $Configuration --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }

    if (-not $SkipTests) {
        dotnet test tests/GameHub.Tests/GameHub.Tests.csproj --configuration $Configuration --no-build --logger 'console;verbosity=normal'
        if ($LASTEXITCODE -ne 0) { throw 'Unit tests failed.' }
    }

    dotnet publish src/GameHub.App/GameHub.App.csproj `
        --configuration $Configuration `
        --runtime win-x64 `
        --self-contained true `
        -p:WindowsPackageType=None `
        -p:WindowsAppSDKSelfContained=true `
        --output $publishDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Windows x64 publish failed.' }

    $requiredPayload = @('GameHub.exe', 'GameHub.dll', 'GameHub.Core.dll', 'GameHub.Infrastructure.dll')
    foreach ($file in $requiredPayload) {
        $payloadPath = Join-Path $publishDirectory $file
        if (-not (Test-Path -LiteralPath $payloadPath -PathType Leaf)) {
            throw "Publish output is missing required file: $payloadPath"
        }
        if ((Get-Item -LiteralPath $payloadPath).Length -le 0) {
            throw "Publish output contains an empty required file: $payloadPath"
        }
    }

    Compress-Archive -Path (Join-Path $publishDirectory '*') -DestinationPath $archivePath -CompressionLevel Optimal
    $hash = (Get-FileHash -Path $archivePath -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path $archivePath -Leaf)" | Set-Content -Path $checksumPath -Encoding ascii

    $manifest = [ordered]@{
        application = 'GameHub'
        version = '0.1.0'
        runtime = 'win-x64'
        configuration = $Configuration
        commit = (& git rev-parse HEAD 2>$null)
        archiveSha256 = $hash
        createdUtc = [DateTime]::UtcNow.ToString('o')
    }
    if ($LASTEXITCODE -ne 0) { $manifest.commit = 'unknown' }
    $manifest | ConvertTo-Json -Depth 4 | Set-Content -Path $manifestPath -Encoding utf8

    & (Join-Path $PSScriptRoot 'Test-ReleaseArtifact.ps1') `
        -ArchivePath $archivePath `
        -ChecksumPath $checksumPath `
        -ManifestPath $manifestPath

    Write-Host "Release package: $archivePath"
    Write-Host "SHA-256: $hash"
    Write-Host "Manifest: $manifestPath"
}
finally {
    Pop-Location
}
