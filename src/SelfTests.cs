using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DriverAtlas
{
    public static class SelfTests
    {
        static int assertions;
        static void Check(bool condition, string description)
        {
            if (!condition) throw new Exception("FAILED: " + description); assertions++;
        }
        static DriverInfo Device(string id, params string[] hardwareIds)
        {
            return new DriverInfo { DeviceId = id, Name = id, HardwareIds = hardwareIds.ToList() };
        }
        public static int Run(string output)
        {
            if (String.IsNullOrEmpty(output)) return 2;
            string temp = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)), "history-test-" + Guid.NewGuid().ToString("N"));
            try {
                var inventory = new Inventory(); inventory.Drivers.Add(Device("A", "PCI\\A", "COMPAT\\A")); inventory.Drivers.Add(Device("B", "PCI\\B"));
                var updates = new List<DriverUpdate>();
                Check(Coverage.Calculate(inventory, updates) == 100, "no offers means full Windows Update coverage");
                updates.Add(new DriverUpdate { HardwareId = "pci\\a" });
                Check(Coverage.Calculate(inventory, updates) == 50, "hardware ID comparison is case insensitive");
                updates.Add(new DriverUpdate { HardwareId = "COMPAT\\A" });
                Check(Coverage.Calculate(inventory, updates) == 50, "two offers for one device count once");
                updates.Add(new DriverUpdate { HardwareId = "UNMAPPED" });
                Check(!Coverage.Calculate(inventory, updates).HasValue, "unmatched offers suppress an unreliable percentage");
                updates[2].HardwareId = null;
                Check(!Coverage.Calculate(inventory, updates).HasValue, "missing hardware ID suppresses percentage");
                inventory.Drivers.Add(Device("C", "PCI\\A")); updates.RemoveAt(2);
                Check(Coverage.Calculate(inventory, updates) == 33.3, "one offer can affect multiple devices");
                var manyDevices = new Inventory();
                for (int n = 0; n < 5000; n++) manyDevices.Drivers.Add(Device(n.ToString(), "ID" + n));
                Check(Coverage.Calculate(manyDevices, new List<DriverUpdate> { new DriverUpdate { HardwareId = "ID0" } }) == 99.9, "rounding never claims 100 percent with an affected device");
                Check(!Coverage.Calculate(new Inventory(), updates).HasValue, "missing inventory never produces a score");
                Check(!Coverage.Calculate(null, updates).HasValue, "null inventory handled");
                Check(UpdateService.ResultName(3) == "Partial failure", "partial success is not reported as success");
                var store = new HistoryStore(temp);
                store.Append(new HistoryEntry { Time = DateTime.UtcNow, Title = "Test driver", Session = "test", UpdateId = "id", Status = "Started", Detail = "Unknown until completion" });
                var reopened = new HistoryStore(temp);
                Check(reopened.Entries.Count == 1 && reopened.Entries[0].Status == "Started", "interrupted install retains a durable started record");
                store.Append(new HistoryEntry { Time = DateTime.UtcNow.AddSeconds(1), Title = "Test driver", Session = "test", UpdateId = "id", Status = "Succeeded", Restart = true });
                File.WriteAllText(Path.Combine(temp, "damaged.json"), "{invalid");
                reopened = new HistoryStore(temp);
                Check(reopened.Entries.Count == 2 && reopened.Warning != null, "damaged history does not discard valid records");
                Check(reopened.Entries[0].Restart && reopened.Entries[0].Status == "Succeeded", "newest record first and restart preserved");
                Check(!Directory.GetFiles(temp, "*.tmp").Any(), "history writes leave no pending temporary records");
                InstallTests.Run(Check);
                File.WriteAllText(output, "PASS: " + assertions + " assertions. Individual, selected and bulk install workflows; stale revisions and licenses; download/install failures; restart queue; history durability; downgrade prevention and coverage matching. Windows COM is simulated for install workflow tests.");
                return 0;
            }
            catch (Exception ex) { File.WriteAllText(output, ex.ToString()); return 1; }
            finally {
                // Only delete exact test files in the unique directory created above; no recursive deletion.
                if (Directory.Exists(temp)) { foreach (var file in Directory.GetFiles(temp)) File.Delete(file); Directory.Delete(temp); }
            }
        }
    }
}
