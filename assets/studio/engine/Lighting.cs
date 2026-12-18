using System.Numerics;
using System.Runtime.CompilerServices;

namespace World;

[InlineArray(8)]
internal struct LocalLights
{
    private Vector4 first;
}

// Field order and 16-byte alignment match Common.hlsli.
internal struct Frame
{
    public Matrix4x4 ViewProjection, InverseVP, ShadowVP;
    public Vector4 EyeClock, Sun, SunFog, SkyWind, HazeTime, Upper, Lower, Shallows, Deep, Domain, Viewport, Weather, Beacon;
    public LocalLights Lamps;

    public static Frame Create(Scene scene, Camera camera, Vector4 domain, int width, int height, float seconds, int mode)
    {
        var env = scene.Spec.Environment;
        var settings = env.Lighting?.GetValueOrDefault(scene.Time);
        var (direction, tint, energy, sky, haze, upper, lower, time) = scene.Time switch
        {
            "dusk" => (new Vector3(-.88f, .32f, -.31f), "#ffb068", 1.54f, "#6161a6", "#ffb380", "#9f9cca", "#885059", 1),
            "night" => (new Vector3(-.47f, .72f, .45f), "#a3c7ff", .34f, "#081738", "#35507c", "#455481", "#2a213a", 2),
            _ => (env.Sun.V3(), "#ffefd1", 1.18f, env.Sky, "#c2e4f5", "#b4d2f6", "#b69687", 0)
        };
        Vector3 sun = Vector3.Normalize(settings?.Direction?.V3() ?? direction);
        Vector3 up = Math.Abs(sun.Y) > .975f ? Vector3.UnitZ : Vector3.UnitY;
        var center = new Vector3(domain.X + domain.Z/2, scene.Spec.Site.Base + 2.5f, domain.Y + domain.W/2);
        var extent = MathF.Max(12, MathF.Max(domain.Z,domain.W) * 1.09f);
        var lightView = Matrix4x4.CreateLookAt(center + sun * extent, center, up);
        var vp = camera.Projection((float)width / height);
        if (!Matrix4x4.Invert(vp, out var inverse) || !float.IsFinite(sun.Y))
            throw new InvalidDataException("Invalid camera or light direction");
        float fill = settings?.Fill ?? 1;
        var frame = new Frame
        {
            ViewProjection = vp, InverseVP = inverse,
            ShadowVP = lightView * Matrix4x4.CreateOrthographic(extent, extent, .1f, extent * 2.1f),
            EyeClock = new(camera.Eye, seconds), Sun = new(sun, settings?.Energy ?? energy),
            SunFog = new((settings?.Key ?? tint).Linear(), env.Fog), SkyWind = new(sky.Linear(), env.Wind),
            HazeTime = new((settings?.Haze ?? haze).Linear(), time),
            Upper = new((settings?.Upper ?? upper).Linear() * fill, 0),
            Lower = new((settings?.Lower ?? lower).Linear() * fill, 0),
            Shallows = new(env.Shallows.Linear(), 0), Deep = new(env.Offshore.Linear(), 0),
            Domain = domain, Viewport = new(1f/width, 1f/height, mode, env.Exposure),
            Weather = new(env.WaveHeight, env.Clouds, env.Rain, env.Snow)
        };
        int lamp = 0;
        for (int index = 0; index < scene.Groups.Length; index++)
        {
            if (!scene.Active(index)) continue;
            foreach (var source in scene.Groups[index].Lights)
            {
                if (source.Kind == "beacon") frame.Beacon = new(source.At.V3(), 1);
                if (lamp < 8) frame.Lamps[lamp++] = new(source.At.V3(), source.Kind == "beacon" ? 4 : 6.5f);
            }
        }
        return frame;
    }
}
