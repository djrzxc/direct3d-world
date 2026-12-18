using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace World;

internal sealed class ImageMetrics
{
    private readonly byte[] pixels;
    private readonly int width, height;
    public double Mean { get; }
    public double Deviation { get; }
    public double ClippedPercent { get; }
    public double[][] Grid { get; }

    public ImageMetrics(Bitmap bitmap)
    {
        width = bitmap.Width;
        height = bitmap.Height;
        int count = width * height;
        pixels = new byte[count * 4];
        var bits = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
                Marshal.Copy(bits.Scan0 + y * bits.Stride, pixels, y * width * 4, width * 4);
        }
        finally { bitmap.UnlockBits(bits); }
        Grid = Enumerable.Range(0, 9).Select(_ => new double[3]).ToArray();
        int[] counts = new int[9];
        double sum = 0, square = 0;
        int clipped = 0;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int index = (y * width + x) * 4;
            int b = pixels[index], g = pixels[index+1], r = pixels[index+2];
            double luma = .2126 * r + .7152 * g + .0722 * b;
            sum += luma;
            square += luma * luma;
            if (luma < 2 || luma > 253) clipped++;
            int cell = (y * 3 / height) * 3 + x * 3 / width;
            counts[cell]++;
            Grid[cell][0] += r;
            Grid[cell][1] += g;
            Grid[cell][2] += b;
        }
        for (int cell = 0; cell < 9; cell++)
        for (int channel = 0; channel < 3; channel++)
            Grid[cell][channel] = Math.Round(Grid[cell][channel] / Math.Max(1, counts[cell]), 1);
        double average = sum / count;
        Mean = Math.Round(average, 2);
        Deviation = Math.Round(Math.Sqrt(Math.Max(0, square / count - average * average)), 2);
        ClippedPercent = Math.Round(100d * clipped / count, 3);
    }

    public double? ChangedPercent(ImageMetrics other, int threshold = 42)
    {
        if (other.width != width || other.height != height) return null;
        int changed = 0;
        var old = other.pixels;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int d = Math.Abs(old[i] - pixels[i]) + Math.Abs(old[i+1] - pixels[i+1]) + Math.Abs(old[i+2] - pixels[i+2]);
            if (d > threshold) changed++;
        }
        return Math.Round(100d * changed / (width * height), 4);
    }

    public double[] Differences(ImageMetrics other) => Grid.Zip(other.Grid,
        (a,b) => Math.Round(a.Zip(b, (x,y) => Math.Abs(x-y)).Average(), 2)).ToArray();
}
