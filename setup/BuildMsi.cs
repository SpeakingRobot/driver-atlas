using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

internal static class BuildMsi
{
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiOpenDatabase(string path, IntPtr persist, out uint database);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiDatabaseOpenView(uint db, string sql, out uint view);
    [DllImport("msi.dll")] static extern uint MsiViewExecute(uint view, uint record);
    [DllImport("msi.dll")] static extern uint MsiViewClose(uint view);
    [DllImport("msi.dll")] static extern uint MsiCloseHandle(uint handle);
    [DllImport("msi.dll")] static extern uint MsiCreateRecord(uint fields);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiRecordSetString(uint record, uint field, string value);
    [DllImport("msi.dll")] static extern uint MsiRecordSetInteger(uint record, uint field, int value);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiRecordSetStream(uint record, uint field, string file);
    [DllImport("msi.dll")] static extern uint MsiDatabaseCommit(uint db);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiGetSummaryInformation(uint db, string path, uint count, out uint summary);
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiSummaryInfoSetProperty(uint summary, uint property, uint type, int number, IntPtr time, string text);
    [DllImport("msi.dll")] static extern uint MsiSummaryInfoPersist(uint summary);
    [DllImport("msi.dll")] static extern uint MsiGetLastErrorRecord();
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern uint MsiFormatRecord(uint install, uint record, StringBuilder buffer, ref uint size);
    static uint database;
    static void Check(uint code)
    {
        if (code == 0) return;
        uint error = MsiGetLastErrorRecord(); string detail = "";
        if (error != 0) { uint size = 8192; var text = new StringBuilder((int)size); MsiFormatRecord(0, error, text, ref size); detail = text.ToString(); MsiCloseHandle(error); }
        throw new InvalidOperationException("Windows Installer error " + code + ": " + detail);
    }
    static void Sql(string sql, uint record)
    {
        uint view; Check(MsiDatabaseOpenView(database, sql, out view));
        try { Check(MsiViewExecute(view, record)); MsiViewClose(view); } finally { MsiCloseHandle(view); }
    }
    static void Table(string name, string definition) { Sql("CREATE TABLE `" + name + "` (" + definition + ")", 0); }
    static void Row(string table, string columns, params object[] values)
    {
        uint record = MsiCreateRecord((uint)values.Length);
        try {
            for (int i = 0; i < values.Length; i++) {
                if (values[i] == null) continue;
                if (values[i] is int) Check(MsiRecordSetInteger(record, (uint)i + 1, (int)values[i]));
                else Check(MsiRecordSetString(record, (uint)i + 1, values[i].ToString()));
            }
            var parameters = new string[values.Length]; for (int i = 0; i < parameters.Length; i++) parameters[i] = "?";
            Sql("INSERT INTO `" + table + "` (" + columns + ") VALUES (" + String.Join(",", parameters) + ")", record);
        } finally { MsiCloseHandle(record); }
    }
    static void Summary(uint summary, uint id, string value) { Check(MsiSummaryInfoSetProperty(summary, id, 30, 0, IntPtr.Zero, value)); }
    static void Summary(uint summary, uint id, int value) { Check(MsiSummaryInfoSetProperty(summary, id, 3, value, IntPtr.Zero, null)); }
    public static int Main(string[] args)
    {
        try {
            if (args.Length != 5) throw new ArgumentException("BuildMsi <output.msi> <payload.cab> <exe> <readme> <icon>");
            string path = Path.GetFullPath(args[0]);
            // Output is a single exact file supplied by the build script; no recursive operations.
            if (File.Exists(path)) File.Delete(path);
            Check(MsiOpenDatabase(path, new IntPtr(3), out database));
            try {
                Table("Property", "`Property` CHAR(72) NOT NULL, `Value` CHAR(0) LOCALIZABLE PRIMARY KEY `Property`");
                foreach (var pair in new[] {
                    new[] {"ProductCode", "{C4D0D3A7-76BD-44C2-9DF5-D85353F5A175}"}, new[] {"UpgradeCode", "{DAE029DB-86D3-4AC6-B8A1-82416BF1F798}"},
                    new[] {"ProductName", "Driver Atlas"}, new[] {"ProductVersion", "1.1.1"}, new[] {"ProductLanguage", "1033"}, new[] {"Manufacturer", "Driver Atlas"},
                    new[] {"INSTALLLEVEL", "1"}, new[] {"ARPNOMODIFY", "1"}, new[] {"ARPNOREPAIR", "1"},
                    new[] {"SecureCustomProperties", "PREVIOUSVERSIONS;NEWERVERSION"}, new[] {"MSIRESTARTMANAGERCONTROL", "Disable"}, new[] {"REBOOT", "ReallySuppress"}
                }) Row("Property", "`Property`,`Value`", pair[0], pair[1]);
                Row("Property", "`Property`,`Value`", "ARPPRODUCTICON", "DriverAtlas.ico");
                Table("Directory", "`Directory` CHAR(72) NOT NULL, `Directory_Parent` CHAR(72), `DefaultDir` CHAR(255) NOT NULL LOCALIZABLE PRIMARY KEY `Directory`");
                foreach (var dir in new[] { new[] {"TARGETDIR", null, "SourceDir"}, new[] {"LocalAppDataFolder", "TARGETDIR", "."}, new[] {"UserProgramsDir", "LocalAppDataFolder", "Programs"}, new[] {"INSTALLDIR", "UserProgramsDir", "DRIVERAT|DriverAtlas"}, new[] {"ProgramMenuFolder", "TARGETDIR", "."}, new[] {"DesktopFolder", "TARGETDIR", "."} }) Row("Directory", "`Directory`,`Directory_Parent`,`DefaultDir`", dir[0], dir[1], dir[2]);
                Table("Component", "`Component` CHAR(72) NOT NULL, `ComponentId` CHAR(38), `Directory_` CHAR(72) NOT NULL, `Attributes` SHORT NOT NULL, `Condition` CHAR(255), `KeyPath` CHAR(72) PRIMARY KEY `Component`");
                Row("Component", "`Component`,`ComponentId`,`Directory_`,`Attributes`,`KeyPath`", "MainExecutable", "{DE6A60A1-C117-4B44-B26F-DF377620F822}", "INSTALLDIR", 260, "MainInstalled");
                Row("Component", "`Component`,`ComponentId`,`Directory_`,`Attributes`,`KeyPath`", "Documentation", "{0D38108E-585D-4B12-9BCE-19DB372DB87A}", "INSTALLDIR", 260, "ReadmeInstalled");
                Row("Component", "`Component`,`ComponentId`,`Directory_`,`Attributes`,`KeyPath`", "Shortcuts", "{901B2E7B-91E9-436F-9918-16A6F0545AE1}", "INSTALLDIR", 260, "ShortcutsInstalled");
                Table("Feature", "`Feature` CHAR(38) NOT NULL, `Feature_Parent` CHAR(38), `Title` CHAR(64) LOCALIZABLE, `Description` CHAR(255) LOCALIZABLE, `Display` SHORT, `Level` SHORT NOT NULL, `Directory_` CHAR(72), `Attributes` SHORT NOT NULL PRIMARY KEY `Feature`");
                Row("Feature", "`Feature`,`Title`,`Description`,`Display`,`Level`,`Directory_`,`Attributes`", "MainFeature", "Driver Atlas", "Driver updater and hardware inventory", 1, 1, "INSTALLDIR", 0);
                Table("FeatureComponents", "`Feature_` CHAR(38) NOT NULL, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Feature_`,`Component_`");
                foreach (string component in new[] { "MainExecutable", "Documentation", "Shortcuts" }) Row("FeatureComponents", "`Feature_`,`Component_`", "MainFeature", component);
                Table("File", "`File` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL LOCALIZABLE, `FileSize` LONG NOT NULL, `Version` CHAR(72), `Language` CHAR(20), `Attributes` SHORT, `Sequence` LONG NOT NULL PRIMARY KEY `File`");
                Row("File", "`File`,`Component_`,`FileName`,`FileSize`,`Version`,`Language`,`Attributes`,`Sequence`", "DriverAtlas.exe", "MainExecutable", "DRIVERAT.EXE|DriverAtlas.exe", (int)new FileInfo(args[2]).Length, "1.1.1.0", "1033", 512, 1);
                Row("File", "`File`,`Component_`,`FileName`,`FileSize`,`Attributes`,`Sequence`", "README.txt", "Documentation", "README.txt", (int)new FileInfo(args[3]).Length, 512, 2);
                Table("Media", "`DiskId` SHORT NOT NULL, `LastSequence` LONG NOT NULL, `DiskPrompt` CHAR(64) LOCALIZABLE, `Cabinet` CHAR(255), `VolumeLabel` CHAR(32), `Source` CHAR(72) PRIMARY KEY `DiskId`");
                Row("Media", "`DiskId`,`LastSequence`,`Cabinet`", 1, 2, "#payload.cab");
                Table("Registry", "`Registry` CHAR(72) NOT NULL, `Root` SHORT NOT NULL, `Key` CHAR(255) NOT NULL LOCALIZABLE, `Name` CHAR(255) LOCALIZABLE, `Value` CHAR(0) LOCALIZABLE, `Component_` CHAR(72) NOT NULL PRIMARY KEY `Registry`");
                foreach (var row in new[] { new[] {"MainInstalled", "MainInstalled", "MainExecutable"}, new[] {"ReadmeInstalled", "ReadmeInstalled", "Documentation"}, new[] {"ShortcutsInstalled", "ShortcutsInstalled", "Shortcuts"} }) Row("Registry", "`Registry`,`Root`,`Key`,`Name`,`Value`,`Component_`", row[0], 1, "Software\\DriverAtlas\\Installer", row[1], "#1", row[2]);
                Table("Shortcut", "`Shortcut` CHAR(72) NOT NULL, `Directory_` CHAR(72) NOT NULL, `Name` CHAR(128) NOT NULL LOCALIZABLE, `Component_` CHAR(72) NOT NULL, `Target` CHAR(255) NOT NULL, `Arguments` CHAR(255), `Description` CHAR(255) LOCALIZABLE, `Hotkey` SHORT, `Icon_` CHAR(72), `IconIndex` SHORT, `ShowCmd` SHORT, `WkDir` CHAR(72) PRIMARY KEY `Shortcut`");
                Table("Icon", "`Name` CHAR(72) NOT NULL, `Data` OBJECT NOT NULL PRIMARY KEY `Name`");
                uint iconRecord = MsiCreateRecord(2);
                try { Check(MsiRecordSetString(iconRecord, 1, "DriverAtlas.ico")); Check(MsiRecordSetStream(iconRecord, 2, Path.GetFullPath(args[4]))); Sql("INSERT INTO `Icon` (`Name`,`Data`) VALUES (?,?)", iconRecord); } finally { MsiCloseHandle(iconRecord); }
                Row("Shortcut", "`Shortcut`,`Directory_`,`Name`,`Component_`,`Target`,`Description`,`Icon_`,`IconIndex`,`ShowCmd`,`WkDir`", "StartMenuShortcut", "ProgramMenuFolder", "DRIVERAT|Driver Atlas", "Shortcuts", "[#DriverAtlas.exe]", "Driver updates and hardware inventory", "DriverAtlas.ico", 0, 1, "INSTALLDIR");
                Row("Shortcut", "`Shortcut`,`Directory_`,`Name`,`Component_`,`Target`,`Description`,`Icon_`,`IconIndex`,`ShowCmd`,`WkDir`", "DesktopShortcut", "DesktopFolder", "DRIVERAT|Driver Atlas", "Shortcuts", "[#DriverAtlas.exe]", "Driver updates and hardware inventory", "DriverAtlas.ico", 0, 1, "INSTALLDIR");
                Table("Upgrade", "`UpgradeCode` CHAR(38) NOT NULL, `VersionMin` CHAR(20), `VersionMax` CHAR(20), `Language` CHAR(255), `Attributes` SHORT NOT NULL, `Remove` CHAR(255), `ActionProperty` CHAR(72) NOT NULL PRIMARY KEY `UpgradeCode`,`VersionMin`,`VersionMax`,`Language`,`Attributes`");
                Row("Upgrade", "`UpgradeCode`,`VersionMax`,`Attributes`,`ActionProperty`", "{DAE029DB-86D3-4AC6-B8A1-82416BF1F798}", "1.1.1", 1, "PREVIOUSVERSIONS");
                Row("Upgrade", "`UpgradeCode`,`VersionMin`,`Attributes`,`ActionProperty`", "{DAE029DB-86D3-4AC6-B8A1-82416BF1F798}", "1.1.1", 2, "NEWERVERSION");
                Table("LaunchCondition", "`Condition` CHAR(255) NOT NULL, `Description` CHAR(255) NOT NULL LOCALIZABLE PRIMARY KEY `Condition`");
                Row("LaunchCondition", "`Condition`,`Description`", "VersionNT64 >= 603", "Driver Atlas requires a 64-bit Windows 11 PC.");
                Row("LaunchCondition", "`Condition`,`Description`", "NOT NEWERVERSION OR Installed", "A newer Driver Atlas version is already installed.");
                Table("CustomAction", "`Action` CHAR(72) NOT NULL, `Type` SHORT NOT NULL, `Source` CHAR(72), `Target` CHAR(255) PRIMARY KEY `Action`");
                Row("CustomAction", "`Action`,`Type`,`Source`,`Target`", "SetInstallLocation", 51, "ARPINSTALLLOCATION", "[INSTALLDIR]");
                Table("InstallExecuteSequence", "`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT PRIMARY KEY `Action`");
                string[] actions = { "FindRelatedProducts", "LaunchConditions", "CostInitialize", "FileCost", "CostFinalize", "MigrateFeatureStates", "InstallValidate", "InstallInitialize", "RemoveExistingProducts", "ProcessComponents", "UnpublishFeatures", "RemoveRegistryValues", "RemoveShortcuts", "RemoveFiles", "RemoveFolders", "CreateFolders", "InstallFiles", "CreateShortcuts", "WriteRegistryValues", "RegisterUser", "RegisterProduct", "PublishFeatures", "PublishProduct", "InstallFinalize" };
                int[] sequence = { 25, 100, 800, 900, 1000, 1200, 1400, 1500, 1550, 1600, 1800, 2600, 3200, 3500, 3600, 3700, 4000, 4500, 5000, 6000, 6100, 6300, 6400, 6600 };
                for (int i = 0; i < actions.Length; i++) Row("InstallExecuteSequence", "`Action`,`Sequence`", actions[i], sequence[i]);
                Row("InstallExecuteSequence", "`Action`,`Sequence`", "SetInstallLocation", 1050);
                uint record = MsiCreateRecord(2);
                try { Check(MsiRecordSetString(record, 1, "payload.cab")); Check(MsiRecordSetStream(record, 2, Path.GetFullPath(args[1]))); Sql("INSERT INTO `_Streams` (`Name`,`Data`) VALUES (?,?)", record); } finally { MsiCloseHandle(record); }
                uint summary; Check(MsiGetSummaryInformation(database, null, 20, out summary));
                try { Summary(summary, 2, "Driver Atlas Setup"); Summary(summary, 3, "Driver Atlas 1.1.1"); Summary(summary, 4, "Driver Atlas"); Summary(summary, 7, "x64;1033"); Summary(summary, 9, Guid.NewGuid().ToString("B").ToUpperInvariant()); Summary(summary, 14, 500); Summary(summary, 15, 10); Summary(summary, 18, "Driver Atlas package builder"); Check(MsiSummaryInfoPersist(summary)); } finally { MsiCloseHandle(summary); }
                Check(MsiDatabaseCommit(database));
            } finally { MsiCloseHandle(database); }
            Console.WriteLine("Built " + path); return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
