# Validation

## Automated update checks

The executable's `--self-test` mode checks individual, selected, and bulk update selection and installation sequencing. Windows COM operations are replaced with in-process test doubles, while the production coordinator and history logic execute unchanged.

The 49 assertions cover:

- Individual updates target only the requested driver; bulk updates process eligible offers once and in order.
- Selected updates omit unchecked offers; blocked lower-version offers cannot be installed.
- Administrator requirements, empty or duplicate selections, and pending restarts.
- Missing updates, changed revisions, changed license terms, and incomplete scans.
- Download failures, partial install results, and install exceptions.
- Restart-required results and Windows restart status stopping the remaining queue.
- History write failures, interrupted attempts, damaged history records, and durable completion records.
- Hardware-ID matching, multiple updates for one device, unmatched offers, and percentage rounding.

## Windows integration checks

Performed on Windows 11 on October 28, 2026:

- Real hardware inventory and Windows Update scans succeeded.
- The installed app's Status and Hardware screens, installed-driver versions, and search filtering were inspected.
- Native setup installation, product registration, shortcut targets, repair, uninstall, history preservation, and reinstall passed for v1.1.0.
- The v1.1.1 installer upgraded the existing app successfully. Installed binary hashes matched the release, both shortcuts referenced the branded icon, and history hashes were unchanged.
- The WPF window/sidebar logo loaded, the ICO contained ten sizes, and Windows could extract the executable icon.

## Limits

Automated installation workflow checks simulate Windows COM. They do not prove that every driver package or manufacturer device will install successfully. No additional live driver installation was performed for v1.1 or v1.1.1 testing. The final interactive UI sweep was interrupted and was not completed across every screen.

Lower-version prevention depends on a parseable package version and a matched installed device. Unknown version formats are not guessed. The app is unsigned, has no separate manufacturer catalog, and does not provide a custom rollback engine or a guaranteed restore point.

Machine-specific reports, update history, and raw installer logs are intentionally not included in the repository.
