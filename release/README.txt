DRIVER ATLAS 1.1 — WINDOWS 11

QUICK START
Run DriverAtlas.exe directly. No installer or extra runtime download is required
on a standard Windows 11 installation (.NET Framework 4.8+).

To install for your Windows account, run DriverAtlas-Setup.exe and click Install.
The single-file wizard embeds a native Windows Installer (MSI) package. It creates
desktop and Start menu shortcuts and an Installed Apps entry. Run setup again to
repair the installation. The standalone DriverAtlas-1.1.1.msi is also supplied.
The app itself installs without administrator access. Driver changes require UAC.

1. STATUS: Scan for updates. See installed device count, offered update count,
   time of the latest completed scan, and device coverage percentage.
2. DRIVER UPDATES: Review details and publisher license terms; update one driver,
   selected drivers, or all offered drivers. Search filters the list; Update all
   always refers to eligible updates in the entire scan, including rows outside
   the current filter. Older-version offers remain visible but cannot be selected.
3. MY HARDWARE: System, Windows build, CPU, motherboard, BIOS, RAM modules,
   graphics, storage, volumes, network and audio. The installed drivers tab has
   versions, providers, and signature status. Search to find a specific device.
4. UPDATE HISTORY: All app installation attempts, across sessions. Double-click
   an entry for details and error codes. Export to JSON or open Windows history.

ADMINISTRATOR ACCESS
Click Enable administrator and approve the normal Windows UAC prompt yourself.
The app relaunches elevated. Scan again, choose updates, and confirm installation.
The app does not save an admin password or bypass UAC. Refusing UAC leaves it
usable for read-only scans and hardware inventory. Elevation is per app session.

UPDATE SOURCE AND COVERAGE
The app uses the Windows Update Agent COM API and respects the computer's
configured update service and organization policy. It has no third-party driver
catalog, manufacturer scraper, subscription, advertising, or telemetry.

Available means Windows Update offers a compatible, nonhidden driver update.
An offered driver is not necessarily newer by date than every installed driver;
Windows uses compatibility and ranking as well. When Windows supplies a parseable
package version and a matched installed driver has a higher version, the offer
is marked Older version skipped and excluded from individual, selected, and bulk
installation. Versions are checked again just before installation. Unparseable
versions cannot be compared; this is not a guarantee that every vendor's version
scheme is monotonically increasing. The title contains the package
version when Windows supplies one. Details show current driver versions for
devices matched by hardware or compatible IDs. Manufacturer-only releases may
not appear. BIOS/firmware is updated only when offered as a driver by Windows.

Coverage is the percentage of inventoried devices with no matching eligible
update, rounded to one decimal place and capped below 100% when updates match.
Multiple packages for one device
count once. A package that targets multiple devices affects each of those devices.
If an offered package cannot be matched, or inventory is unavailable, the score
is unavailable instead of being guessed. Zero updates means none are currently
offered by the configured Windows service, not a guarantee of the newest driver.
The score and last scan refer to this app session; start a fresh scan after relaunch.

INSTALLATION BEHAVIOR
Installs require an explicit review and confirmation of the selected updates and
supplied license terms. Selections and revisions are revalidated with Windows
Update immediately before download. Updates are processed one at a time.
Partial successes are recorded as partial failures rather than successes.
If Windows requires a restart, the queue stops. Save your work and restart Windows
yourself, then scan again for the remaining updates. The app never reboots the PC.
Windows may interrupt display, audio or network during driver installation.
You cannot close the app normally while an installation is in progress.

There is no automatic backup/restore-point guarantee or custom driver rollback
engine. Use Device Manager > device > Properties > Driver > Roll Back Driver
when Windows makes that option available. Windows recovery is managed by Windows.

HISTORY AND PRIVACY
Hardware inventory stays in app memory; Driver Atlas sends no inventory report
to its own server. Windows Update communicates with the service configured by
Windows to find/download drivers. Your operating system's own policies apply.
History is stored under %LOCALAPPDATA%\DriverAtlas\history as per-attempt JSON
records, atomically written before and after installation. A Started record with
no later completion means the outcome is unknown; check Windows history and
installed versions. History is local and not a tamper-proof audit log.
App removal retains history. Exported JSON includes driver names and timestamps.

TROUBLESHOOTING
Scans can take several minutes and need an internet connection and the Windows
Update service. If the organization manages updates, its policy may restrict
what is offered or allow no driver updates. No policy is overridden.
Missing hardware fields are displayed as Not reported; queries that fail are
listed at the bottom of My hardware. Some serials reflect manufacturer defaults.

BUILD AND VALIDATION
This is an unsigned local first version. No code signing certificate is bundled.
Source and a build script are included in the adjacent DriverAtlas project.
The app uses Windows' built-in .NET Framework compiler; no package install needed.
See the project's VALIDATION.md for what was tested and remaining limitations.

Uninstall via Windows Settings > Apps > Installed apps > Driver Atlas.
