using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace World;

internal sealed record View(string Id, float[] Eye, float[] Target, float Fov, string Time,
    Marker[]? Markers = null, int MaxNearHits = 6);
internal sealed record Marker(string Id, float[] At, float[] Rect);
internal sealed record Spawn(float[] At, float[] Look, float[][]? Route = null, string? Interact = null);
internal sealed record Site(float Base, float Relief, float[][] Rows, float[][] Pads);
internal sealed record Module(string Id, string Kind);
internal sealed record Obstacle(float[] At, float[] Size, float Yaw);
internal sealed record Lamp(float[] At, string Kind, float[] Switch);
internal sealed record Trail(float Width, float[][] Points);
internal sealed record Metadata(string Id, Obstacle[] Colliders, Lamp[] Lights, float[][] Contacts,
    float[][] Reefs, Trail[]? Paths, [property: JsonPropertyName("float")] float[]? Pivot);
internal sealed record Quality(int Width, int Height, int Frames, int DrawCalls, int Triangles,
    double LoadMs, double P95ms, float MinMotionPercent = 0.01f);
internal sealed record Lighting(string? Key, float? Energy, string? Upper, string? Lower,
    float? Fill, string? Haze, float[]? Direction);
internal sealed record Atmosphere(bool Sea, float WaterLevel, string Sky, float[] Sun, float Fog,
    float Wind, int Birds, int Grass, int Flowers, string[] BloomColors, string Sound,
    string Shallows = "#27b5b6", string Offshore = "#1463a2", Dictionary<string, Lighting>? Lighting = null,
    float WaveHeight = 1, float Exposure = 1, float Clouds = 0.5f, float Rain = 0, float Snow = 0);
internal sealed record Spec(string Title, int Seed, string Detail, Site Site, Module[] Modules,
    Atmosphere Environment, Spawn Spawn, View[] Cameras, Quality Quality, string[] References);

internal static class Values
{
    public static Vector3 V3(this float[] p) => new(p[0], p[1], p[2]);
    public static Vector2 XZ(this float[] p) => new(p[0], p[1]);
    public static Vector3 Linear(this string hex)
    {
        if (hex.Length != 7 || hex[0] != '#') throw new FormatException($"Expected #RRGGBB: {hex}");
        var rgb = Convert.FromHexString(hex[1..]);
        static float Channel(byte n) => n <= 10 ? n / 3294.6f : MathF.Pow((n / 255f + .055f) / 1.055f, 2.4f);
        return new(Channel(rgb[0]), Channel(rgb[1]), Channel(rgb[2]));
    }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static T Read<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json)
        ?? throw new InvalidDataException(path);
}

internal sealed class Scene
{
    public readonly Spec Spec;
    public readonly string ModelDirectory;
    public readonly Metadata[] Groups;
    public readonly Terrain Terrain;
    private readonly HashSet<int> toggled = [];
    public string Time { get; private set; } = "day";

    public Scene(string root, bool live)
    {
        Spec = Values.Read<Spec>(Path.Combine(root, "scene.json"));
        ModelDirectory = Path.Combine(live ? Path.Combine(root, ".world") : root, "models");
        Groups = Spec.Modules.Select(module =>
        {
            CheckId(module.Id);
            var meta = Values.Read<Metadata>(Path.Combine(ModelDirectory, module.Id + ".json"));
            if (meta.Id != module.Id) throw new InvalidDataException($"Model ID mismatch: {module.Id}");
            return meta;
        }).ToArray();
        foreach (var camera in Spec.Cameras) CheckId(camera.Id);
        if (Spec.Cameras.Length == 0 || Groups.Length == 0) throw new InvalidDataException("Empty scene");
        Terrain = new Terrain(Spec.Site, Groups);
        if (Terrain.Blocked(Spec.Spawn.At.XZ())) throw new InvalidDataException("spawn.at is blocked");
        ValidateVisuals();
        SetTime(Spec.Cameras[0].Time);
    }

