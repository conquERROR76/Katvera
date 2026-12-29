using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Katvera.Core;

namespace Katvera.App.Infrastructure;

/// <summary>App icon with a small Katvera mark in the lower left corner.</summary>
public static class ProfileIcon
{
    private static readonly int[] Sizes = [16, 24, 32, 48, 64, 256];

    /// <summary>Call on the UI thread. Returns the content of an .ico file.</summary>
    public static byte[] Build(CloneProfile profile)
    {
        var images = Sizes.Select(size => Render(profile, size)).ToList();
        using var memory = new MemoryStream();
        using (var writer = new BinaryWriter(memory, System.Text.Encoding.UTF8, true))
        {
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)Sizes.Length);
            var offset = 6 + 16 * Sizes.Length;
            for (var i = 0; i < Sizes.Length; i++)
            {
                writer.Write((byte)Sizes[i]); // 256 becomes 0, as the format wants.
                writer.Write((byte)Sizes[i]);
                writer.Write((short)0);
                writer.Write((short)1);
                writer.Write((short)32);
                writer.Write(images[i].Length);
                writer.Write(offset);
                offset += images[i].Length;
            }

            foreach (var image in images) writer.Write(image);
        }

        return memory.ToArray();
    }

    private static byte[] Render(CloneProfile profile, int size)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen())
        {
            if (Load(profile.ExecutablePath, size) is { } icon) context.DrawImage(icon, new Rect(0, 0, size, size));
            var side = Math.Round(size * 0.42);
            if (Load(Environment.ProcessPath!, (int)side) is { } mark) context.DrawImage(mark, new Rect(0, size - side, side, side));
        }

        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static BitmapSource? Load(string executable, int size)
    {
        var handles = new nint[1];
        if (PrivateExtractIcons(executable, 0, size, size, handles, null, 1, 0) is 0 or uint.MaxValue || handles[0] == 0)
            return ExeIconExtractor.ExtractIcon(executable) as BitmapSource;
        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(handles[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally
        {
            _ = DestroyIcon(handles[0]);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint PrivateExtractIcons(string file, int index, int width, int height, nint[] icons, uint[]? ids, uint count, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);
}
