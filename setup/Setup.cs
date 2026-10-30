using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("Driver Atlas Setup")]
[assembly: AssemblyVersion("1.1.1.0")]
[assembly: AssemblyFileVersion("1.1.1.0")]

public static class Setup
{
    [DllImport("msi.dll", CharSet = CharSet.Unicode)] static extern int MsiQueryProductState(string product);
    static readonly string AppPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DriverAtlas", "DriverAtlas.exe");
    // Keep the source package and MSI log together beside Setup. Windows Installer's
    // service could not open the profile-local log in the constrained launch environment
    // (1622); an accessible setup directory works for both client and service.
    static string CachePath { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DriverAtlas-Setup-files"); } }
    static string LogPath { get { return Path.Combine(CachePath, "setup.log"); } }
    static BitmapImage BrandImage(string resource)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)) {
            var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = stream; image.EndInit(); image.Freeze(); return image;
        }
    }
    static int Install()
    {
        if (Process.GetProcessesByName("DriverAtlas").Length > 0) throw new InvalidOperationException("Close Driver Atlas before installing or repairing the app.");
        var cache = CachePath;
        Directory.CreateDirectory(cache);
        string package = Path.Combine(cache, "DriverAtlas-1.1.1.msi");
        using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("DriverAtlas.Setup.msi"))
        using (var target = File.Create(package)) source.CopyTo(target);
        // Per-user MSI installation: no UAC is required to install the app. Driver
        // installation continues to use a separate explicit UAC request in the app.
        bool alreadyInstalled = MsiQueryProductState("{C4D0D3A7-76BD-44C2-9DF5-D85353F5A175}") == 5;
        var arguments = "/i \"" + package + "\" /qn /norestart REINSTALLMODE=vomus " + (alreadyInstalled ? "REINSTALL=ALL " : "") + "/l*v \"" + LogPath + "\"";
        using (var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe"), arguments) { UseShellExecute = false, CreateNoWindow = true })) {
            process.WaitForExit(); return process.ExitCode;
        }
    }
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Contains("--quiet")) {
            try { return Install(); } catch (Exception ex) { Directory.CreateDirectory(Path.GetDirectoryName(LogPath)); File.WriteAllText(LogPath, ex.ToString()); return 1; }
        }
        var app = new Application();
        var window = new Window { Title = "Driver Atlas Setup", Width = 650, Height = 550, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = new SolidColorBrush(Color.FromRgb(245, 247, 250)), FontFamily = new FontFamily("Segoe UI") };
        window.Icon = BrandImage("DriverAtlas.Logo.ico");
        var panel = new StackPanel { Margin = new Thickness(35) }; window.Content = panel;
        var brand = new StackPanel { Orientation = Orientation.Horizontal };
        brand.Children.Add(new Image { Source = BrandImage("DriverAtlas.Logo.png"), Width = 42, Height = 42, Margin = new Thickness(-2, 0, 12, 0) });
        brand.Children.Add(new TextBlock { Text = "DRIVER ATLAS  /  SETUP", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Brushes.RoyalBlue, VerticalAlignment = VerticalAlignment.Center });
        panel.Children.Add(brand);
        var heading = new TextBlock { Text = File.Exists(AppPath) ? "Update or repair Driver Atlas." : "A clearer view of your PC.", FontSize = 27, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 20, 0, 14), Foreground = new SolidColorBrush(Color.FromRgb(23, 35, 56)) }; panel.Children.Add(heading);
        panel.Children.Add(new TextBlock { Text = "Driver updates, hardware details, and a history you can return to. Install for your Windows account with desktop and Start menu shortcuts.", FontSize = 14, TextWrapping = TextWrapping.Wrap, LineHeight = 23, Foreground = Brushes.SlateGray });
        panel.Children.Add(new TextBlock { Text = "INSTALL LOCATION", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = Brushes.SlateGray, Margin = new Thickness(0, 25, 0, 8) });
        panel.Children.Add(new TextBox { Text = Path.GetDirectoryName(AppPath), IsReadOnly = true, Padding = new Thickness(10), FontSize = 12, BorderBrush = Brushes.LightGray });
        var status = new TextBlock { Text = "Version 1.1.1 · Windows 11, 64-bit\nAdministrator access is requested only when you install drivers.", FontSize = 12, Foreground = Brushes.SlateGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 16, 0, 16) }; panel.Children.Add(status);
        var progress = new ProgressBar { Height = 4, IsIndeterminate = true, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 18) }; panel.Children.Add(progress);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", Padding = new Thickness(20, 10, 20, 10), Margin = new Thickness(0, 0, 12, 0), IsCancel = true };
        var install = new Button { Content = "Install Driver Atlas", Padding = new Thickness(20, 10, 20, 10), Background = Brushes.RoyalBlue, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, BorderThickness = new Thickness(0) };
        row.Children.Add(cancel); row.Children.Add(install); panel.Children.Add(row);
        bool installing = false, complete = false;
        cancel.Click += (s, e) => window.Close();
        window.Closing += (s, e) => { if (installing) e.Cancel = true; };
        install.Click += async (s, e) => {
            if (complete) { Process.Start(new ProcessStartInfo(AppPath) { UseShellExecute = true }); window.Close(); return; }
            installing = true; install.IsEnabled = false; cancel.IsEnabled = false; progress.Visibility = Visibility.Visible; status.Text = "Installing Driver Atlas. Please wait…";
            try {
                int result = await Task.Run(() => Install());
                if (result != 0 && result != 3010) throw new InvalidOperationException("Windows Installer returned " + result + ". Details: " + LogPath);
                complete = true; heading.Text = "You're ready to go."; status.Text = "Installed successfully. Find Driver Atlas on your desktop or in Start.\nRemove it any time from Windows Settings > Apps > Installed apps.";
                install.Content = "Open Driver Atlas"; cancel.Content = "Finish";
            }
            catch (Exception ex) { status.Text = ex.Message; }
            finally { installing = false; install.IsEnabled = true; cancel.IsEnabled = true; progress.Visibility = Visibility.Collapsed; }
        };
        return app.Run(window);
    }
}