    private void ValidateVisuals()
    {
        var env = Spec.Environment;
        if (env.Sun.Length != 3 || env.Sun[1] <= 0 || env.Exposure <= 0 || env.Fog < 0 ||
            env.Grass < 0 || env.Flowers < 0 || env.Birds < 0 || (env.Flowers > 0 && env.BloomColors.Length == 0))
            throw new InvalidDataException("Invalid environment settings");
        foreach (string color in new[] { env.Sky, env.Shallows, env.Offshore }.Concat(env.BloomColors))
            color.Linear();
        if (env.Lighting != null)
        foreach (var light in env.Lighting.Values)
        {
            foreach (var color in new[] { light.Upper, light.Lower, light.Key, light.Haze }) color?.Linear();
            if (light.Direction is { } direction && (direction.Length != 3 || direction[1] <= 0))
                throw new InvalidDataException("Expected a light direction above the horizon");
        }
        foreach (var view in Spec.Cameras)
            if (view.Fov is < 8 or > 110 || view.Eye.V3() == view.Target.V3() || view.Time is not ("day" or "dusk" or "night"))
                throw new InvalidDataException($"Invalid camera {view.Id}");
    }

    private static void CheckId(string id)
    {
        if (!Regex.IsMatch(id, @"\A[a-z][a-z0-9_-]{0,55}\z")) throw new InvalidDataException($"Invalid ID: {id}");
    }

    public void SetTime(string time)
    {
        Time = time;
        toggled.Clear();
    }

    public void CycleTime() => SetTime(Time switch { "day" => "dusk", "dusk" => "night", _ => "day" });
    public bool Active(int group) => (Time != "day") ^ toggled.Contains(group);

    public int Interact(Vector3 eye)
    {
        var nearest = -1;
        float range = 2.7f * 2.7f;
        for (int index = 0; index < Groups.Length; index++)
        foreach (var light in Groups[index].Lights)
        {
            var d = Vector3.DistanceSquared(light.Switch.V3(), eye);
            if (d > range) continue;
            range = d;
            nearest = index;
        }
        if (nearest >= 0 && !toggled.Add(nearest)) toggled.Remove(nearest);
        return nearest;
    }
}

internal sealed class Terrain
{
    private readonly Site site;
    private readonly (Vector3 Center, Vector3 Half, float Sin, float Cos)[] obstacles;
    private readonly (Vector2 Start, Vector2 Delta, float InvLength2, float Radius)[] paths;

    public Terrain(Site site, Metadata[] groups)
    {
        this.site = site;
        obstacles = groups.SelectMany(g => g.Colliders)
            .Select(b => (b.At.V3(), b.Size.V3() / 2, MathF.Sin(b.Yaw), MathF.Cos(b.Yaw))).ToArray();
        paths = groups.SelectMany(g => g.Paths ?? []).SelectMany(p =>
            p.Points.Zip(p.Points.Skip(1), (a, b) =>
            {
                var delta = b.XZ() - a.XZ();
                return (a.XZ(), delta, 1 / Math.Max(1e-8f, delta.LengthSquared()), p.Width / 2);
            })).ToArray();
    }

    public (float Left, float Right) Limits(float z)
    {
        for (int i = 1; i < site.Rows.Length; i++)
        {
            var a = site.Rows[i - 1];
            var b = site.Rows[i];
            if (z < a[0] || z > b[0]) continue;
            var t = (z - a[0]) / (b[0] - a[0]);
            return (float.Lerp(a[1], b[1], t), float.Lerp(a[2], b[2], t));
        }
        return (float.PositiveInfinity, float.NegativeInfinity);
    }

    // Keep the ground function in model/siteplan.py in sync with walkable geometry.
    public float Height(Vector2 p)
    {
        float x = p.X, z = p.Y;
        float wave = .6f * MathF.Sin(.46f * x + .21f * z) + .34f * MathF.Cos(.67f * z - .12f * x)
            + .14f * MathF.Sin(x * 1.1f + z);
        foreach (var pad in site.Pads)
            wave *= Math.Clamp((Vector2.Distance(p, pad.XZ()) - pad[2]) / 1.6f, 0, 1);
        return site.Base + site.Relief * wave;
    }

