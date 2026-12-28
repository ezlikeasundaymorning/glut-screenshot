using System;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Glut.Core
{
    /// <summary>Holt vorhandene Bilder in Glut: aus der Zwischenablage oder aus einer Datei. Übernommen werden nur die Bildpunkte, keine Metadaten.</summary>
    public static class ImageImport
    {
        public const long MaxPixels = 64_000_000;
        public static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic" };

        /// <summary>Bild oder kopierte Bilddatei aus der Zwischenablage; null, wenn keines da ist.</summary>
        public static BitmapSource FromClipboard()
        {
            BitmapSource result = null;
            PrivateClipboard.Retry(() => result = Read());
            return result;

            static BitmapSource Read()
            {
                // PNG zuerst: nur dort ist auf die Transparenz Verlass
                if (Clipboard.ContainsData("PNG") && Clipboard.GetData("PNG") is Stream png) using (png) return Decode(png);
                if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } img) { CheckSize(img); return Flat(new FormatConvertedBitmap(img, PixelFormats.Bgr32, null, 0)); }
                if (Clipboard.ContainsFileDropList() && FirstImage(Clipboard.GetFileDropList()) is { } file) return FromFile(file);
                return null;
            }
        }

        internal static string FirstImage(StringCollection files) =>
            files.Cast<string>().FirstOrDefault(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase));

        public static BitmapSource FromFile(string path)
        {
            using var stream = File.OpenRead(path);
            return Decode(stream);
        }

        private static BitmapSource Decode(Stream stream)
        {
            BitmapFrame frame;
            try { frame = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0]; }
            catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException)
            {
                throw new InvalidOperationException(Lang.T("Dieses Bildformat kann Windows nicht lesen, oder die Datei ist beschädigt.", "Windows cannot read this image format, or the file is damaged."), ex);
            }
            CheckSize(frame);
            return Flat(Upright(frame));
        }

        private static void CheckSize(BitmapSource img)
        {
            if ((long)img.PixelWidth * img.PixelHeight > MaxPixels)
                throw new InvalidOperationException(Lang.T($"Das Bild ist zu groß ({img.PixelWidth} × {img.PixelHeight} px). Möglich sind höchstens 64 Megapixel.", $"The image is too large ({img.PixelWidth} × {img.PixelHeight} px). The limit is 64 megapixels."));
        }

        /// <summary>Handyfotos liegen oft gedreht in der Datei; die richtige Lage steht nur in den Metadaten.</summary>
        private static BitmapSource Upright(BitmapFrame frame)
        {
            int orientation = 1;
            try { if (frame.Metadata is BitmapMetadata meta && meta.GetQuery("System.Photo.Orientation") is ushort o) orientation = o; }
            catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException or IOException) { /* Format ohne diese Angabe */ }
            int angle = orientation switch { 3 or 4 => 180, 5 or 8 => 270, 6 or 7 => 90, _ => 0 };
            bool mirrored = orientation is 2 or 4 or 5 or 7;
            if (angle == 0 && !mirrored) return frame;
            var t = new TransformGroup();
            if (mirrored) t.Children.Add(new ScaleTransform(-1, 1));
            t.Children.Add(new RotateTransform(angle));
            return new TransformedBitmap(frame, t);
        }

        /// <summary>Auf Weiß legen: Die Prüfung soll dasselbe sehen wie der Empfänger, und unter durchsichtigen Stellen bleibt nichts versteckt.</summary>
        internal static BitmapSource Flat(BitmapSource src)
        {
            int w = src.PixelWidth, h = src.PixelHeight;
            var px = Img.Pixels(new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0));
            for (int i = 0; i < px.Length; i += 4)
            {
                int a = px[i + 3];
                if (a == 255) continue;
                for (int c = 0; c < 3; c++) px[i + c] = (byte)((px[i + c] * a + 255 * (255 - a) + 127) / 255);
                px[i + 3] = 255;
            }
            var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            bmp.Freeze();
            return bmp;
        }
    }
}
