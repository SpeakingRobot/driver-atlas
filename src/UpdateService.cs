using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DriverAtlas
{
    public interface IHistoryWriter { void Append(HistoryEntry entry); }
    public interface IUpdateEnvironment
    {
        bool IsAdministrator { get; }
        bool RestartPending();
        object Create(string progId);
        void Release(object obj);
    }
    public sealed class WindowsUpdateEnvironment : IUpdateEnvironment
    {
        public bool IsAdministrator { get { return Program.IsAdministrator(); } }
        public bool RestartPending() { return UpdateService.RestartPending(); }
        public object Create(string progId) { return Activator.CreateInstance(Type.GetTypeFromProgID(progId, true)); }
        public void Release(object obj) { if (obj != null && Marshal.IsComObject(obj)) Marshal.FinalReleaseComObject(obj); }
    }
    public sealed class HistoryStore : IHistoryWriter
    {
        readonly string folder;
        public List<HistoryEntry> Entries { get; private set; }
        public string Warning { get; private set; }
        public HistoryStore(string folder)
        {
            this.folder = folder; Entries = new List<HistoryEntry>();
            if (!Directory.Exists(folder)) return;
            foreach (string file in Directory.GetFiles(folder, "*.json"))
            {
                try { var e = new JavaScriptSerializer().Deserialize<HistoryEntry>(File.ReadAllText(file)); if (e != null) Entries.Add(e); }
                catch (Exception ex) { Warning = "Some history records could not be read: " + ex.Message; }
            }
            Entries = Entries.OrderByDescending(e => e.Time).ToList();
        }
        // One immutable, atomically renamed record per transition survives interruption of a later update.
        public void Append(HistoryEntry entry)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + "-" + Guid.NewGuid().ToString("N") + ".json");
            string temp = path + ".tmp";
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(entry)); File.Move(temp, path);
            lock (Entries) Entries.Insert(0, entry);
        }
    }

    public static class UpdateService
    {
        public const string Criteria = "IsInstalled=0 and Type='Driver' and IsHidden=0";
        public static Task<T> OnSta<T>(Func<T> work)
        {
            var completion = new TaskCompletionSource<T>();
            var thread = new Thread(() => {
                try { completion.SetResult(work()); } catch (Exception ex) { completion.SetException(ex); }
            });
            thread.IsBackground = true; thread.SetApartmentState(ApartmentState.STA); thread.Start();
            return completion.Task;
        }
        static dynamic Create(string progId) { return Activator.CreateInstance(Type.GetTypeFromProgID(progId, true)); }
        static void Release(object obj) { if (obj != null && Marshal.IsComObject(obj)) Marshal.FinalReleaseComObject(obj); }
        static string Text(Func<object> getter) { try { return Convert.ToString(getter()); } catch { return ""; } }
        static DriverUpdate Describe(dynamic update)
        {
            DateTime date; DateTime.TryParse(Text(() => update.DriverVerDate), out date);
            return new DriverUpdate {
                Id = (string)update.Identity.UpdateID, Revision = (int)update.Identity.RevisionNumber, Title = (string)update.Title,
                Description = Text(() => update.Description), Provider = Text(() => update.DriverProvider),
                Model = Text(() => update.DriverModel), Class = Text(() => update.DriverClass), HardwareId = Text(() => update.DriverHardwareID),
                DriverDate = date, License = Text(() => update.EulaText), LicenseAccepted = (bool)update.EulaAccepted,
                Bytes = Convert.ToInt64(update.MaxDownloadSize)
            };
        }
        public static List<DriverUpdate> Scan()
        {
            dynamic session = null, searcher = null, result = null, updates = null;
            try {
                session = Create("Microsoft.Update.Session"); session.ClientApplicationID = "Driver Atlas";
                searcher = session.CreateUpdateSearcher(); searcher.Online = true;
                result = searcher.Search(Criteria);
                if ((int)result.ResultCode != 2) throw new InvalidOperationException("Windows Update returned an incomplete scan (result " + result.ResultCode + "). Try again before installing drivers.");
                updates = result.Updates;
                var list = new List<DriverUpdate>();
                for (int i = 0; i < (int)updates.Count; i++) {
                    dynamic u = updates.Item(i); try { list.Add(Describe(u)); } finally { Release(u); }
                }
                return list;
            }
            finally { Release(updates); Release(result); Release(searcher); Release(session); }
        }
        public static bool RestartPending()
        {
            dynamic info = null; try { info = Create("Microsoft.Update.SystemInfo"); return (bool)info.RebootRequired; }
            finally { Release(info); }
        }
        public static string ResultName(int code)
        {
            switch (code) { case 0: return "Not started"; case 1: return "In progress"; case 2: return "Succeeded"; case 3: return "Partial failure"; case 4: return "Failed"; case 5: return "Aborted"; default: return "Unknown result " + code; }
        }
        public static InstallReport Install(IList<DriverUpdate> selected, HistoryStore history, Action<string> progress)
        {
            if (!Program.IsAdministrator()) throw new UnauthorizedAccessException("Enable administrator access before installing drivers.");
            var currentInventory = HardwareReader.Read();
            if (currentInventory.Drivers.Count == 0) throw new InvalidOperationException("Installed driver versions could not be checked. No drivers were installed.");
            VersionPolicy.Assess(currentInventory, selected);
            return InstallUsing(selected, history, progress, new WindowsUpdateEnvironment());
        }
        internal static InstallReport InstallUsing(IList<DriverUpdate> selected, IHistoryWriter history, Action<string> progress, IUpdateEnvironment environment)
        {
            if (!environment.IsAdministrator) throw new UnauthorizedAccessException("Enable administrator access before installing drivers.");
            if (selected.Count == 0) throw new InvalidOperationException("No drivers were selected.");
            if (selected.Any(u => !u.CanInstall)) throw new InvalidOperationException("A lower-version driver offer cannot be installed. Scan again.");
            if (selected.Select(u => u.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != selected.Count) throw new InvalidOperationException("The same driver update was selected more than once.");
            if (environment.RestartPending()) throw new InvalidOperationException("Windows reports a pending restart. Restart this PC before installing more updates.");
            var report = new InstallReport(); string sessionId = Guid.NewGuid().ToString("N");
            dynamic session = null, searcher = null, result = null, updates = null, preflightInstaller = null;
            try {
                progress("Rechecking selected drivers with Windows Update…");
                session = environment.Create("Microsoft.Update.Session"); session.ClientApplicationID = "Driver Atlas";
                preflightInstaller = session.CreateUpdateInstaller();
                if ((bool)preflightInstaller.IsBusy) throw new InvalidOperationException("Windows Update is already installing something. Wait for it to finish.");
                if ((bool)preflightInstaller.RebootRequiredBeforeInstallation) throw new InvalidOperationException("Restart Windows before installing these updates.");
                searcher = session.CreateUpdateSearcher(); searcher.Online = true; result = searcher.Search(Criteria);
                if ((int)result.ResultCode != 2) throw new InvalidOperationException("Pre-installation scan was incomplete. No drivers were installed.");
                updates = result.Updates;
                var indices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < (int)updates.Count; i++) {
                    dynamic u = updates.Item(i); try { indices[(string)u.Identity.UpdateID + ":" + (int)u.Identity.RevisionNumber] = i; } finally { Release(u); }
                }
                foreach (var choice in selected)
                    if (!indices.ContainsKey(choice.Id + ":" + choice.Revision)) throw new InvalidOperationException("The available updates changed. Scan again and review the new list. No drivers were installed.");
                // Validate every license before any download or installation, including later items in a batch.
                foreach (var choice in selected) {
                    dynamic candidate = updates.Item(indices[choice.Id + ":" + choice.Revision]);
                    try { if (!String.Equals(Text(() => candidate.EulaText), choice.License, StringComparison.Ordinal)) throw new InvalidOperationException("A license changed. Scan again to review it. No drivers were installed."); }
                    finally { environment.Release(candidate); }
                }
                for (int index = 0; index < selected.Count; index++)
                {
                    var choice = selected[index];
                    dynamic u = null, batch = null, downloader = null, download = null, installer = null, installation = null, outcome = null;
                    var entry = new HistoryEntry { Session = sessionId, UpdateId = choice.Id, Title = choice.Title, Time = DateTime.UtcNow };
                    bool started = false;
                    try {
                        u = updates.Item(indices[choice.Id + ":" + choice.Revision]);
                        // A changed license must be reviewed again even if the update identity is unchanged.
                        if (!String.Equals(Text(() => u.EulaText), choice.License, StringComparison.Ordinal)) throw new InvalidOperationException("The license changed. Scan again to review it.");
                        history.Append(new HistoryEntry { Session = sessionId, UpdateId = choice.Id, Title = choice.Title, Time = DateTime.UtcNow, Status = "Started", Detail = "User confirmed installation. A later result records completion; without one the outcome is unknown." });
                        started = true;
                        if (!(bool)u.EulaAccepted) u.AcceptEula();
                        batch = environment.Create("Microsoft.Update.UpdateColl"); batch.Add(u);
                        progress("Downloading " + (index + 1) + " of " + selected.Count + ": " + choice.DisplayName);
                        downloader = session.CreateUpdateDownloader(); downloader.Updates = batch; download = downloader.Download();
                        if ((int)download.ResultCode != 2 || !(bool)u.IsDownloaded) throw new InvalidOperationException("Download " + ResultName((int)download.ResultCode) + ". HRESULT 0x" + ((int)download.HResult).ToString("X8"));
                        progress("Installing " + (index + 1) + " of " + selected.Count + ": " + choice.DisplayName);
                        installer = session.CreateUpdateInstaller(); installer.Updates = batch; installer.AllowSourcePrompts = false;
                        if ((bool)installer.RebootRequiredBeforeInstallation) throw new InvalidOperationException("Windows now requires a restart before installation.");
                        installation = installer.Install(); outcome = installation.GetUpdateResult(0);
                        int code = (int)outcome.ResultCode;
                        entry.Status = ResultName(code); entry.Detail = "HRESULT 0x" + ((int)outcome.HResult).ToString("X8");
                        entry.Restart = (bool)installation.RebootRequired || (bool)outcome.RebootRequired;
                        if (code == 2) report.Succeeded++; else report.Failed++;
                        report.Restart |= entry.Restart;
                    }
                    catch (Exception ex) { entry.Status = "Failed"; entry.Detail = Explain(ex); report.Failed++; }
                    finally { environment.Release(outcome); environment.Release(installation); environment.Release(installer); environment.Release(download); environment.Release(downloader); environment.Release(batch); environment.Release(u); }
                    entry.Time = DateTime.UtcNow;
                    // If recording fails after an install, stop; the Started record preserves an unknown outcome.
                    if (started || entry.Status == "Failed") history.Append(entry);
                    progress(entry.Status + ": " + choice.DisplayName);
                    report.Remaining = selected.Count - index - 1;
                    if (report.Restart || environment.RestartPending()) { report.Restart = true; break; }
                }
                return report;
            }
            finally { environment.Release(preflightInstaller); environment.Release(updates); environment.Release(result); environment.Release(searcher); environment.Release(session); }
        }
        public static string Explain(Exception ex)
        {
            while (ex is System.Reflection.TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
            string advice = "";
            switch (unchecked((uint)ex.HResult)) {
                case 0x80070005: advice = " Enable administrator access, or check your organization's update policy."; break;
                case 0x80070422: advice = " The Windows Update service is disabled. Enable it in Windows settings."; break;
                case 0x8024001E: advice = " The Windows Update service stopped. Retry after it restarts."; break;
                case 0x8024402C: advice = " Check your internet, DNS, or proxy settings."; break;
                case 0x80240009: advice = " Another update operation is in progress. Try again later."; break;
            }
            return ex.Message + " (0x" + ex.HResult.ToString("X8") + ")" + advice;
        }
    }
}
