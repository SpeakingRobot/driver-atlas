using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Markup;

[assembly: AssemblyTitle("Driver Atlas")]
[assembly: AssemblyProduct("Driver Atlas")]
[assembly: AssemblyVersion("1.1.1.0")]
[assembly: AssemblyFileVersion("1.1.1.0")]

namespace DriverAtlas
{
    public static class Program
    {
        public static bool IsAdministrator()
        {
            using (var identity = WindowsIdentity.GetCurrent()) return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        static string Argument(string[] args, string flag)
        {
            int index = Array.IndexOf(args, flag); return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Contains("--self-test")) return SelfTests.Run(Argument(args, "--output"));
            if (args.Contains("--diagnostics"))
            {
                try {
                    string output = Argument(args, "--output");
                    if (String.IsNullOrWhiteSpace(output)) return 2;
                    var inventory = HardwareReader.Read();
                    object updates = null; string scanError = null; bool? restart = null; string restartError = null;
                    try { if (args.Contains("--scan")) { var offers = UpdateService.Scan(); VersionPolicy.Assess(inventory, offers); updates = offers; } } catch (Exception ex) { scanError = UpdateService.Explain(ex); }
                    try { restart = UpdateService.RestartPending(); } catch (Exception ex) { restartError = UpdateService.Explain(ex); }
                    var json = new JavaScriptSerializer { MaxJsonLength = 16777216 };
                    File.WriteAllText(Path.GetFullPath(output), json.Serialize(new { Inventory = inventory, Updates = updates, ScanError = scanError, RestartPending = restart, RestartError = restartError, Administrator = IsAdministrator() }));
                    return scanError == null && inventory.Drivers.Count > 0 ? 0 : 1;
                }
                catch (Exception ex) {
                    var output = Argument(args, "--output");
                    if (output != null) File.WriteAllText(output, new JavaScriptSerializer().Serialize(new { Error = UpdateService.Explain(ex) }));
                    return 1;
                }
            }
            int oldPid;
            if (Int32.TryParse(Argument(args, "--wait-for-pid"), out oldPid)) {
                try { if (!Process.GetProcessById(oldPid).WaitForExit(30000)) return 3; } catch (ArgumentException) { }
            }
            string sid; using (var identity = WindowsIdentity.GetCurrent()) sid = identity.User.Value;
            bool created;
            using (var mutex = new Mutex(true, "Local\\DriverAtlas-" + sid, out created))
            {
                if (!created) { MessageBox.Show("Driver Atlas is already open for this Windows user.", "Driver Atlas"); return 0; }
                try {
                    var app = new Application();
                    app.DispatcherUnhandledException += (s, e) => {
                        MessageBox.Show(UpdateService.Explain(e.Exception), "Driver Atlas", MessageBoxButton.OK, MessageBoxImage.Error); e.Handled = true;
                    };
                    Window window;
                    using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DriverAtlas.MainWindow.xaml")) window = (Window)XamlReader.Load(stream);
                    Branding.Apply(window);
                    window.Width = Math.Min(window.Width, SystemParameters.WorkArea.Width - 24);
                    window.Height = Math.Min(window.Height, SystemParameters.WorkArea.Height - 24);
                    string data = Argument(args, "--data-dir") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DriverAtlas");
                    var controller = new MainController(window, data);
                    if (args.Contains("--updates")) controller.Navigate("Updates");
                    app.Run(window);
                    GC.KeepAlive(controller);
                    return 0;
                }
                catch (Exception ex) { MessageBox.Show(UpdateService.Explain(ex), "Driver Atlas could not start", MessageBoxButton.OK, MessageBoxImage.Error); return 1; }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }
}
