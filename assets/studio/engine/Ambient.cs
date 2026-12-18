using System.Media;

namespace World;

internal sealed class Ambient : IDisposable
{
    private SoundPlayer? player;
    private MemoryStream? stream;

    public void Toggle(string name)
    {
        if (player != null) { Dispose(); return; }
        const int rate = 22050, samples = rate * 18;
        stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, System.Text.Encoding.ASCII, true);
        writer.Write("RIFF"u8); writer.Write(36 + samples * 2); writer.Write("WAVEfmt "u8);
        writer.Write(16); writer.Write((short)1); writer.Write((short)1);
        writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(samples * 2);
        var rng = new Random(97);
        double low = 0, mid = 0;
        for (int i = 0; i < samples; i++)
        {
            double t = i * Math.Tau / samples;
            var noise = rng.NextDouble() * 2 - 1;
            low += .032 * (noise - low);
            mid += .32 * (noise - mid);
            var wave = .5 + .37 * Math.Sin(t * 3) + .13 * Math.Sin(t * 7);
            var sound = name == "surf" ? low * .47 + mid * wave * wave * .18 : low * (.31 + .24 * wave);
            var fade = Math.Clamp(Math.Min(i, samples - i) / 2205d, 0, 1);
            writer.Write((short)(sound * fade * 22000));
        }
        stream.Position = 0;
        player = new SoundPlayer(stream);
        player.PlayLooping();
    }

    public void Dispose()
    {
        player?.Stop();
        player?.Dispose();
        stream?.Dispose();
        player = null;
        stream = null;
    }
}
