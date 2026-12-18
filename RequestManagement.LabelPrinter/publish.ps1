$ErrorActionPreference = "Stop"

$project = Join-Path $PSScriptRoot "RequestManagement.LabelPrinter.csproj"
$output = Join-Path $PSScriptRoot "publish"

dotnet publish $project --configuration Release --runtime win-x64 --self-contained true --output $output /p:PublishSingleFile=true /p:IncludeNativeLibrariesForSelfExtract=true

if ($LASTEXITCODE -ne 0) {
    throw "Публикация RequestManagement.LabelPrinter завершилась с ошибкой."
}

Write-Host "Готово: $output"
