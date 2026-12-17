using System.Buffers;
using System.Runtime.InteropServices;

namespace Liangtu;

// Restore pixels from the unmarked base image, including their original alpha.
public sealed class RasterEraser
{
    readonly FormatConvertedBitmap baseline;
    public WriteableBitmap Image { get; }

    public RasterEraser(BitmapSource current, BitmapSource clean)
    {
        if (clean.PixelWidth != current.PixelWidth || clean.PixelHeight != current.PixelHeight)
            throw new ArgumentException("Base image size mismatch");
        Image = new WriteableBitmap(new FormatConvertedBitmap(current, PixelFormats.Pbgra32, null, 0));
        baseline = new FormatConvertedBitmap(clean, PixelFormats.Pbgra32, null, 0);
    }

    public void Erase(Point from, Point to, double radius)
    {
        var delta = to - from;
        var steps = Math.Max(1, (int)Math.Ceiling(delta.Length / Math.Max(1, radius / 2)));
        Point Sample(int n) => new(from.X + delta.X * n / steps, from.Y + delta.Y * n / steps);
        // Bound temporary storage even for a single diagonal across a large image.
        int batch = Math.Max(1, (int)(256 / Math.Max(1, delta.Length / steps)));
        int width = Image.PixelWidth, height = Image.PixelHeight;
        Image.Lock();
        try {
            for (int first = 0; first <= steps; first += batch) {
                int last = Math.Min(steps, first + batch - 1);
                var a = Sample(first); var b = Sample(last);
                int left = Math.Max(0, (int)Math.Ceiling(Math.Min(a.X, b.X) - radius));
                int top = Math.Max(0, (int)Math.Ceiling(Math.Min(a.Y, b.Y) - radius));
                int right = Math.Min(width - 1, (int)Math.Floor(Math.Max(a.X, b.X) + radius));
                int bottom = Math.Min(height - 1, (int)Math.Floor(Math.Max(a.Y, b.Y) + radius));
                if (left > right || top > bottom) continue;
                var dirty = new Int32Rect(left, top, right - left + 1, bottom - top + 1);
                int stride = dirty.Width * 4;
                var pixels = ArrayPool<byte>.Shared.Rent(stride * dirty.Height);
                try {
                    baseline.CopyPixels(dirty, pixels, stride, 0);
                    for (int n = first; n <= last; n++) {
                        var p = Sample(n);
                        int y0 = Math.Max(top, (int)Math.Ceiling(p.Y - radius));
                        int y1 = Math.Min(bottom, (int)Math.Floor(p.Y + radius));
                        for (int y = y0; y <= y1; y++) {
                            double dx = Math.Sqrt(Math.Max(0, radius * radius - (y - p.Y) * (y - p.Y)));
                            int x0 = Math.Max(left, (int)Math.Ceiling(p.X - dx));
                            int x1 = Math.Min(right, (int)Math.Floor(p.X + dx));
                            if (x0 > x1) continue;
                            Marshal.Copy(pixels, (y - top) * stride + (x0 - left) * 4,
                                Image.BackBuffer + y * Image.BackBufferStride + x0 * 4, (x1 - x0 + 1) * 4);
                        }
                    }
                    Image.AddDirtyRect(dirty);
                } finally { ArrayPool<byte>.Shared.Return(pixels); }
            }
        } finally { Image.Unlock(); }
    }
}
