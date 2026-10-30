<img src="assets/DriverAtlasLogo-preview.png" alt="Driver Atlas logo" width="96" />

# Driver Atlas

A native Windows 11 desktop app for driver updates, hardware inventory, and update history. Built with C#, WPF, and Windows' built-in .NET Framework.

## Install

Download **DriverAtlas-Setup.exe** from [the latest release](../../releases/latest) and run it. Setup installs for your Windows account, adds desktop and Start menu shortcuts, and registers the app in Windows Settings → Apps → Installed apps.

The release also includes a standalone MSI and a portable **DriverAtlas.exe**. The current build is unsigned.

## Features

- **Status:** available update count, last completed scan, and device coverage percentage.
- **Driver updates:** individual, selected, and Update All installation, with driver details and publisher license terms.
- **My hardware:** system, Windows build, CPU, motherboard, BIOS, memory, graphics, storage, network, audio, and searchable installed driver versions.
- **History:** persistent local records of each installation attempt, error details, and JSON export.
- **Downgrade prevention:** lower-version offers are excluded when their package version can be compared with a matched installed driver.
- **Administrator access:** installation requests standard Windows UAC approval. Scanning and hardware inventory run without elevation.

## Update behavior

Driver Atlas uses the Windows Update Agent API and respects the update service and policies configured on the PC. It does not maintain a separate manufacturer driver catalog. An empty scan means that the configured Windows service currently offers no applicable updates; it does not establish that every driver is the manufacturer's newest release.

Coverage measures inventoried devices without a matching **eligible** offered update. If offered updates cannot be matched, the percentage is unavailable. Known lower-version offers are skipped. Version formats that cannot be parsed cannot be compared.

Before installation, the app refreshes installed driver versions and revalidates selected update IDs, revisions, and license terms. Updates run one at a time. A pending restart stops the queue; the app never restarts the PC automatically. Save your work before installing drivers.

Hardware inventory stays in app memory. Windows Update communicates with its configured update service. Installation history is stored under `%LOCALAPPDATA%\DriverAtlas\history` and is retained when the app is uninstalled. There is no automatic backup or rollback guarantee.

## Build

On 64-bit Windows 11 with .NET Framework 4.8 or newer:

```powershell
.\build.ps1         # release\DriverAtlas.exe
.\build-setup.ps1   # app, native MSI, and setup wizard
```

The scripts use Windows' .NET Framework C# compiler and Cabinet Maker. No .NET SDK or NuGet packages are required. Logo PNGs and the Windows icon are generated from the vector source in `assets/`.

## Test

Run the app's automated checks without changing drivers:

```powershell
$output = Join-Path $PWD 'tests\self-test.txt'
$run = Start-Process .\release\DriverAtlas.exe `
    -ArgumentList ('--self-test --output "' + $output + '"') `
    -WindowStyle Hidden -Wait -PassThru
Get-Content $output
if ($run.ExitCode -ne 0) { throw 'Self-tests failed.' }
```

The self-tests cover the real installation coordinator with simulated Windows COM operations. They do not install drivers. See [VALIDATION.md](VALIDATION.md) for tested behavior and limitations.

`tests/Test-Installer.ps1` is an opt-in installer lifecycle test. It installs, repairs, uninstalls, and reinstalls the app on the current Windows account. Use a development account or test machine; it is not a read-only check.

## Project layout

| Directory | Contents |
| --- | --- |
| `src/` | WPF interface, hardware reader, update coordinator, and self-tests |
| `setup/` | Native MSI authoring, setup wizard, and icon generation |
| `assets/` | Editable logo sources, previews, and multi-resolution icon |
| `tests/` | Installer lifecycle and branding verification tools |
| `release/` | User instructions and installer launchers; build output is ignored |

Local hardware reports, driver history, and diagnostic logs are excluded from version control. Downloadable binaries are attached to GitHub Releases.
