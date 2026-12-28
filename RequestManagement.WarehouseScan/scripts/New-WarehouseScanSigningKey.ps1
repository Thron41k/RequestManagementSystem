[CmdletBinding()]
param(
    [string]$OutputDirectory = (Join-Path $env:USERPROFILE "Documents\WarehouseScanSigning"),
    [string]$KeyAlias = "warehousescan-release"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$keytoolCommand = Get-Command keytool.exe -ErrorAction SilentlyContinue
if (-not $keytoolCommand) {
    $keytoolCommand = Get-Command keytool -ErrorAction SilentlyContinue
}

if (-not $keytoolCommand) {
    throw "Не найден keytool. Установи JDK и добавь каталог bin в PATH, затем повтори запуск."
}

if ([string]::IsNullOrWhiteSpace($KeyAlias)) {
    throw "Alias не может быть пустым."
}

$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
$null = New-Item -ItemType Directory -Path $OutputDirectory -Force

$keyStorePath = Join-Path $OutputDirectory "warehousescan-release.keystore"
$base64Path = Join-Path $OutputDirectory "warehousescan-release.keystore.base64.txt"

if (Test-Path -LiteralPath $keyStorePath) {
    throw "Keystore уже существует: $keyStorePath. Скрипт не перезаписывает существующий ключ."
}

if (Test-Path -LiteralPath $base64Path) {
    throw "Файл Base64 уже существует: $base64Path. Удали или переименуй его перед повторным запуском."
}

function ConvertTo-PlainText {
    param([Parameter(Mandatory)][System.Security.SecureString]$Value)

    $pointer = [IntPtr]::Zero
    try {
        $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($Value)
        return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
    }
    finally {
        if ($pointer -ne [IntPtr]::Zero) {
            [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
        }
    }
}

function Read-StrongPassword {
    param([Parameter(Mandatory)][string]$Prompt)

    while ($true) {
        $secureValue = Read-Host $Prompt -AsSecureString
        if ($secureValue.Length -lt 20) {
            Write-Warning "Используй пароль длиной не менее 20 символов."
            continue
        }

        return $secureValue
    }
}

Write-Host "Создание постоянного ключа подписи WarehouseScan."
Write-Host "Файл ключа: $keyStorePath"
Write-Host "Alias:      $KeyAlias"
Write-Host ""
Write-Host "Сохрани пароль в менеджере паролей. Не используй пароль от Windows или GitHub."

$passwordSecure = Read-StrongPassword -Prompt "Единый пароль Keystore и закрытого ключа (не менее 20 символов)"
$password = ConvertTo-PlainText -Value $passwordSecure

try {
    $env:WAREHOUSESCAN_SIGNING_PASSWORD = $password

    $generateArguments = @(
        "-genkeypair",
        "-v",
        "-keystore", $keyStorePath,
        "-storetype", "JKS",
        "-alias", $KeyAlias,
        "-keyalg", "RSA",
        "-keysize", "3072",
        "-sigalg", "SHA256withRSA",
        "-validity", "10000",
        "-dname", "CN=WarehouseScan Release",
        "-storepass:env", "WAREHOUSESCAN_SIGNING_PASSWORD",
        "-keypass:env", "WAREHOUSESCAN_SIGNING_PASSWORD"
    )

    & $keytoolCommand.Source @generateArguments

    if ($LASTEXITCODE -ne 0) {
        throw "keytool завершился с кодом $LASTEXITCODE."
    }

    $keyStoreBytes = [System.IO.File]::ReadAllBytes($keyStorePath)
    $base64 = [Convert]::ToBase64String($keyStoreBytes)
    [System.IO.File]::WriteAllText(
        $base64Path,
        $base64,
        [System.Text.Encoding]::ASCII
    )

    Write-Host ""
    Write-Host "Проверка созданного сертификата:"
    $verifyArguments = @(
        "-list",
        "-v",
        "-keystore", $keyStorePath,
        "-storetype", "JKS",
        "-alias", $KeyAlias,
        "-storepass:env", "WAREHOUSESCAN_SIGNING_PASSWORD"
    )

    & $keytoolCommand.Source @verifyArguments

    if ($LASTEXITCODE -ne 0) {
        throw "Не удалось проверить созданный Keystore."
    }

    Write-Host ""
    Write-Host "Keystore создан: $keyStorePath"
    Write-Host "Base64 для GitHub Secret: $base64Path"
    Write-Host "Alias: $KeyAlias"
    Write-Host ""
    Write-Host "Сохрани Keystore и пароль в защищённом месте."
    Write-Host "Не отправляй Keystore, Base64-файл или пароли в чат и не добавляй их в Git."
}
finally {
    Remove-Item Env:\WAREHOUSESCAN_SIGNING_PASSWORD -ErrorAction SilentlyContinue
    $password = $null
    $keyStoreBytes = $null
    $base64 = $null
}
