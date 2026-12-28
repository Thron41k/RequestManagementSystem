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
    throw "keytool was not found. Install a JDK and add its bin directory to PATH."
}

if ([string]::IsNullOrWhiteSpace($KeyAlias)) {
    throw "Key alias cannot be empty."
}

$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
$null = New-Item -ItemType Directory -Path $OutputDirectory -Force

$keyStorePath = Join-Path $OutputDirectory "warehousescan-release.keystore"
$base64Path = Join-Path $OutputDirectory "warehousescan-release.keystore.base64.txt"

if (Test-Path -LiteralPath $keyStorePath) {
    throw "Keystore already exists: $keyStorePath. The script will not overwrite an existing key."
}

if (Test-Path -LiteralPath $base64Path) {
    throw "Base64 file already exists: $base64Path. Move or rename it before running this script again."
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


function Invoke-Keytool {
    param(
        [Parameter(Mandatory)]
        [string[]]$Arguments
    )

    $startInfo = New-Object System.Diagnostics.ProcessStartInfo
    $startInfo.FileName = $keytoolCommand.Source
    $startInfo.Arguments = ($Arguments | ForEach-Object {
        '"' + ([string]$_).Replace('"', '\"') + '"'
    }) -join ' '
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true

    $process = [System.Diagnostics.Process]::Start($startInfo)

    try {
        $stdoutTask = $process.StandardOutput.ReadToEndAsync()
        $stderrTask = $process.StandardError.ReadToEndAsync()

        $process.WaitForExit()

        $stdout = $stdoutTask.GetAwaiter().GetResult()
        $stderr = $stderrTask.GetAwaiter().GetResult()

        if (-not [string]::IsNullOrWhiteSpace($stdout)) {
            Write-Host $stdout.TrimEnd()
        }

        if (-not [string]::IsNullOrWhiteSpace($stderr)) {
            Write-Host $stderr.TrimEnd()
        }

        return [int]$process.ExitCode
    }
    finally {
        $process.Dispose()
    }
}

function Read-StrongPassword {
    param([Parameter(Mandatory)][string]$Prompt)

    while ($true) {
        $secureValue = Read-Host $Prompt -AsSecureString
        if ($secureValue.Length -lt 20) {
            Write-Warning "Use a password with at least 20 characters."
            continue
        }

        return $secureValue
    }
}

Write-Host "Creating the permanent WarehouseScan production signing key."
Write-Host "Keystore: $keyStorePath"
Write-Host "Alias:    $KeyAlias"
Write-Host ""
Write-Host "Store the password in a password manager. Do not reuse your Windows or GitHub password."

$passwordSecure = Read-StrongPassword -Prompt "Keystore and private key password (at least 20 characters)"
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

    $keytoolExitCode = Invoke-Keytool -Arguments $generateArguments

    if ($keytoolExitCode -ne 0) {
        throw "keytool failed with exit code $keytoolExitCode."
    }

    $keyStoreBytes = [System.IO.File]::ReadAllBytes($keyStorePath)
    $base64 = [Convert]::ToBase64String($keyStoreBytes)
    [System.IO.File]::WriteAllText(
        $base64Path,
        $base64,
        [System.Text.Encoding]::ASCII
    )

    Write-Host ""
    Write-Host "Verifying the generated certificate:"
    $verifyArguments = @(
        "-list",
        "-v",
        "-keystore", $keyStorePath,
        "-storetype", "JKS",
        "-alias", $KeyAlias,
        "-storepass:env", "WAREHOUSESCAN_SIGNING_PASSWORD"
    )

    $keytoolExitCode = Invoke-Keytool -Arguments $verifyArguments

    if ($keytoolExitCode -ne 0) {
        throw "Could not verify the generated keystore. keytool exit code: $keytoolExitCode."
    }

    Write-Host ""
    Write-Host "Keystore created: $keyStorePath"
    Write-Host "Base64 file for GitHub Actions: $base64Path"
    Write-Host "Alias: $KeyAlias"
    Write-Host ""
    Write-Host "Keep secure backups of the keystore and its password."
    Write-Host "Never send the keystore, Base64 file, or password in chat or commit them to Git."
}
finally {
    Remove-Item Env:\WAREHOUSESCAN_SIGNING_PASSWORD -ErrorAction SilentlyContinue
    $password = $null
    $keyStoreBytes = $null
    $base64 = $null
}
