# WarehouseScan Release Signing

WarehouseScan is distributed as a manually installed APK. Release APKs must always be signed with the same production certificate. Do not lose or replace the production keystore after the first production APK has been installed.

## 1. Generate the production keystore

Run the PowerShell script from the repository root:

```powershell
.\RequestManagement.WarehouseScan\scripts\New-WarehouseScanSigningKey.ps1
```

The script creates these files outside the repository:

- `%USERPROFILE%\Documents\WarehouseScanSigning\warehousescan-release.keystore` — private signing key.
- `%USERPROFILE%\Documents\WarehouseScanSigning\warehousescan-release.keystore.base64.txt` — Base64 representation for GitHub Actions.

The script asks for one strong password that protects both the Keystore and its private key, as recommended by the MAUI signing guidance. Use a strong, unique password of at least 20 characters and store it in a password manager. The key alias is `warehousescan-release`.

The script prints the certificate SHA-256 fingerprint. Record it in a secure operational note. Never send the keystore, Base64 file, or passwords in chat or commit them to Git.

Make at least two encrypted backups of the original `.keystore` file in separate secure locations. GitHub Secrets are not a backup.

## 2. Add GitHub Actions secrets

In the repository, open **Settings → Secrets and variables → Actions → New repository secret** and create:

| Secret | Value |
|---|---|
| `WAREHOUSESCAN_KEYSTORE_BASE64` | Complete one-line content of `warehousescan-release.keystore.base64.txt` |
| `WAREHOUSESCAN_KEY_ALIAS` | `warehousescan-release` |
| `WAREHOUSESCAN_SIGNING_PASSWORD` | Keystore and private key password |

Do not add any of these values to project files, workflow YAML, repository variables, or source control. The workflow materializes the key only in the temporary runner directory and removes it at the end of the job.

## 3. Build the first signed APK

After the workflow and secrets are available:

1. Open **Actions → Release WarehouseScan Android APK**.
2. Select **Run workflow**.
3. For the first production installation, use display version `1.23` and Android versionCode `24`.
4. Download the `warehousescan-1.23-signed-apk` artifact.
5. Verify the SHA-256 sidecar and the APK signing certificate before distribution.

The workflow uses .NET 11 / MAUI Android and publishes only a signed APK. It verifies the APK with Android `apksigner`. The current debug installation uses the Visual Studio debug certificate, so this first production APK has a different signer and cannot update the debug installation in place.

## 4. Install on devices

Because the signing certificate changes from the current Visual Studio debug certificate to the production certificate, uninstall the existing WarehouseScan app before installing the first production APK. Uninstallation clears the app's local data and settings. The Release Package ID remains:

`com.companyname.requestmanagement.warehousescan`

Debug-сборка после этого изменения использует отдельный Package ID `com.companyname.requestmanagement.warehousescan.debug` и может быть установлена рядом с Production-версией.

After the first production APK is installed, all subsequent APK updates must use the same production keystore and a strictly increasing Android versionCode. Do not uninstall the production app to apply ordinary updates.

## Versioning

The project currently has display version `1.22` and Android versionCode `23`. The first production APK uses `1.23` / `24`. Every later release must increase versionCode.
