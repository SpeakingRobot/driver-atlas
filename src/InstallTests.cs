using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DriverAtlas
{
    // In-process test doubles substitute only Windows COM and privileges. The production
    // selection, validation, download/install sequencing and history code runs unchanged.
    public static class InstallTests
    {
        static void Reject(Action operation, string contains, Action<bool, string> check)
        {
            try { operation(); check(false, "expected rejection: " + contains); }
            catch (InvalidOperationException ex) { check(ex.Message.IndexOf(contains, StringComparison.OrdinalIgnoreCase) >= 0, "rejection: " + contains); }
            catch (UnauthorizedAccessException ex) { check(ex.Message.IndexOf(contains, StringComparison.OrdinalIgnoreCase) >= 0, "rejection: " + contains); }
        }
        static DriverUpdate Choice(string id) { return new DriverUpdate { Id = id, Revision = 1, Title = "Driver " + id + " - 2.0.0.0", License = "Terms " + id }; }
        static List<DriverUpdate> Choices() { return new List<DriverUpdate> { Choice("A"), Choice("B"), Choice("C") }; }
        public static void Run(Action<bool, string> check)
        {
            var choices = Choices(); var platform = new TestEnvironment(choices); var journal = new TestJournal();
            var report = UpdateService.InstallUsing(UpdateSelection.Individual(choices[1]), journal, text => { }, platform);
            check(platform.Installed.SequenceEqual(new[] { "B" }) && report.Succeeded == 1 && report.Failed == 0, "individual update installs exactly the clicked driver");
            check(journal.Rows.Select(r => r.Status).SequenceEqual(new[] { "Started", "Succeeded" }), "individual update records start and completion");
            check(platform.Accepted.SequenceEqual(new[] { "B" }), "only the installed driver's license is accepted");
            check(platform.Session.Searcher.Online && platform.Session.Searcher.Criteria == UpdateService.Criteria, "pre-install scan uses online driver-only eligibility criteria");
            platform = new TestEnvironment(choices); journal = new TestJournal();
            report = UpdateService.InstallUsing(UpdateSelection.All(choices), journal, text => { }, platform);
            check(platform.Installed.SequenceEqual(new[] { "A", "B", "C" }) && report.Succeeded == 3 && report.Remaining == 0, "Update All installs every eligible driver once in order");
            check(journal.Rows.Count == 6 && journal.Rows.Select(r => r.Session).Distinct().Count() == 1, "bulk update shares one session and journals each driver");
            choices[0].Selected = true; choices[2].Selected = true;
            platform = new TestEnvironment(choices);
            UpdateService.InstallUsing(UpdateSelection.Selected(choices), new TestJournal(), text => { }, platform);
            check(platform.Installed.SequenceEqual(new[] { "A", "C" }), "selected updates exclude unchecked drivers");

            choices[1].SkipReason = "Older driver";
            check(UpdateSelection.All(choices).Select(u => u.Id).SequenceEqual(new[] { "A", "C" }), "Update All excludes older-version offers");
            check(UpdateSelection.Individual(choices[1]).Count == 0, "individual update cannot select a blocked offer");
            check(UpdateSelection.All(choices).Count == 2, "selection snapshot contains full eligible list independent of UI filtering");
            Reject(() => UpdateService.InstallUsing(new[] { choices[1] }, new TestJournal(), text => { }, new TestEnvironment(choices)), "lower-version", check);
            choices = Choices();
            platform = new TestEnvironment(choices) { Administrator = false };
            Reject(() => UpdateService.InstallUsing(choices, new TestJournal(), text => { }, platform), "administrator", check);
            check(platform.Created == 0, "missing administrator permission never creates update COM objects");
            platform = new TestEnvironment(choices) { PendingRestart = true };
            Reject(() => UpdateService.InstallUsing(choices, new TestJournal(), text => { }, platform), "pending restart", check);
            Reject(() => UpdateService.InstallUsing(new DriverUpdate[0], new TestJournal(), text => { }, new TestEnvironment(choices)), "No drivers", check);
            Reject(() => UpdateService.InstallUsing(new[] { choices[0], choices[0] }, new TestJournal(), text => { }, new TestEnvironment(choices)), "more than once", check);
            platform = new TestEnvironment(choices); platform.Updates.RemoveAt(2);
            Reject(() => UpdateService.InstallUsing(choices, new TestJournal(), text => { }, platform), "available updates changed", check);
            check(platform.Installed.Count == 0 && platform.Downloaded.Count == 0, "missing offer aborts entire batch before downloading");
            platform = new TestEnvironment(choices); platform.Updates[2].Identity.RevisionNumber = 2;
            Reject(() => UpdateService.InstallUsing(choices, new TestJournal(), text => { }, platform), "available updates changed", check);
            platform = new TestEnvironment(choices); platform.Updates[2].EulaText = "Changed terms";
            Reject(() => UpdateService.InstallUsing(choices, new TestJournal(), text => { }, platform), "license changed", check);
            check(platform.Downloaded.Count == 0, "a changed license on the LAST item aborts the whole batch before download");
            platform = new TestEnvironment(choices) { SearchResult = 3 };
            Reject(() => UpdateService.InstallUsing(choices, new TestJournal(), text => { }, platform), "incomplete", check);
            platform = new TestEnvironment(choices) { Busy = true };
            Reject(() => UpdateService.InstallUsing(choices, new TestJournal(), text => { }, platform), "already installing", check);
            platform = new TestEnvironment(choices) { RestartBeforeInstall = true };
            Reject(() => UpdateService.InstallUsing(choices, new TestJournal(), text => { }, platform), "Restart Windows", check);

            platform = new TestEnvironment(choices); platform.Updates[0].DownloadCode = 4; journal = new TestJournal();
            report = UpdateService.InstallUsing(choices, journal, text => { }, platform);
            check(platform.Installed.SequenceEqual(new[] { "B", "C" }) && report.Failed == 1 && report.Succeeded == 2, "download failure skips that driver and continues the remaining batch");
            check(journal.Rows[1].Status == "Failed" && journal.Rows[1].Detail.Contains("Download Failed"), "download failure is recorded with diagnostics");
            platform = new TestEnvironment(choices); platform.Updates[0].InstallCode = 3; journal = new TestJournal();
            report = UpdateService.InstallUsing(choices, journal, text => { }, platform);
            check(report.Succeeded == 2 && report.Failed == 1 && journal.Rows[1].Status == "Partial failure", "partial install result is never counted as success");
            platform = new TestEnvironment(choices); platform.Updates[0].ThrowInstall = true; journal = new TestJournal();
            report = UpdateService.InstallUsing(choices, journal, text => { }, platform);
            check(report.Failed == 1 && report.Succeeded == 2 && journal.Rows[1].Detail.Contains("Simulated install exception"), "install exception is journaled and later drivers can proceed");
            platform = new TestEnvironment(choices); platform.Updates[0].Restart = true;
            report = UpdateService.InstallUsing(choices, new TestJournal(), text => { }, platform);
            check(platform.Installed.SequenceEqual(new[] { "A" }) && report.Restart && report.Remaining == 2, "restart-required result stops the queue and leaves two remaining");
            platform = new TestEnvironment(choices) { RestartAfterInstall = true };
            report = UpdateService.InstallUsing(choices, new TestJournal(), text => { }, platform);
            check(platform.Installed.SequenceEqual(new[] { "A" }) && report.Restart && report.Remaining == 2, "Windows restart status also stops the queue");
            platform = new TestEnvironment(choices); journal = new TestJournal { FailAtWrite = 1 };
            try { UpdateService.InstallUsing(choices, journal, text => { }, platform); } catch (IOException) { }
            check(platform.Installed.Count == 0 && platform.Downloaded.Count == 0, "unwritable history prevents installation");
            platform = new TestEnvironment(choices); journal = new TestJournal { FailAtWrite = 2 };
            try { UpdateService.InstallUsing(choices, journal, text => { }, platform); } catch (IOException) { }
            check(platform.Installed.SequenceEqual(new[] { "A" }) && journal.Rows.Count == 1 && journal.Rows[0].Status == "Started", "completion-history failure preserves Started and stops the queue");

            var inventory = new Inventory(); inventory.Drivers.Add(new DriverInfo { DeviceId = "BT", Name = "Bluetooth", Version = "1.5.1012.3", HardwareIds = new List<string> { "USB\\BT" } });
            var oldOffer = new DriverUpdate { Title = "Realtek - Bluetooth - 1.5.1009.3", HardwareId = "usb\\bt" };
            VersionPolicy.Assess(inventory, new[] { oldOffer });
            check(!oldOffer.CanInstall && oldOffer.SkipReason.Contains("1.5.1012.3"), "real machine's Bluetooth downgrade is blocked");
            oldOffer.Title = "Realtek - Bluetooth - 1.5.1013.3"; VersionPolicy.Assess(inventory, new[] { oldOffer });
            check(oldOffer.CanInstall, "a newer matched driver remains eligible");
            oldOffer.Title = "Unversioned driver"; VersionPolicy.Assess(inventory, new[] { oldOffer });
            check(oldOffer.CanInstall, "missing package version does not invent an older-version determination");
        }
    }
    public sealed class TestJournal : IHistoryWriter
    {
        public List<HistoryEntry> Rows = new List<HistoryEntry>(); public int FailAtWrite;
        public void Append(HistoryEntry row) { if (FailAtWrite > 0 && Rows.Count + 1 >= FailAtWrite) throw new IOException("Simulated unwritable history"); Rows.Add(row); }
    }
    public sealed class TestIdentity { public string UpdateID { get; set; } public int RevisionNumber { get; set; } }
    public sealed class TestUpdate
    {
        readonly TestEnvironment environment;
        public TestIdentity Identity { get; set; }
        public string EulaText { get; set; }
        public bool EulaAccepted { get; set; }
        public bool IsDownloaded { get; set; }
        public int DownloadCode = 2, InstallCode = 2; public bool Restart, ThrowInstall;
        public TestUpdate(DriverUpdate choice, TestEnvironment environment) { this.environment = environment; Identity = new TestIdentity { UpdateID = choice.Id, RevisionNumber = choice.Revision }; EulaText = choice.License; }
        public void AcceptEula() { EulaAccepted = true; environment.Accepted.Add(Identity.UpdateID); }
    }
    public sealed class TestCollection
    {
        public List<TestUpdate> Rows = new List<TestUpdate>();
        public int Count { get { return Rows.Count; } }
        public TestUpdate Item(int index) { return Rows[index]; }
        public int Add(TestUpdate update) { Rows.Add(update); return Rows.Count - 1; }
    }
    public sealed class TestResult
    {
        public int ResultCode { get; set; } public int HResult { get; set; } public bool RebootRequired { get; set; }
        public TestCollection Updates { get; set; }
        public TestResult GetUpdateResult(int index) { return this; }
    }
    public sealed class TestSearcher
    {
        readonly TestEnvironment environment;
        public bool Online { get; set; } public string Criteria;
        public TestSearcher(TestEnvironment environment) { this.environment = environment; }
        public TestResult Search(string criteria) { Criteria = criteria; return new TestResult { ResultCode = environment.SearchResult, Updates = new TestCollection { Rows = environment.Updates } }; }
    }
    public sealed class TestDownloader
    {
        readonly TestEnvironment environment; public TestCollection Updates { get; set; }
        public TestDownloader(TestEnvironment environment) { this.environment = environment; }
        public TestResult Download() { var u = Updates.Item(0); environment.Downloaded.Add(u.Identity.UpdateID); u.IsDownloaded = u.DownloadCode == 2; return new TestResult { ResultCode = u.DownloadCode, HResult = u.DownloadCode == 2 ? 0 : unchecked((int)0x80240022) }; }
    }
    public sealed class TestInstaller
    {
        readonly TestEnvironment environment; public TestCollection Updates { get; set; } public bool AllowSourcePrompts { get; set; }
        public bool IsBusy { get { return environment.Busy; } }
        public bool RebootRequiredBeforeInstallation { get { return environment.RestartBeforeInstall; } }
        public TestInstaller(TestEnvironment environment) { this.environment = environment; }
        public TestResult Install() { var u = Updates.Item(0); if (u.ThrowInstall) throw new InvalidOperationException("Simulated install exception"); environment.Installed.Add(u.Identity.UpdateID); return new TestResult { ResultCode = u.InstallCode, RebootRequired = u.Restart }; }
    }
    public sealed class TestSession
    {
        readonly TestEnvironment environment; public string ClientApplicationID { get; set; } public TestSearcher Searcher;
        public TestSession(TestEnvironment environment) { this.environment = environment; Searcher = new TestSearcher(environment); }
        public TestSearcher CreateUpdateSearcher() { return Searcher; }
        public TestDownloader CreateUpdateDownloader() { return new TestDownloader(environment); }
        public TestInstaller CreateUpdateInstaller() { return new TestInstaller(environment); }
    }
    public sealed class TestEnvironment : IUpdateEnvironment
    {
        public bool Administrator = true, PendingRestart, Busy, RestartBeforeInstall, RestartAfterInstall;
        public int SearchResult = 2, Created; public TestSession Session;
        public List<TestUpdate> Updates; public List<string> Installed = new List<string>(), Downloaded = new List<string>(), Accepted = new List<string>();
        public TestEnvironment(IEnumerable<DriverUpdate> choices) { Updates = choices.Select(c => new TestUpdate(c, this)).ToList(); Session = new TestSession(this); }
        public bool IsAdministrator { get { return Administrator; } }
        public bool RestartPending() { return PendingRestart || (RestartAfterInstall && Installed.Count > 0); }
        public object Create(string id) { Created++; return id == "Microsoft.Update.Session" ? (object)Session : new TestCollection(); }
        public void Release(object obj) { }
    }
}
