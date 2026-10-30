using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static class BuildBranding
{
    static byte[] Render(DrawingImage source, int size)
    {
        var visual = new DrawingVisual();
        using (var canvas = visual.RenderOpen()) {
            canvas.PushTransform(new ScaleTransform(size / 256.0, size / 256.0));
            canvas.DrawDrawing(source.Drawing);
            canvas.Pop();
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        using (var output = new MemoryStream()) { png.Save(output); return output.ToArray(); }
    }
    [STAThread]
    public static int Main(string[] args)
    {
        try {
            DrawingImage logo;
            using (var input = File.OpenRead(Path.Combine(args[0], "DriverAtlasLogo.xaml"))) logo = (DrawingImage)XamlReader.Load(input);
            logo.Freeze();
            File.WriteAllBytes(Path.Combine(args[0], "DriverAtlasLogo.png"), Render(logo, 512));
            File.WriteAllBytes(Path.Combine(args[0], "DriverAtlasLogo-preview.png"), Render(logo, 256));
            var sizes = new[] { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };
            var frames = new List<byte[]>(); foreach (int size in sizes) frames.Add(Render(logo, size));
            using (var output = new BinaryWriter(File.Create(Path.Combine(args[0], "DriverAtlas.ico")))) {
                output.Write((ushort)0); output.Write((ushort)1); output.Write((ushort)sizes.Length);
                int offset = 6 + sizes.Length * 16;
                for (int index = 0; index < sizes.Length; index++) {
                    output.Write((byte)(sizes[index] == 256 ? 0 : sizes[index])); output.Write((byte)(sizes[index] == 256 ? 0 : sizes[index]));
                    output.Write((byte)0); output.Write((byte)0); output.Write((ushort)1); output.Write((ushort)32);
                    output.Write(frames[index].Length); output.Write(offset); offset += frames[index].Length;
                }
                foreach (var frame in frames) output.Write(frame);
            }
            Console.WriteLine("Built Driver Atlas logo and ten-resolution Windows icon."); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
