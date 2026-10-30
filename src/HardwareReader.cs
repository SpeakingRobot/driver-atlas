using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;

namespace DriverAtlas
{
    public static class HardwareReader
    {
        static string Value(ManagementBaseObject row, string key)
        {
            try { var v = row[key]; return v == null ? "Not reported" : Convert.ToString(v, CultureInfo.InvariantCulture).Trim(); }
            catch { return "Not reported"; }
        }
        static string Bytes(string value)
        {
            double n;
            if (!Double.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out n) || n <= 0) return "Not reported";
            return (n / 1073741824.0).ToString("0.##", CultureInfo.CurrentCulture) + " GB";
        }
        static string Date(string value)
        {
            try { return ManagementDateTimeConverter.ToDateTime(value).ToString("dd MMM yyyy"); }
            catch { return "Not reported"; }
        }
        static void Query(Inventory result, string query, Action<ManagementObject, int> action)
        {
            try
            {
                var options = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(40), ReturnImmediately = false };
                using (var search = new ManagementObjectSearcher("root\\cimv2", query, options))
                using (var rows = search.Get())
                {
                    int index = 0;
                    foreach (ManagementObject row in rows) using (row) action(row, ++index);
                }
            }
            catch (Exception ex) { result.Warnings.Add(query + ": " + ex.Message); }
        }
        static HardwareSection Section(Inventory result, string title)
        {
            var s = new HardwareSection(title); result.Sections.Add(s); return s;
        }
        public static Inventory Read()
        {
            var r = new Inventory { CapturedAt = DateTime.Now, Machine = Environment.MachineName };
            Query(r, "SELECT * FROM Win32_ComputerSystem", (o, i) => {
                var s = Section(r, "System overview");
                s.Fields["Computer name"] = Environment.MachineName;
                s.Fields["Manufacturer"] = Value(o, "Manufacturer"); s.Fields["Model"] = Value(o, "Model");
                s.Fields["System type"] = Value(o, "SystemType"); s.Fields["Total memory"] = Bytes(Value(o, "TotalPhysicalMemory"));
                r.Machine = Value(o, "Manufacturer") + " " + Value(o, "Model");
            });
            Query(r, "SELECT * FROM Win32_OperatingSystem", (o, i) => {
                var s = Section(r, "Windows");
                s.Fields["Edition"] = Value(o, "Caption"); s.Fields["Version / build"] = Value(o, "Version") + " / " + Value(o, "BuildNumber");
                s.Fields["Architecture"] = Value(o, "OSArchitecture"); s.Fields["Installed"] = Date(Value(o, "InstallDate"));
                s.Fields["Last boot"] = Date(Value(o, "LastBootUpTime")); s.Fields["System directory"] = Value(o, "WindowsDirectory");
            });
            Query(r, "SELECT * FROM Win32_Processor", (o, i) => {
                var s = Section(r, "Processor " + i); s.Fields["Model"] = Value(o, "Name"); s.Fields["Manufacturer"] = Value(o, "Manufacturer");
                s.Fields["Cores / logical processors"] = Value(o, "NumberOfCores") + " / " + Value(o, "NumberOfLogicalProcessors");
                s.Fields["Maximum clock"] = Value(o, "MaxClockSpeed") + " MHz"; s.Fields["Socket"] = Value(o, "SocketDesignation");
                if (i == 1) r.Summary = Value(o, "Name");
            });
            Query(r, "SELECT * FROM Win32_BaseBoard", (o, i) => {
                var s = Section(r, "Motherboard"); s.Fields["Manufacturer"] = Value(o, "Manufacturer"); s.Fields["Product"] = Value(o, "Product");
                s.Fields["Version"] = Value(o, "Version"); s.Fields["Serial number"] = Value(o, "SerialNumber");
            });
            Query(r, "SELECT * FROM Win32_BIOS", (o, i) => {
                var s = Section(r, "BIOS / firmware"); s.Fields["Manufacturer"] = Value(o, "Manufacturer"); s.Fields["Version"] = Value(o, "SMBIOSBIOSVersion");
                s.Fields["Release date"] = Date(Value(o, "ReleaseDate")); s.Fields["Serial number"] = Value(o, "SerialNumber");
            });
            Query(r, "SELECT * FROM Win32_PhysicalMemory", (o, i) => {
                var s = Section(r, "Memory module " + i); s.Fields["Capacity"] = Bytes(Value(o, "Capacity")); s.Fields["Slot"] = Value(o, "DeviceLocator");
                s.Fields["Manufacturer"] = Value(o, "Manufacturer"); s.Fields["Part number"] = Value(o, "PartNumber");
                s.Fields["Rated / configured speed"] = Value(o, "Speed") + " / " + Value(o, "ConfiguredClockSpeed") + " MT/s";
            });
            Query(r, "SELECT * FROM Win32_VideoController", (o, i) => {
                var s = Section(r, "Graphics " + i); s.Fields["Model"] = Value(o, "Name"); s.Fields["Driver version"] = Value(o, "DriverVersion");
                s.Fields["Driver date"] = Date(Value(o, "DriverDate")); s.Fields["Video processor"] = Value(o, "VideoProcessor");
                s.Fields["Current resolution"] = Value(o, "CurrentHorizontalResolution") + " × " + Value(o, "CurrentVerticalResolution");
                s.Fields["Refresh rate"] = Value(o, "CurrentRefreshRate") + " Hz";
            });
            Query(r, "SELECT * FROM Win32_DiskDrive", (o, i) => {
                var s = Section(r, "Storage device " + i); s.Fields["Model"] = Value(o, "Model"); s.Fields["Capacity"] = Bytes(Value(o, "Size"));
                s.Fields["Interface"] = Value(o, "InterfaceType"); s.Fields["Serial number"] = Value(o, "SerialNumber");
                s.Fields["Partitions"] = Value(o, "Partitions"); s.Fields["Status"] = Value(o, "Status");
            });
            Query(r, "SELECT * FROM Win32_LogicalDisk WHERE DriveType=3", (o, i) => {
                var s = Section(r, "Volume " + Value(o, "DeviceID")); s.Fields["Label"] = Value(o, "VolumeName");
                s.Fields["Capacity / free"] = Bytes(Value(o, "Size")) + " / " + Bytes(Value(o, "FreeSpace")); s.Fields["File system"] = Value(o, "FileSystem");
            });
            Query(r, "SELECT * FROM Win32_NetworkAdapter WHERE PhysicalAdapter=True", (o, i) => {
                var s = Section(r, "Network adapter " + i); s.Fields["Name"] = Value(o, "Name"); s.Fields["Manufacturer"] = Value(o, "Manufacturer");
                s.Fields["MAC address"] = Value(o, "MACAddress"); s.Fields["Connection"] = Value(o, "NetConnectionID");
            });
            Query(r, "SELECT * FROM Win32_SoundDevice", (o, i) => {
                var s = Section(r, "Audio device " + i); s.Fields["Name"] = Value(o, "Name"); s.Fields["Manufacturer"] = Value(o, "Manufacturer"); s.Fields["Status"] = Value(o, "Status");
            });
            var ids = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            Query(r, "SELECT DeviceID,HardwareID,CompatibleID FROM Win32_PnPEntity", (o, i) => {
                var list = new List<string>();
                foreach (var key in new[] { "HardwareID", "CompatibleID" }) {
                    var values = o[key] as string[]; if (values != null) list.AddRange(values);
                }
                ids[Value(o, "DeviceID")] = list;
            });
            Query(r, "SELECT * FROM Win32_PnPSignedDriver", (o, i) => {
                string name = Value(o, "DeviceName"), deviceId = Value(o, "DeviceID");
                if (deviceId == "Not reported" || name == "Not reported") return;
                List<string> hardware; if (!ids.TryGetValue(deviceId, out hardware)) hardware = new List<string>();
                string single = Value(o, "HardWareID"); if (single != "Not reported") hardware.Add(single);
                r.Drivers.Add(new DriverInfo { DeviceId = deviceId, Name = name, Version = Value(o, "DriverVersion"),
                    Provider = Value(o, "DriverProviderName"), Class = Value(o, "DeviceClass"), Inf = Value(o, "InfName"),
                    Date = Date(Value(o, "DriverDate")), Signed = Value(o, "IsSigned").Equals("True", StringComparison.OrdinalIgnoreCase), HardwareIds = hardware.Distinct(StringComparer.OrdinalIgnoreCase).ToList() });
            });
            r.Drivers = r.Drivers.GroupBy(d => d.DeviceId, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).OrderBy(d => d.Name).ToList();
            return r;
        }
    }
}
