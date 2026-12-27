param(
    [Parameter(Mandatory = $true)]
    [string]$TagName
)

$ErrorActionPreference = "Stop"

$releasePrefix = "labelprinter-v"
$manifestName = "RequestManagement.LabelPrinter-update-manifest.json"
$fullArchiveName = "RequestManagement.LabelPrinter-win-x64-full.zip"
$deltaArchiveName = "RequestManagement.LabelPrinter-win-x64-delta.zip"
$legacyArchiveName = "RequestManagement.LabelPrinter-win-x64.zip"
$legacyExecutableName = "RequestManagement.LabelPrinter.exe"

$tagMatch = [regex]::Match(
    $TagName,
    "^labelprinter-v(?<version>\d+\.\d+\.\d+)$",
    [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)

if (-not $tagMatch.Success) {
    throw "Недопустимый тег релиза LabelPrinter: $TagName"
}

$versionString = $tagMatch.Groups["version"].Value
$version = [Version]$versionString
$repository = $env:GITHUB_REPOSITORY
if ([string]::IsNullOrWhiteSpace($repository)) {
    throw "Не задан GITHUB_REPOSITORY."
}

$root = (Resolve-Path (Join-Path $PSScriptRoot "../..")).Path
$project = Join-Path $root "RequestManagement.LabelPrinter/RequestManagement.LabelPrinter.csproj"
$artifactRoot = Join-Path $root "artifacts/label-printer"
$legacyPublishDirectory = Join-Path $artifactRoot "legacy-publish"
$publishDirectory = Join-Path $artifactRoot "publish"
$releaseDirectory = Join-Path $artifactRoot "release"
$previousDirectory = Join-Path $artifactRoot "previous"

if (Test-Path $artifactRoot) {
    Remove-Item -LiteralPath $artifactRoot -Recurse -Force
}

New-Item -ItemType Directory -Path $legacyPublishDirectory, $publishDirectory, $releaseDirectory -Force | Out-Null

function Invoke-LabelPrinterPublish {
    param(
        [Parameter(Mandatory = $true)][string]$Destination,
        [Parameter(Mandatory = $true)][bool]$SingleFile
    )

    $singleFileValue = if ($SingleFile) { "true" } else { "false" }
    $publishArguments = @(
        "publish", $project,
        "--configuration", "Release",
        "--framework", "net10.0-windows10.0.26100.0",
        "--runtime", "win-x64",
        "--self-contained", "true",
        "--output", $Destination,
        "-p:PublishSingleFile=$singleFileValue",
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
        throw "Публикация LabelPrinter завершилась с кодом $LASTEXITCODE."
    }
}

Write-Host "Публикация совместимого single-file пакета LabelPrinter v$versionString..."
Invoke-LabelPrinterPublish -Destination $legacyPublishDirectory -SingleFile $true

$legacyExecutablePath = Join-Path $legacyPublishDirectory $legacyExecutableName
$appSettingsPath = Join-Path $legacyPublishDirectory "appsettings.json"
if (-not (Test-Path -LiteralPath $legacyExecutablePath -PathType Leaf)) {
    throw "Не найден совместимый исполняемый файл: $legacyExecutablePath"
}
if (-not (Test-Path -LiteralPath $appSettingsPath -PathType Leaf)) {
    throw "Не найден файл настроек: $appSettingsPath"
}

$legacyArchivePath = Join-Path $releaseDirectory $legacyArchiveName
Compress-Archive -Path (Join-Path $legacyPublishDirectory "*") -DestinationPath $legacyArchivePath -CompressionLevel Optimal -Force

$legacyExecutableHash = (Get-FileHash -LiteralPath $legacyExecutablePath -Algorithm SHA256).Hash.ToLowerInvariant()
"$legacyExecutableHash  $legacyExecutableName" |
    Set-Content -LiteralPath "$legacyExecutablePath.sha256" -Encoding ascii -NoNewline

$legacyArchiveHash = (Get-FileHash -LiteralPath $legacyArchivePath -Algorithm SHA256).Hash.ToLowerInvariant()
"$legacyArchiveHash  $legacyArchiveName" |
    Set-Content -LiteralPath "$legacyArchivePath.sha256" -Encoding ascii -NoNewline

Write-Host "Публикация многокомпонентной версии для delta-обновлений..."
Invoke-LabelPrinterPublish -Destination $publishDirectory -SingleFile $false

$modernExecutablePath = Join-Path $publishDirectory $legacyExecutableName
$mainAssemblyPath = Join-Path $publishDirectory "RequestManagement.LabelPrinter.dll"
$depsPath = Join-Path $publishDirectory "RequestManagement.LabelPrinter.deps.json"
$runtimeConfigPath = Join-Path $publishDirectory "RequestManagement.LabelPrinter.runtimeconfig.json"
$modernAppSettingsPath = Join-Path $publishDirectory "appsettings.json"

foreach ($requiredFile in @($modernExecutablePath, $mainAssemblyPath, $depsPath, $runtimeConfigPath, $modernAppSettingsPath)) {
    if (-not (Test-Path -LiteralPath $requiredFile -PathType Leaf)) {
        throw "Многокомпонентная публикация не содержит обязательный файл: $requiredFile"
    }
}

$headers = @{
    Accept = "application/vnd.github+json"
    Authorization = "Bearer $env:GITHUB_TOKEN"
    "X-GitHub-Api-Version" = "2022-11-28"
    "User-Agent" = "RequestManagement.LabelPrinter-Release"
}

$releaseApi = "https://api.github.com/repos/$repository/releases?per_page=100"
$existingReleases = Invoke-RestMethod -Uri $releaseApi -Headers $headers -Method Get

$previousCandidates = @(
    foreach ($release in $existingReleases) {
        if ($release.draft -or $release.prerelease) {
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
        if ($candidateVersion -ge $version) {
            continue
        }

        $releaseAssetNames = @($release.assets | ForEach-Object { $_.name })
        $modernAsset = $release.assets |
            Where-Object { $_.name -eq $fullArchiveName } |
            Select-Object -First 1
        $manifestAsset = $release.assets |
            Where-Object { $_.name -eq $manifestName } |
            Select-Object -First 1
        $deltaAsset = $release.assets |
            Where-Object { $_.name -eq $deltaArchiveName } |
            Select-Object -First 1
        $legacyAsset = $release.assets |
            Where-Object { $_.name -eq $legacyArchiveName } |
            Select-Object -First 1

        $isCompleteModernRelease = $null -ne $modernAsset -and
            $null -ne $manifestAsset -and
            $null -ne $deltaAsset
        $isLegacyOnlyRelease = $null -eq $modernAsset -and
            $null -eq $manifestAsset -and
            $null -eq $deltaAsset -and
            $null -ne $legacyAsset

        if ($isCompleteModernRelease -or $isLegacyOnlyRelease) {
            $baselineAsset = if ($isCompleteModernRelease) { $modernAsset } else { $legacyAsset }
            [PSCustomObject]@{
                Version = $candidateVersion
                Release = $release
                Asset = $baselineAsset
                IsModern = $isCompleteModernRelease
            }
        }
    }
)

$previousVersion = $null
$previousInventory = @()

if ($previousCandidates.Count -gt 0) {
    $previous = $previousCandidates | Sort-Object Version | Select-Object -Last 1
    $previousVersion = $previous.Version.ToString(3)

    Write-Host "Загрузка базового архива из релиза $($previous.Release.tag_name)..."
    $previousArchivePath = Join-Path $artifactRoot "previous-full.zip"
    $assetHeaders = @{
        Authorization = "Bearer $env:GITHUB_TOKEN"
        Accept = "application/octet-stream"
        "X-GitHub-Api-Version" = "2022-11-28"
        "User-Agent" = "RequestManagement.LabelPrinter-Release"
    }

    Invoke-WebRequest -Uri $previous.Asset.url -Headers $assetHeaders -OutFile $previousArchivePath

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
    throw "Папка публикации LabelPrinter пуста."
}

if (Test-Path -LiteralPath $previousDirectory) {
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

$changelog = Get-Content (Join-Path $root "CHANGELOG.md") -Raw
$escapedVersion = [Regex]::Escape($versionString)
$changelogPattern = "(?ms)^## \[$escapedVersion\][^\r\n]*\r?\n(?<body>.*?)(?=^## \[|\z)"
$changelogMatch = [Regex]::Match($changelog, $changelogPattern)

if (-not $changelogMatch.Success -or [string]::IsNullOrWhiteSpace($changelogMatch.Groups["body"].Value)) {
    throw "В CHANGELOG.md отсутствует описание изменений для версии $versionString"
}

$releaseNotes = $changelogMatch.Groups["body"].Value.Trim()
Set-Content -LiteralPath (Join-Path $releaseDirectory "release-notes.md") -Value $releaseNotes -Encoding utf8

"RELEASE_VERSION=$versionString" |
    Out-File -FilePath $env:GITHUB_ENV -Append -Encoding utf8

Write-Host "Версия: $versionString"
Write-Host "Базовая версия: $(if ($previousVersion) { $previousVersion } else { 'нет (полный пакет)' })"
Write-Host "Файлов в новой публикации: $($currentInventory.Count)"
Write-Host "Изменённых/добавленных файлов: $($changedPaths.Count)"
Write-Host "Удалённых файлов: $($removedPaths.Count)"
Write-Host "Размер legacy ZIP: $((Get-Item $legacyArchivePath).Length) байт"
Write-Host "Размер полного ZIP: $((Get-Item $fullArchivePath).Length) байт"
Write-Host "Размер delta ZIP: $((Get-Item $deltaArchivePath).Length) байт"
Write-Host "Манифест: $manifestPath"
