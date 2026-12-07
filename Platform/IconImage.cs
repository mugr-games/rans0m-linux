using SkiaSharp;

namespace rans0m
{
    /// <summary>
    /// Reads Windows .ico/.cur files (PNG or 32-bit BMP entries) into Skia bitmaps,
    /// so the original assets can be reused for freedesktop icons and Xcursor themes.
    /// </summary>
    public static class IconImage
    {
        /// <summary>
        /// Decodes the biggest image in an .ico/.cur
        /// </summary>
        public static SKBitmap? DecodeLargest(byte[] data)
        {
            try
            {
                int count = BitConverter.ToUInt16(data, 4);
                SKBitmap? best = null;
                for (int i = 0; i < count; i++)
                {
                    int entry = 6 + i * 16;
                    int size = BitConverter.ToInt32(data, entry + 8);
                    int offset = BitConverter.ToInt32(data, entry + 12);
                    if (offset <= 0 || offset + size > data.Length) continue;

                    SKBitmap? bmp = DecodeEntry(data, offset, size);
                    if (bmp == null) continue;
                    if (best == null || bmp.Width > best.Width) { best?.Dispose(); best = bmp; }
                    else bmp.Dispose();
                }
                return best;
            }
            catch { return null; }
        }

        private static SKBitmap? DecodeEntry(byte[] data, int offset, int size)
        {
            if (data[offset] == 0x89 && data[offset + 1] == (byte)'P')
                return SKBitmap.Decode(new ReadOnlySpan<byte>(data, offset, size));

            // BITMAPINFOHEADER, height is doubled (XOR + AND masks)
            int headerSize = BitConverter.ToInt32(data, offset);
            int width = BitConverter.ToInt32(data, offset + 4);
            int height = BitConverter.ToInt32(data, offset + 8) / 2;
            int bpp = BitConverter.ToInt16(data, offset + 14);
            if (bpp != 32 || width <= 0 || height <= 0) return null;

            SKBitmap bmp = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul));
            int pixels = offset + headerSize;
            int stride = width * 4;
            bool anyAlpha = false;
            for (int i = 3; i < stride * height && pixels + i < data.Length; i += 4)
                if (data[pixels + i] != 0) { anyAlpha = true; break; }

            for (int y = 0; y < height; y++)
            {
                int row = pixels + (height - 1 - y) * stride; // bottom-up
                for (int x = 0; x < width; x++)
                {
                    int p = row + x * 4;
                    byte a = anyAlpha ? data[p + 3] : (byte)255;
                    bmp.SetPixel(x, y, new SKColor(data[p + 2], data[p + 1], data[p], a));
                }
            }
            return bmp;
        }

        public static SKBitmap Resize(SKBitmap src, int size)
        {
            SKBitmap dst = new SKBitmap(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
            using SKCanvas c = new SKCanvas(dst);
            c.Clear(SKColors.Transparent);
            float scale = Math.Min((float)size / src.Width, (float)size / src.Height);
            float w = src.Width * scale, h = src.Height * scale;
            using SKImage img = SKImage.FromBitmap(src);
            c.DrawImage(img, SKRect.Create((size - w) / 2, (size - h) / 2, w, h),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            return dst;
        }

        public static void SavePng(SKBitmap bmp, string path)
        {
            using SKData png = bmp.Encode(SKEncodedImageFormat.Png, 100);
            using FileStream fs = File.Create(path);
            png.SaveTo(fs);
        }
    }
}
