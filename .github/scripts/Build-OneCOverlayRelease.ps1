param(
    [Parameter(Mandatory = $true)]
    [string]$TagName
)

$ErrorActionPreference = "Stop"

$releasePrefix = "onec-overlay-v"
$fullArchiveName = "OneCOverlayClient-win-x64-full.zip"
$deltaArchiveName = "OneCOverlayClient-win-x64-delta.zip"
$manifestName = "OneCOverlayClient-update-manifest.json"

$tagMatch = [regex]::Match(
    $TagName,
    "^onec-overlay-v(?<version>\d+\.\d+\.\d+)$",
    [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)

if (-not $tagMatch.Success) {
    throw "Недопустимый тег релиза OneCOverlayClient: $TagName"
}

$versionString = $tagMatch.Groups["version"].Value
$version = [Version]$versionString
$repository = $env:GITHUB_REPOSITORY
if ([string]::IsNullOrWhiteSpace($repository)) {
    throw "Не задан GITHUB_REPOSITORY."
}

$root = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
$project = Join-Path $root "RequestManagement.OneCOverlayClient/RequestManagement.OneCOverlayClient.csproj"
$artifactRoot = Join-Path $root "artifacts/onec-overlay"
$publishDirectory = Join-Path $artifactRoot "publish"
$releaseDirectory = Join-Path $artifactRoot "release"
$previousDirectory = Join-Path $artifactRoot "previous"

if (Test-Path $artifactRoot) {
    Remove-Item -LiteralPath $artifactRoot -Recurse -Force
}

New-Item -ItemType Directory -Path $publishDirectory, $releaseDirectory -Force | Out-Null

Write-Host "Публикация OneCOverlayClient v$versionString..."

$publishArguments = @(
    "publish", $project,
    "--configuration", "Release",
    "--framework", "net9.0-windows10.0.26100.0",
    "--runtime", "win-x64",
    "--self-contained", "true",
    "--output", $publishDirectory,
    "-p:PublishSingleFile=false",
    "-p:PublishReadyToRun=true",
    "-p:Version=$versionString",
    "-p:AssemblyVersion=$versionString",
    "-p:FileVersion=$versionString",
    "-p:InformationalVersion=$versionString",
    "-p:DebugType=None",
    "-p:DebugSymbols=false"
)

& dotnet @publishArguments
if ($LASTEXITCODE -ne 0) {
    throw "Публикация OneCOverlayClient завершилась с кодом $LASTEXITCODE."
}

$headers = @{
    Accept = "application/vnd.github+json"
    Authorization = "Bearer $env:GITHUB_TOKEN"
    "X-GitHub-Api-Version" = "2022-11-28"
    "User-Agent" = "OneCOverlayClient-Release"
}

$releaseApi = "https://api.github.com/repos/$repository/releases?per_page=100"
$existingReleases = Invoke-RestMethod -Uri $releaseApi -Headers $headers -Method Get

$previousCandidates = @(
    foreach ($release in $existingReleases) {
        if ($release.draft -or $release.prerelease) {
            continue
        }

        # Incomplete releases must not be used as a delta baseline.
        $fullArchiveAsset = $release.assets |
            Where-Object { $_.name -eq $fullArchiveName } |
            Select-Object -First 1
        if ($null -eq $fullArchiveAsset) {
            continue
        }

        $tagMatch = [regex]::Match(
            [string]$release.tag_name,
            "^$releasePrefix(?<candidateVersion>\d+\.\d+\.\d+)$",
            [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)

        if (-not $tagMatch.Success) {
            continue
        }

        $candidateVersion = [Version]$tagMatch.Groups["candidateVersion"].Value
        if ($candidateVersion -lt $version) {
            [PSCustomObject]@{
                Version = $candidateVersion
                Release = $release
            }
        }
    }
)

$previousVersion = $null
$previousInventory = @()

if ($previousCandidates.Count -gt 0) {
    $previous = $previousCandidates | Sort-Object Version | Select-Object -Last 1
    $previousVersion = $previous.Version.ToString(3)
    $previousAsset = $previous.Release.assets |
        Where-Object { $_.name -eq $fullArchiveName } |
        Select-Object -First 1

    if ($null -eq $previousAsset) {
        throw "В предыдущем релизе $($previous.Release.tag_name) отсутствует полный архив $fullArchiveName."
    }

    Write-Host "Загрузка базового архива из релиза $($previous.Release.tag_name)..."
    $previousArchivePath = Join-Path $artifactRoot "previous-full.zip"
    $assetHeaders = @{
        Authorization = "Bearer $env:GITHUB_TOKEN"
        Accept = "application/octet-stream"
        "X-GitHub-Api-Version" = "2022-11-28"
        "User-Agent" = "OneCOverlayClient-Release"
    }
    Invoke-WebRequest -Uri $previousAsset.url -Headers $assetHeaders -OutFile $previousArchivePath

    New-Item -ItemType Directory -Path $previousDirectory -Force | Out-Null
    Expand-Archive -LiteralPath $previousArchivePath -DestinationPath $previousDirectory -Force
}

function Get-FileInventory {
    param([Parameter(Mandatory = $true)][string]$Directory)

    $files = @(Get-ChildItem -LiteralPath $Directory -File -Recurse | Sort-Object FullName)
    $inventory = foreach ($file in $files) {
        $relativePath = [System.IO.Path]::GetRelativePath($Directory, $file.FullName).Replace("\", "/")
        $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()

        [PSCustomObject]@{
            path = $relativePath
            size = [long]$file.Length
            sha256 = $hash
        }
    }

    return @($inventory)
}

function New-ZipArchive {
    param(
        [Parameter(Mandatory = $true)][string]$SourceDirectory,
        [Parameter(Mandatory = $true)][AllowEmptyCollection()][string[]]$RelativePaths,
        [Parameter(Mandatory = $true)][string]$DestinationPath
    )

    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem

    $stream = [System.IO.File]::Open(
        $DestinationPath,
        [System.IO.FileMode]::CreateNew,
        [System.IO.FileAccess]::ReadWrite,
        [System.IO.FileShare]::None)

    try {
        $archive = [System.IO.Compression.ZipArchive]::new(
            $stream,
            [System.IO.Compression.ZipArchiveMode]::Create,
            $false)

        try {
            foreach ($relativePath in $RelativePaths) {
                $sourcePath = Join-Path $SourceDirectory $relativePath.Replace("/", [System.IO.Path]::DirectorySeparatorChar)
                if (-not (Test-Path -LiteralPath $sourcePath -PathType Leaf)) {
                    throw "Не найден файл для архивации: $relativePath"
                }

                [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $archive,
                    $sourcePath,
                    $relativePath,
                    [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
            }
        }
        finally {
            $archive.Dispose()
        }
    }
    finally {
        $stream.Dispose()
    }
}

$currentInventory = Get-FileInventory -Directory $publishDirectory
if ($currentInventory.Count -eq 0) {
    throw "Папка публикации OneCOverlayClient пуста."
}

if (Test-Path $previousDirectory) {
    $previousInventory = Get-FileInventory -Directory $previousDirectory
}

$previousByPath = @{}
foreach ($file in $previousInventory) {
    $previousByPath[$file.path] = $file
}

$currentByPath = @{}
foreach ($file in $currentInventory) {
    $currentByPath[$file.path] = $file
}

$changedPaths = @(
    foreach ($file in $currentInventory) {
        if (-not $previousByPath.ContainsKey($file.path) -or
            $previousByPath[$file.path].sha256 -ne $file.sha256) {
            $file.path
        }
    }
)

$removedPaths = @(
    foreach ($file in $previousInventory) {
        if (-not $currentByPath.ContainsKey($file.path)) {
            $file.path
        }
    }
)

$fullArchivePath = Join-Path $releaseDirectory $fullArchiveName
$deltaArchivePath = Join-Path $releaseDirectory $deltaArchiveName

New-ZipArchive -SourceDirectory $publishDirectory -RelativePaths @($currentInventory | ForEach-Object { $_.path }) -DestinationPath $fullArchivePath
New-ZipArchive -SourceDirectory $publishDirectory -RelativePaths $changedPaths -DestinationPath $deltaArchivePath

function Get-ArchiveDescriptor {
    param([Parameter(Mandatory = $true)][string]$Path)

    $file = Get-Item -LiteralPath $Path
    $hash = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()

    return [ordered]@{
        name = $file.Name
        size = [long]$file.Length
        sha256 = $hash
    }
}

$manifest = [ordered]@{
    schemaVersion = 1
    version = $versionString
    previousVersion = $previousVersion
    deltaArchive = (Get-ArchiveDescriptor -Path $deltaArchivePath)
    fullArchive = (Get-ArchiveDescriptor -Path $fullArchivePath)
    files = @($currentInventory | ForEach-Object {
        [ordered]@{
            path = $_.path
            size = $_.size
            sha256 = $_.sha256
        }
    })
    removedFiles = @($removedPaths)
}

$manifestPath = Join-Path $releaseDirectory $manifestName
$manifest |
    ConvertTo-Json -Depth 10 |
    Set-Content -LiteralPath $manifestPath -Encoding utf8NoBOM

"RELEASE_VERSION=$versionString" |
    Out-File -FilePath $env:GITHUB_ENV -Append -Encoding utf8

Write-Host "Версия: $versionString"
Write-Host "Базовая версия: $(if ($previousVersion) { $previousVersion } else { 'нет (полный пакет)' })"
Write-Host "Файлов в сборке: $($currentInventory.Count)"
Write-Host "Изменённых/добавленных файлов: $($changedPaths.Count)"
Write-Host "Удалённых файлов: $($removedPaths.Count)"
Write-Host "Размер полного архива: $((Get-Item $fullArchivePath).Length) байт"
Write-Host "Размер дельта-архива: $((Get-Item $deltaArchivePath).Length) байт"
Write-Host "Манифест: $manifestPath"
