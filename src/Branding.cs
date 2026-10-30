using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace DriverAtlas
{
    internal static class Branding
    {
        static BitmapImage Resource(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) {
                var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = stream; image.EndInit(); image.Freeze(); return image;
            }
        }
        internal static void Apply(Window window)
        {
            window.Icon = Resource("DriverAtlas.Logo.ico");
            ((Image)window.FindName("BrandLogo")).Source = Resource("DriverAtlas.Logo.png");
        }
    }
}
