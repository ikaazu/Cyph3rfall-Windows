# Cyph3rfall for Windows 1.1 · MSI release guide

Build on Windows 11 x64 from a clean, reviewed checkout in a user-owned directory. Use 64-bit PowerShell and the .NET 10 SDK feature band in global.json (10.0.4xx with current servicing). Restore uses WiX SDK 7.0.1 from NuGet. The project accepts [WiX 7 build-tool terms](https://docs.firegiant.com/wix/osmf/) for this personal project. Review those terms before building or changing commercial use.

## Build

Run from the repository root. The existing ZIP script still builds 1.0. The MSI pipeline supplies the 1.1 assembly and file versions at build time. Increase the first three version fields as appropriate for every new MSI release. Never distribute two different packages as the same version.

For testing only, use `./scripts/Build-Msi.ps1 -UnsignedTest` on a disposable machine. Never distribute this output. CI uses a Windows Server runner, so the test package allows Server. Production targets Windows 11 x64 workstations.

For a signed candidate, use the same authenticated Microsoft Artifact Signing profile as the SCR. Set these three environment variables to absolute paths on your build machine or pass the equivalent parameters.

| Environment variable | Parameter | File |
|---|---|---|
| CYPH3RFALL_SIGNTOOL | -SignTool | Trusted x64 Windows SDK signtool.exe |
| CYPH3RFALL_DLIB | -Dlib | Matching Microsoft Azure.CodeSigning.Dlib.dll |
| CYPH3RFALL_METADATA | -Metadata | Local metadata.json with account, profile and regional endpoint |

Keep signing configuration and credentials outside the checkout. Use the [Microsoft client setup](https://learn.microsoft.com/azure/artifact-signing/how-to-signing-integrations). Review the script before granting signing access. Run as a standard user.

```powershell
./scripts/Build-Msi.ps1
```

The script runs tests, publishes a self-contained saver, signs and timestamps the SCR, embeds it in the MSI, then signs and timestamps the MSI. Each file must pass SignTool verification and have a valid timestamped signature for Gregory Stock. An administrative extraction to a staging folder checks the packaged SCR against the original SHA-256 without installing the product. A failure stops the build. Use only the two files in the final signed output folder printed after success.

## Before publishing

1. On a clean Windows 11 x64 VM, inspect both signatures. Test a downloaded copy with SmartScreen and Defender enabled. Stop on unexpected prompts or an unknown publisher. Do not ask users to bypass warnings.
2. Test Cancel, then install. Check the path and the publisher in the elevation prompt. Search Start for Change screen saver. Check About for 1.1, preview the saver and verify idle activation and sign-in behavior.
3. Repeat from a snapshot with the actual signed 1.0 saver installed. Close Screen Saver Settings first. Check that the file upgrades, the selection stays intact and personal settings survive. Confirm that repair restores a missing file.
4. Choose another screen saver before uninstalling via Installed apps. Verify removal and retained settings. Removing 1.1 does not restore 1.0.
5. Test the signed MSI and the extracted SCR with VirusTotal if desired. Review unexpected behavior. Record the exact MSI report and SHA-256 for the site. Publish separately only after approval.

Setup installs one screen saver for all users and records its installer version under `HKLM\Software\Cyph3rfall`. Setup recognizes an unmanaged 1.0 saver by path and file version, not by its publisher. Review its signature before replacing it. Windows Installer warns at build time (ICE09) about removable components in System32. Cyph3rfall must remain removable. Uninstall explicitly removes only the Cyph3rfall.scr filename there, even after a manual 1.0 installation. Do not replace that managed file manually. Windows manages installation records and may cache the installer. There is no custom action, service, startup entry, certificate installation, or automatic activation. The program retains its existing manual update check. Signing identifies the publisher and protects integrity. Windows may still show reputation warnings.
