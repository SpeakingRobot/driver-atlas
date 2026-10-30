using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.RegularExpressions;

namespace DriverAtlas
{
    public sealed class DriverInfo
    {
        public string DeviceId { get; set; }
        public string Name { get; set; }
        public string Version { get; set; }
        public string Provider { get; set; }
        public string Class { get; set; }
        public string Inf { get; set; }
        public string Date { get; set; }
        public bool Signed { get; set; }
        public List<string> HardwareIds { get; set; }
        public string SignedLabel { get { return Signed ? "Yes" : "No / unknown"; } }
    }

    public sealed class HardwareSection
    {
        public string Title { get; set; }
        public Dictionary<string, string> Fields { get; set; }
        public HardwareSection(string title) { Title = title; Fields = new Dictionary<string, string>(); }
    }

    public sealed class Inventory
    {
        public List<HardwareSection> Sections { get; set; }
        public List<DriverInfo> Drivers { get; set; }
        public List<string> Warnings { get; set; }
        public string Machine { get; set; }
        public string Summary { get; set; }
        public DateTime CapturedAt { get; set; }
        public Inventory() { Sections = new List<HardwareSection>(); Drivers = new List<DriverInfo>(); Warnings = new List<string>(); }
    }

    public sealed class DriverUpdate : INotifyPropertyChanged
    {
        public string Id { get; set; }
        public int Revision { get; set; }
        public string Title { get; set; }
        public string Description { get; set; }
        public string Provider { get; set; }
        public string Model { get; set; }
        public string Class { get; set; }
        public string HardwareId { get; set; }
        public DateTime DriverDate { get; set; }
        public string License { get; set; }
        public bool LicenseAccepted { get; set; }
        public long Bytes { get; set; }
        public string SkipReason { get; set; }
        public bool CanInstall { get { return String.IsNullOrEmpty(SkipReason); } }
        public string EligibilityLabel { get { return CanInstall ? "Available" : "Older version skipped"; } }
        private bool selected;
        public bool Selected { get { return selected; } set { selected = value; if (PropertyChanged != null) PropertyChanged(this, new PropertyChangedEventArgs("Selected")); } }
        public string DisplayName { get { return String.IsNullOrWhiteSpace(Model) ? Title : Model; } }
        public string DateLabel { get { return DriverDate == DateTime.MinValue ? "Unknown" : DriverDate.ToString("dd MMM yyyy"); } }
        public event PropertyChangedEventHandler PropertyChanged;
    }

    public sealed class HistoryEntry
    {
        public string Session { get; set; }
        public string UpdateId { get; set; }
        public string Title { get; set; }
        public DateTime Time { get; set; }
        public string Status { get; set; }
        public string Detail { get; set; }
        public bool Restart { get; set; }
        public string TimeLabel { get { return Time.ToLocalTime().ToString("dd MMM yyyy HH:mm"); } }
        public string RestartLabel { get { return Restart ? "Required" : "—"; } }
    }

    public sealed class InstallReport
    {
        public int Succeeded;
        public int Failed;
        public bool Restart;
        public int Remaining;
    }

    public static class UpdateSelection
    {
        public static List<DriverUpdate> All(IEnumerable<DriverUpdate> offers) { return offers.Where(u => u.CanInstall).ToList(); }
        public static List<DriverUpdate> Individual(DriverUpdate offer) { return offer != null && offer.CanInstall ? new List<DriverUpdate> { offer } : new List<DriverUpdate>(); }
        public static List<DriverUpdate> Selected(IEnumerable<DriverUpdate> offers) { return offers.Where(u => u.CanInstall && u.Selected).ToList(); }
    }

    public static class VersionPolicy
    {
        public static void Assess(Inventory inventory, IEnumerable<DriverUpdate> offers)
        {
            foreach (var u in offers) {
                u.SkipReason = null;
                Version candidate;
                var match = Regex.Match(u.Title ?? "", @"(?<![\d.])(\d+(?:\.\d+){1,3})\s*$");
                if (!match.Success || !Version.TryParse(match.Groups[1].Value, out candidate) || inventory == null) continue;
                foreach (var d in inventory.Drivers) {
                    if (d.HardwareIds == null || !d.HardwareIds.Any(h => String.Equals(h, u.HardwareId, StringComparison.OrdinalIgnoreCase))) continue;
                    Version installed;
                    if (Version.TryParse(d.Version, out installed) && candidate < installed) {
                        u.SkipReason = "Windows offers " + candidate + ", but " + d.Name + " already has " + installed + ". This lower-version offer is excluded from installation.";
                        break;
                    }
                }
            }
        }
    }

    public static class Coverage
    {
        // Count unique devices, not update packages. One package can target several devices.
        // If even one offer cannot be associated with a device, do not invent a percentage.
        public static double? Calculate(Inventory inventory, IList<DriverUpdate> updates)
        {
            if (inventory == null || inventory.Drivers.Count == 0) return null;
            var devices = new HashSet<string>(inventory.Drivers.Select(d => d.DeviceId), StringComparer.OrdinalIgnoreCase);
            var affected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var update in updates)
            {
                var matches = inventory.Drivers.Where(d => d.HardwareIds != null && d.HardwareIds.Any(h => String.Equals(h, update.HardwareId, StringComparison.OrdinalIgnoreCase))).ToList();
                if (String.IsNullOrWhiteSpace(update.HardwareId) || matches.Count == 0) return null;
                foreach (var d in matches) affected.Add(d.DeviceId);
            }
            double value = Math.Round(100.0 * (devices.Count - affected.Count) / devices.Count, 1);
            return affected.Count > 0 ? Math.Min(99.9, value) : 100.0;
        }
    }
}
