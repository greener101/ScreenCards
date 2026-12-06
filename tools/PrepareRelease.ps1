param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [string]$PublishDirectory = ""
)

$ErrorActionPreference = "Stop"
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

foreach ($requiredPath in @($executable, $license, $binaryNotice, $dotnetLicenses)) {
    if (-not (Test-Path -LiteralPath $requiredPath)) {
        throw "Required release input is missing: $requiredPath"
    }
}

New-Item -ItemType Directory -Path $uploadDirectory -Force | Out-Null
$releaseExecutable = Join-Path $uploadDirectory "ScreenCards.exe"
$portableArchive = Join-Path $uploadDirectory "ScreenCards-portable-win-x64.zip"
Copy-Item -LiteralPath $executable -Destination $releaseExecutable -Force
Compress-Archive -LiteralPath $executable, $license, $binaryNotice, $dotnetLicenses -DestinationPath $portableArchive -Force

$hashLines = foreach ($file in @($releaseExecutable, $portableArchive)) {
    $hash = Get-FileHash -LiteralPath $file -Algorithm SHA256
    "{0}  {1}" -f $hash.Hash.ToLowerInvariant(), [System.IO.Path]::GetFileName($file)
}
$hashLines | Set-Content -LiteralPath (Join-Path $uploadDirectory "SHA256SUMS.txt") -Encoding utf8

Write-Host "Release files are ready in: $uploadDirectory"
Get-ChildItem -LiteralPath $uploadDirectory | Select-Object Name, Length, LastWriteTime
