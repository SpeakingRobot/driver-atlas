using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace DriverAtlas
{
    public sealed class MainController
    {
        readonly Window window;
        readonly string dataPath;
        readonly HistoryStore history;
        Inventory inventory;
        List<DriverUpdate> updates = new List<DriverUpdate>();
        Task<Inventory> inventoryTask;
        bool busy;
        bool installing;
        bool scanValid;
        DateTime? lastScan;
        string page = "Status";
        static readonly Brush Blue = new SolidColorBrush(Color.FromRgb(37, 99, 235));
        static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(101, 114, 135));

        T Get<T>(string name) where T : FrameworkElement { return (T)window.FindName(name); }
        void Label(string name, string text) { Get<TextBlock>(name).Text = text; }
        void Click(string name, RoutedEventHandler action) { Get<Button>(name).Click += action; }
        void Activity(string message) { Label("ActivityText", message); }
        void Post(string text) { window.Dispatcher.BeginInvoke(new Action(() => Activity(text))); }

        public MainController(Window window, string dataPath)
        {
            this.window = window; this.dataPath = dataPath;
            history = new HistoryStore(System.IO.Path.Combine(dataPath, "history"));
            foreach (string target in new[] { "Status", "Updates", "Hardware", "History" }) {
                string captured = target; Click("Nav" + captured, (s, e) => Navigate(captured));
            }
            Click("ScanButton", async (s, e) => await Scan());
            Click("ReviewButton", (s, e) => Navigate("Updates"));
            Click("RefreshHardwareButton", async (s, e) => await RefreshHardware());
            Click("AdminButton", (s, e) => Elevate());
            Click("UpdateAllButton", async (s, e) => await Install(UpdateSelection.All(updates)));
            Click("UpdateSelectedButton", async (s, e) => await Install(UpdateSelection.Selected(updates)));
            Click("DetailsButton", (s, e) => ShowDriverDetails());
            Click("WindowsHistoryButton", (s, e) => Launch("ms-settings:windowsupdate-history"));
            Click("DeviceManagerButton", (s, e) => Launch("devmgmt.msc"));
            Click("ExportHistoryButton", (s, e) => ExportHistory());
            Get<TextBox>("UpdateSearch").TextChanged += (s, e) => FilterUpdates();
            Get<TextBox>("DriverSearch").TextChanged += (s, e) => FilterDrivers();
            Get<DataGrid>("UpdatesGrid").MouseDoubleClick += (s, e) => { if (!(e.OriginalSource is Button)) ShowDriverDetails(); };
            Get<DataGrid>("UpdatesGrid").AddHandler(Button.ClickEvent, new RoutedEventHandler(async (s, e) => {
                var button = e.OriginalSource as Button;
                if (button != null && button.Tag is DriverUpdate) { e.Handled = true; await Install(UpdateSelection.Individual((DriverUpdate)button.Tag)); }
            }));
            Get<DataGrid>("HistoryGrid").MouseDoubleClick += (s, e) => {
                var entry = Get<DataGrid>("HistoryGrid").SelectedItem as HistoryEntry;
                if (entry != null) ShowText("Update attempt", entry.Title + "\r\n\r\n" + entry.TimeLabel + " · " + entry.Status + "\r\nSession: " + entry.Session + "\r\n\r\n" + entry.Detail);
            };
            window.Closing += (s, e) => {
                if (installing) { e.Cancel = true; MessageBox.Show(window, "Wait for the current driver installation to finish before closing Driver Atlas.", "Installation in progress"); }
            };
            window.Loaded += async (s, e) => {
                await RefreshHardware();
                if (history.Warning != null) Activity(history.Warning);
                try { bool restart = await UpdateService.OnSta(() => UpdateService.RestartPending()); SetRestart(restart); } catch { }
            };
            bool admin = Program.IsAdministrator();
            Get<Button>("AdminButton").Content = admin ? "Administrator enabled" : "Enable administrator";
            Get<Button>("AdminButton").IsEnabled = !admin;
            Label("AdminLabel", (admin ? "Administrator" : "Standard access") + " · v1.1.1");
            ReloadHistory(); Navigate("Status"); UpdateActions();
        }

        public void Navigate(string target)
        {
            page = target;
            foreach (string name in new[] { "Status", "Updates", "Hardware", "History" }) {
                Get<FrameworkElement>(name + "Page").Visibility = name == target ? Visibility.Visible : Visibility.Collapsed;
                var nav = Get<Button>("Nav" + name);
                nav.Background = name == target ? new SolidColorBrush(Color.FromRgb(37, 61, 94)) : Brushes.Transparent;
                nav.Foreground = name == target ? Brushes.White : new SolidColorBrush(Color.FromRgb(174, 187, 208));
            }
            Label("PageEyebrow", target == "Hardware" ? "YOUR MACHINE" : target == "History" ? "SESSION RECORDS" : "PC MAINTENANCE");
            Label("PageTitle", target == "Updates" ? "Keep things running smoothly." : target == "Hardware" ? "The details behind your PC." : target == "History" ? "A record you can return to." : "A clearer view of your PC.");
        }
        void SetBusy(bool value)
        {
            busy = value;
            Get<ProgressBar>("BusyProgress").Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            foreach (string name in new[] { "ScanButton", "RefreshHardwareButton", "DetailsButton" }) Get<Button>(name).IsEnabled = !busy;
            Get<Button>("AdminButton").IsEnabled = !busy && !Program.IsAdministrator();
            Get<DataGrid>("UpdatesGrid").IsEnabled = !busy;
            UpdateActions();
        }
        void UpdateActions()
        {
            Get<Button>("UpdateAllButton").IsEnabled = !busy && scanValid && updates.Any(u => u.CanInstall);
            var selected = UpdateSelection.Selected(updates).Count;
            Get<Button>("UpdateSelectedButton").Content = "Update selected" + (selected > 0 ? " (" + selected + ")" : "");
            Get<Button>("UpdateSelectedButton").IsEnabled = !busy && scanValid && selected > 0;
        }
        async Task RefreshHardware()
        {
            if (busy) return;
            SetBusy(true); Activity("Reading Windows hardware and installed drivers…");
            try {
                inventoryTask = Task.Run(() => HardwareReader.Read());
                inventory = await inventoryTask; RenderHardware(); RenderStatus();
                Activity(inventory.Warnings.Count == 0 ? "Hardware inventory refreshed. Ready to scan for updates." : "Inventory loaded with " + inventory.Warnings.Count + " unavailable queries. See My hardware for details.");
            }
            catch (Exception ex) { Error("Hardware inventory failed", ex); }
            finally { SetBusy(false); }
        }
        async Task Scan()
        {
            if (busy) return;
            SetBusy(true); scanValid = false; RenderStatus(); Activity("Searching Windows Update for compatible drivers. This can take several minutes…");
            try {
                // Refresh device IDs before matching the online offers.
                inventoryTask = Task.Run(() => HardwareReader.Read());
                var scanTask = UpdateService.OnSta(() => UpdateService.Scan());
                await Task.WhenAll(inventoryTask, scanTask);
                inventory = inventoryTask.Result; updates = scanTask.Result;
                VersionPolicy.Assess(inventory, updates);
                foreach (var update in updates) update.PropertyChanged += (s, e) => UpdateActions();
                scanValid = true; lastScan = DateTime.Now; RenderHardware(); RenderUpdates(); RenderStatus();
                Activity(updates.Count == 0 ? "Scan complete. Windows Update currently offers no driver updates for this PC." : "Scan complete. " + UpdateSelection.All(updates).Count + " eligible update(s), " + updates.Count(u => !u.CanInstall) + " lower-version offer(s) skipped.");
                try { SetRestart(await UpdateService.OnSta(() => UpdateService.RestartPending())); } catch { }
            }
            catch (Exception ex) { RenderStatus(); Error("Update scan failed", ex); }
            finally { SetBusy(false); }
        }
        void RenderStatus()
        {
            Label("DeviceCount", inventory == null ? "—" : inventory.Drivers.Count.ToString());
            var eligible = UpdateSelection.All(updates);
            Label("UpdateCount", scanValid ? eligible.Count.ToString() : "—");
            Label("LastScan", lastScan.HasValue ? lastScan.Value.ToString("HH:mm") : "Not yet");
            Label("LastScanDetail", lastScan.HasValue ? lastScan.Value.ToString("dd MMM yyyy") : "Run a scan when you're ready");
            double? score = scanValid ? Coverage.Calculate(inventory, eligible) : null;
            Label("CoverageValue", score.HasValue ? score.Value.ToString("0.#") + "%" : "—");
            Label("CoverageHint", score.HasValue ? "Windows Update · this scan" : scanValid ? "Device matching incomplete" : "Scan to calculate");
            double percent = score ?? 0;
            var path = Get<System.Windows.Shapes.Path>("CoverageArc");
            if (percent <= 0) path.Data = null;
            else if (percent >= 100) path.Data = new EllipseGeometry(new Point(130, 130), 111, 111);
            else {
                double angle = percent * Math.PI * 2 / 100;
                var figure = new PathFigure { StartPoint = new Point(130, 19) };
                figure.Segments.Add(new ArcSegment(new Point(130 + 111 * Math.Sin(angle), 130 - 111 * Math.Cos(angle)), new Size(111, 111), 0, percent > 50, SweepDirection.Clockwise, true));
                var geometry = new PathGeometry(); geometry.Figures.Add(figure); path.Data = geometry;
            }
            Label("StatusHeadline", !scanValid ? "Start with a fresh scan." : eligible.Count == 0 ? "You're caught up here." : eligible.Count + " driver update" + (eligible.Count == 1 ? " is" : "s are") + " available.");
            Label("StatusDescription", !scanValid ? "Find compatible driver updates and see exactly what is installed on this PC." : eligible.Count == 0 ? "No eligible driver updates are currently offered." + (updates.Count > 0 ? " " + updates.Count + " lower-version offer(s) were skipped. See Driver updates for details." : " Check again when you need to.") : "Windows has matched these updates to your hardware. You can update one driver at a time or install them all.");
            if (inventory != null) {
                Label("MachineSummary", inventory.Machine);
                Label("MachineSubtitle", (inventory.Summary ?? "Windows PC") + " · " + inventory.Drivers.Count + " inventoried devices");
            }
        }
        void RenderUpdates()
        {
            Get<DataGrid>("UpdatesGrid").ItemsSource = updates;
            int count = UpdateSelection.All(updates).Count;
            Label("UpdatesHeading", updates.Count == 0 ? "No driver updates offered." : count + " eligible · " + updates.Count(u => !u.CanInstall) + " older offer(s) skipped");
            Get<Button>("UpdateAllButton").Content = "Update all" + (count > 0 ? " (" + count + ")" : "");
            FilterUpdates(); UpdateActions();
        }
        void FilterUpdates()
        {
            string query = Get<TextBox>("UpdateSearch").Text.Trim();
            Get<TextBlock>("UpdateSearchHint").Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var view = CollectionViewSource.GetDefaultView(Get<DataGrid>("UpdatesGrid").ItemsSource);
            if (view != null) view.Filter = item => { var u = (DriverUpdate)item; return Contains(u.Title + " " + u.Model + " " + u.Provider + " " + u.Class, query); };
            bool empty = view == null || view.IsEmpty;
            Get<TextBlock>("UpdatesEmpty").Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            Label("UpdatesEmpty", !scanValid ? "Run a scan to find available driver updates." : updates.Count == 0 ? "No updates are currently offered by Windows Update." : "No updates match your search.");
        }
        static bool Contains(string text, string query) { return text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0; }
        void FilterDrivers()
        {
            var grid = Get<DataGrid>("DriversGrid"); if (grid.ItemsSource == null) return;
            string query = Get<TextBox>("DriverSearch").Text.Trim();
            CollectionViewSource.GetDefaultView(grid.ItemsSource).Filter = item => { var d = (DriverInfo)item; return Contains(d.Name + " " + d.Provider + " " + d.Version + " " + d.Class, query); };
        }
        void RenderHardware()
        {
            var panel = Get<StackPanel>("HardwareCards"); panel.Children.Clear();
            foreach (var section in inventory.Sections) {
                var contents = new StackPanel();
                contents.Children.Add(new TextBlock { Text = section.Title, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 15) });
                foreach (var field in section.Fields) {
                    var grid = new Grid { Margin = new Thickness(0, 5, 0, 5) };
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(195) });
                    grid.ColumnDefinitions.Add(new ColumnDefinition());
                    grid.Children.Add(new TextBlock { Text = field.Key, Foreground = Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
                    var value = new TextBox { Text = field.Value, IsReadOnly = true, BorderThickness = new Thickness(0), Padding = new Thickness(0), Background = Brushes.Transparent, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
                    Grid.SetColumn(value, 1); grid.Children.Add(value); contents.Children.Add(grid);
                }
                panel.Children.Add(new Border { Style = (Style)window.Resources["Card"], Margin = new Thickness(0, 0, 0, 12), Child = contents });
            }
            if (inventory.Warnings.Count > 0) panel.Children.Add(new TextBox { Text = "Unavailable information\r\n" + String.Join("\r\n", inventory.Warnings), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, Foreground = Muted });
            Get<DataGrid>("DriversGrid").ItemsSource = inventory.Drivers; FilterDrivers();
        }
        void ShowDriverDetails()
        {
            var u = Get<DataGrid>("UpdatesGrid").SelectedItem as DriverUpdate;
            if (u == null) { Activity("Select a driver row to view its details and license."); return; }
            var matched = inventory == null ? new List<DriverInfo>() : inventory.Drivers.Where(d => d.HardwareIds.Any(h => String.Equals(h, u.HardwareId, StringComparison.OrdinalIgnoreCase))).ToList();
            string installed = matched.Count == 0 ? "No exact device match in the inventory." : String.Join("\r\n", matched.Select(d => d.Name + " · installed version " + d.Version + " · " + d.Date));
            ShowText("Driver details / license", u.Title + "\r\n\r\nProvider: " + u.Provider + "\r\nClass: " + u.Class + "\r\nReleased: " + u.DateLabel + "\r\nHardware ID: " + u.HardwareId +
                "\r\nMaximum download: " + (u.Bytes / 1048576.0).ToString("0.##") + " MB\r\nUpdate ID: " + u.Id + " (revision " + u.Revision + ")\r\n\r\nINSTALLED DRIVER\r\n" + installed +
                "\r\n\r\n" + (u.SkipReason ?? "Eligible for installation") + "\r\n\r\nDESCRIPTION\r\n" + u.Description + "\r\n\r\nLICENSE TERMS\r\n" + (String.IsNullOrWhiteSpace(u.License) ? "No separate license text supplied by Windows Update." : u.License));
        }
        Window TextWindow(string title, string text, out DockPanel panel)
        {
            var dialog = new Window { Owner = window, Title = title, Width = 760, Height = 610, MinHeight = 400, MinWidth = 560, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = new SolidColorBrush(Color.FromRgb(245, 247, 250)), FontFamily = window.FontFamily };
            panel = new DockPanel { Margin = new Thickness(22) };
            dialog.Content = panel;
            return dialog;
        }
        void ShowText(string title, string text)
        {
            DockPanel panel; var dialog = TextWindow(title, text, out panel);
            var close = new Button { Content = "Close", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(24, 10, 24, 10), Margin = new Thickness(0, 15, 0, 0), IsCancel = true };
            close.Click += (s, e) => dialog.Close(); DockPanel.SetDock(close, Dock.Bottom); panel.Children.Add(close);
            panel.Children.Add(new TextBox { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(15), BorderThickness = new Thickness(0), FontSize = 13 }); dialog.ShowDialog();
        }
        bool ConfirmInstall(IList<DriverUpdate> selected)
        {
            string details = "Install " + selected.Count + " driver update(s)?\r\n\r\nWindows may briefly interrupt the display, audio, or network. Save your work first. A restart may be required; Driver Atlas will never restart your PC automatically.\r\n\r\nReview the following updates and any supplied license terms. Clicking Accept and install accepts those terms.\r\n";
            foreach (var u in selected) details += "\r\n────────────────────────────\r\n" + u.Title + "\r\n" + u.Description + "\r\n\r\n" + (String.IsNullOrWhiteSpace(u.License) ? "No separate license text supplied." : u.License) + "\r\n";
            DockPanel panel; var dialog = TextWindow("Review and confirm installation", details, out panel);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 15, 0, 0) };
            var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(22, 10, 22, 10), Margin = new Thickness(0, 0, 10, 0) };
            var accept = new Button { Content = "Accept and install " + selected.Count, Background = Blue, Foreground = Brushes.White, Padding = new Thickness(22, 10, 22, 10) };
            cancel.Click += (s, e) => dialog.DialogResult = false; accept.Click += (s, e) => dialog.DialogResult = true;
            buttons.Children.Add(cancel); buttons.Children.Add(accept); DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
            panel.Children.Add(new TextBox { Text = details, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(15), BorderThickness = new Thickness(0), FontSize = 13 });
            return dialog.ShowDialog() == true;
        }
        async Task Install(List<DriverUpdate> selected)
        {
            if (busy || !scanValid || selected.Count == 0) return;
            if (!Program.IsAdministrator()) {
                MessageBox.Show(window, "Use Enable administrator in the sidebar, approve the Windows UAC prompt, then scan again to install drivers.", "Administrator access required", MessageBoxButton.OK, MessageBoxImage.Information); return;
            }
            if (!ConfirmInstall(selected)) return;
            installing = true; SetBusy(true); Activity("Preparing installation…");
            try {
                var report = await UpdateService.OnSta(() => UpdateService.Install(selected, history, Post));
                Activity(report.Succeeded + " succeeded · " + report.Failed + " failed · " + report.Remaining + " remaining" + (report.Restart ? " · restart required. Scan again after restarting." : ". Scan again to refresh available updates."));
                SetRestart(report.Restart);
            }
            catch (Exception ex) { Error("Driver installation stopped", ex); }
            finally {
                installing = false; scanValid = false; updates.Clear(); Get<DataGrid>("UpdatesGrid").ItemsSource = null;
                RenderUpdates(); RenderStatus(); Label("UpdatesHeading", "Scan again for current availability."); ReloadHistory(); SetBusy(false);
            }
            try { SetRestart(await UpdateService.OnSta(() => UpdateService.RestartPending())); } catch { }
        }
        void ReloadHistory()
        {
            List<HistoryEntry> rows; lock (history.Entries) rows = history.Entries.ToList();
            Get<DataGrid>("HistoryGrid").ItemsSource = rows;
            Get<TextBlock>("HistoryEmpty").Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        void SetRestart(bool required) { Get<TextBlock>("RestartText").Visibility = required ? Visibility.Visible : Visibility.Collapsed; }
        void Error(string title, Exception ex)
        {
            string message = UpdateService.Explain(ex); Activity(title + ": " + message);
            MessageBox.Show(window, message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        void Elevate()
        {
            if (busy || Program.IsAdministrator()) return;
            try {
                var info = new ProcessStartInfo(AssemblyPath()) { UseShellExecute = true, Verb = "runas", WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory,
                    Arguments = "--updates --wait-for-pid " + Process.GetCurrentProcess().Id + " --data-dir \"" + dataPath.TrimEnd('\\') + "\"" };
                Process.Start(info); window.Close();
            }
            catch (Win32Exception ex) { if (ex.NativeErrorCode == 1223) Activity("Administrator request cancelled. You can still scan and view hardware."); else Error("Could not request administrator access", ex); }
        }
        static string AssemblyPath() { return System.Reflection.Assembly.GetExecutingAssembly().Location; }
        void Launch(string target) { try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch (Exception ex) { Error("Could not open Windows tool", ex); } }
        void ExportHistory()
        {
            var save = new SaveFileDialog { Title = "Export Driver Atlas history", FileName = "DriverAtlas-history.json", Filter = "JSON file (*.json)|*.json" };
            if (save.ShowDialog(window) != true) return;
            try { List<HistoryEntry> entries; lock (history.Entries) entries = history.Entries.ToList(); File.WriteAllText(save.FileName, new JavaScriptSerializer().Serialize(entries)); Activity("History exported to " + save.FileName); }
            catch (Exception ex) { Error("History export failed", ex); }
        }
    }
}
