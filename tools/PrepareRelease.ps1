param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [string]$PublishDirectory = "",

    [switch]$PortableOnly
)

$ErrorActionPreference = "Stop"
if ($Version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(?:-(?:alpha|beta|rc)\.[0-9]+)?$') {
    throw "Unsupported release version: $Version"
}
$projectRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot ".."))
if ([string]::IsNullOrWhiteSpace($PublishDirectory)) {
    $PublishDirectory = Join-Path $projectRoot "publish"
}
$PublishDirectory = [System.IO.Path]::GetFullPath($PublishDirectory)
$releaseRoot = [System.IO.Path]::GetFullPath((Join-Path $projectRoot ("release\v" + $Version)))
$uploadDirectory = Join-Path $releaseRoot "upload"

$executable = Join-Path $PublishDirectory "ScreenCards.exe"
$license = Join-Path $PublishDirectory "LICENSE"
$binaryNotice = Join-Path $PublishDirectory "BINARY-DISTRIBUTION-NOTICE.md"
$dotnetLicenses = Join-Path $PublishDirectory "licenses"
$thirdPartyNotices = Join-Path $dotnetLicenses "dotnet\THIRD-PARTY-NOTICES.txt"

foreach ($requiredPath in @($executable, $license, $binaryNotice, $dotnetLicenses, $thirdPartyNotices)) {
    if (-not (Test-Path -LiteralPath $requiredPath)) {
        throw "Required release input is missing: $requiredPath"
    }
}

New-Item -ItemType Directory -Path $uploadDirectory -Force | Out-Null

$releaseExecutableName = "ScreenCards_$Version.exe"
$gzipName = "$releaseExecutableName.gz"
$portableArchiveName = "ScreenCards_${Version}_portable_win-x64.zip"
$releaseExecutable = Join-Path $uploadDirectory $releaseExecutableName
$gzipPath = Join-Path $uploadDirectory $gzipName
$portableArchive = Join-Path $uploadDirectory $portableArchiveName
$releaseLicense = Join-Path $uploadDirectory "LICENSE.txt"
$releaseNotices = Join-Path $uploadDirectory "THIRD-PARTY-NOTICES.txt"
$versionFile = Join-Path $uploadDirectory "version.json"
if ($PortableOnly -and (Test-Path -LiteralPath $releaseExecutable)) {
    throw "Move the existing standalone executable out of the upload folder before preparing a portable-only package."
}
if (-not $PortableOnly) {
    Copy-Item -LiteralPath $executable -Destination $releaseExecutable -Force
}
Copy-Item -LiteralPath $license -Destination $releaseLicense -Force
Copy-Item -LiteralPath $thirdPartyNotices -Destination $releaseNotices -Force
Compress-Archive -LiteralPath $executable, $license, $binaryNotice, $dotnetLicenses -DestinationPath $portableArchive -Force

$inputStream = [System.IO.File]::OpenRead($executable)
try {
    $outputStream = [System.IO.File]::Create($gzipPath)
    try {
        $gzip = [System.IO.Compression.GZipStream]::new(
            $outputStream, [System.IO.Compression.CompressionLevel]::Optimal, $true)
        try {
            $inputStream.CopyTo($gzip)
        } finally {
            $gzip.Dispose()
        }
    } finally {
        $outputStream.Dispose()
    }
} finally {
    $inputStream.Dispose()
}

$versionParts = $Version -split '-'
$channel = if ($versionParts.Count -gt 1) { ($versionParts[1] -split '\.')[0] } else { "stable" }
$build = if ($versionParts.Count -gt 1) { [int](($versionParts[1] -split '\.')[-1]) } else { 0 }
$releaseInfo = [ordered]@{
    product = "ScreenCards"
    version = $versionParts[0]
    channel = $channel
    build = $build
    tag = "v$Version"
    portable = $portableArchiveName
    gzip = $gzipName
}
if (-not $PortableOnly) { $releaseInfo.executable = $releaseExecutableName }
$releaseInfo | ConvertTo-Json | Set-Content -LiteralPath $versionFile -Encoding utf8

$files = @($portableArchive, $gzipPath, $releaseLicense, $releaseNotices, $versionFile)
if (-not $PortableOnly) { $files += $releaseExecutable }
$hashLines = foreach ($file in $files) {
    $hash = Get-FileHash -LiteralPath $file -Algorithm SHA256
    "{0}  {1}" -f $hash.Hash.ToLowerInvariant(), [System.IO.Path]::GetFileName($file)
}
$hashLines | Set-Content -LiteralPath (Join-Path $uploadDirectory "SHA256SUMS.txt") -Encoding utf8

Write-Host "Release files are ready in: $uploadDirectory"
Get-ChildItem -LiteralPath $uploadDirectory | Select-Object Name, Length, LastWriteTime