    public float TrailDistance(Vector2 p)
    {
        var nearest = float.PositiveInfinity;
        foreach (var (start, delta, invLength2, radius) in paths)
        {
            var rel = p - start;
            var t = Math.Clamp(Vector2.Dot(rel, delta) * invLength2, 0, 1);
            nearest = Math.Min(nearest, (rel - delta * t).Length() - radius);
        }
        return nearest;
    }

    public bool Blocked(Vector2 p, float radius = .29f, float height = 1.78f)
    {
        for (int edge = -1; edge <= 1; edge++)
        {
            var (left, right) = Limits(p.Y + radius * edge);
            if (p.X < left + radius || p.X > right - radius) return true;
        }
        var y = Height(p);
        foreach (var (center, half, sin, cos) in obstacles)
        {
            if (center.Y - half.Y >= y + height || center.Y + half.Y <= y + .08f) continue;
            float dx = p.X - center.X, dz = p.Y - center.Z;
            float u = Math.Max(0, Math.Abs(cos * dx - sin * dz) - half.X);
            float v = Math.Max(0, Math.Abs(sin * dx + cos * dz) - half.Z);
            if (u * u + v * v < radius * radius) return true;
        }
        return false;
    }

    public Vector3 Eye(Vector2 position) => new(position.X, Height(position) + 1.64f, position.Y);

    public Vector3 Slide(Vector3 origin, Vector2 delta)
    {
        var position = new Vector2(origin.X, origin.Z);
        var steps = Math.Max(1, (int)Math.Ceiling(delta.Length() / .14f));
        delta /= steps;
        for (int step = 0; step < steps; step++)
        {
            if (!Blocked(new(position.X + delta.X, position.Y))) position.X += delta.X;
            if (!Blocked(new(position.X, position.Y + delta.Y))) position.Y += delta.Y;
        }
        return Eye(position);
    }
}

internal sealed class Camera(Scene scene)
{
    public Vector3 Eye { get; private set; }
    public int Index { get; private set; }
    public bool Walking { get; private set; }
    public float Fov { get; private set; }
    private float yaw, pitch;
    public Vector3 Forward => new(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), -MathF.Cos(yaw) * MathF.Cos(pitch));

    public Matrix4x4 Projection(float aspect) => Matrix4x4.CreateLookAt(Eye, Eye + Forward, Vector3.UnitY)
        * Matrix4x4.CreatePerspectiveFieldOfView(Fov * MathF.PI / 180, aspect, .06f, 500);

    public void Select(int index)
    {
        var cameras = scene.Spec.Cameras;
        Index = index % cameras.Length;
        var view = cameras[Index];
        Walking = false;
        Eye = view.Eye.V3();
        Fov = view.Fov;
        var forward = Vector3.Normalize(view.Target.V3() - Eye);
        yaw = MathF.Atan2(forward.X, -forward.Z);
        pitch = MathF.Asin(Math.Clamp(forward.Y, -.999999f, .999999f));
        scene.SetTime(view.Time);
    }

    public void Enter()
    {
        var spawn = scene.Spec.Spawn;
        var direction = spawn.Look.XZ() - spawn.At.XZ();
        Eye = scene.Terrain.Eye(spawn.At.XZ());
        yaw = MathF.Atan2(direction.X, -direction.Y);
        pitch = 0;
        Fov = 64;
        Walking = true;
    }

    public void Resume(Camera prior, string time)
    {
        if (!prior.Walking || scene.Terrain.Blocked(new(prior.Eye.X, prior.Eye.Z))) return;
        Walking = true;
        Eye = scene.Terrain.Eye(new(prior.Eye.X, prior.Eye.Z));
        yaw = prior.yaw;
        pitch = prior.pitch;
        Fov = prior.Fov;
        scene.SetTime(time);
    }

    public void Turn(float dx, float dy)
    {
        yaw += dx;
        pitch = Math.Clamp(pitch - dy, -1.49f, 1.49f);
    }

    public void Move(float right, float forward, float distance)
    {
        if (right == 0 && forward == 0) return;
        if (!Walking) Enter();
        var (sin, cos) = MathF.SinCos(yaw);
        var heading = new Vector2(right * cos + forward * sin, right * sin - forward * cos);
        Eye = scene.Terrain.Slide(Eye, Vector2.Normalize(heading) * distance);
    }
}
