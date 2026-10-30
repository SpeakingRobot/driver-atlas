using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

internal static class VerifyBranding
{
    [STAThread]
    public static int Main(string[] args)
    {
        try {
            var assembly = Assembly.LoadFrom(args[0]); Window window;
            using (var xaml = assembly.GetManifestResourceStream("DriverAtlas.MainWindow.xaml")) window = (Window)XamlReader.Load(xaml);
            assembly.GetType("DriverAtlas.Branding").GetMethod("Apply", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { window });
            if (window.Icon == null || ((Image)window.FindName("BrandLogo")).Source == null) throw new Exception("Window or sidebar logo missing.");
            using (var ico = assembly.GetManifestResourceStream("DriverAtlas.Logo.ico")) {
                var decoder = new IconBitmapDecoder(ico, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                if (decoder.Frames.Count != 10) throw new Exception("Expected ten icon sizes.");
                Console.WriteLine("PASS: app XAML and sidebar image load; window icon loads; ICO contains ten sizes.");
            }
            // Read native executable icon resources through the shell, as Explorer does.
            using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(args[0])) {
                if (icon == null) throw new Exception("Native executable icon missing.");
                Console.WriteLine("PASS: Windows shell can read the executable icon (" + icon.Width + "px).");
            }
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
