@echo off
setlocal

dotnet publish "%~dp0RequestManagement.OneCOverlayClient.csproj" ^
  --configuration Release ^
  --framework net9.0-windows10.0.26100.0 ^
  --runtime win-x64 ^
  --self-contained true ^
  --output "%~dp0bin\publish" ^
  -p:PublishSingleFile=false ^
  -p:PublishReadyToRun=true

if errorlevel 1 (
  echo Publish failed.
  exit /b 1
)

echo Published to: %~dp0bin\publish
