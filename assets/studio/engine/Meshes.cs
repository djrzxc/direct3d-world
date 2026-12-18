using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
using SharpGLTF.Schema2;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace World;

// Shared with the input layout and the surface constants in World.hlsl.
internal readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector3 Color, Vector2 UV);
internal readonly record struct Instance(Vector4 AnchorScale, Vector4 TintAngle)
{
    public static readonly Instance Identity = new(new(0, 0, 0, 1), new(1, 1, 1, 0));
}
internal enum Surface { Solid, Leaves, Window, Lantern, Grass, Petal, Bird, Water, Ground, Rock, Wood, Metal, Tile, Dirt }

internal sealed class Batch : IDisposable
{
    public readonly int Group;
    public readonly Surface Material;
    public readonly int ObjectId;
    public readonly uint IndexCount, Count;
    public readonly ID3D11ShaderResourceView? Texture;
    private readonly ID3D11Buffer vertices, indices, instances;
    public bool Casts => Material is not (Surface.Water or Surface.Grass or Surface.Petal or Surface.Bird);

    public Batch(ID3D11Device device, int id, int group, Surface material, Vertex[] mesh,
        uint[] elements, Instance[]? copies = null, ReadOnlyMemory<byte>? image = null)
    {
        ObjectId = id;
        Group = group;
        Material = material;
        copies ??= [Instance.Identity];
        IndexCount = (uint)elements.Length;
        Count = (uint)copies.Length;
        if (image.HasValue) Texture = LoadTexture(device, image.Value);
        vertices = device.CreateBuffer(mesh, BindFlags.VertexBuffer);
        indices = device.CreateBuffer(elements, BindFlags.IndexBuffer);
        instances = device.CreateBuffer(copies, BindFlags.VertexBuffer);
    }

    private static ID3D11ShaderResourceView LoadTexture(ID3D11Device device, ReadOnlyMemory<byte> bytes)
    {
        using var content = new MemoryStream(bytes.ToArray());
        using var bitmap = new Bitmap(content);
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var pixels = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var desc = new Texture2DDescription(Format.B8G8R8A8_UNorm_SRgb, (uint)rect.Width, (uint)rect.Height,
                1, 1, BindFlags.ShaderResource);
            using var texture = device.CreateTexture2D(desc, new SubresourceData(pixels.Scan0, (uint)pixels.Stride));
            return device.CreateShaderResourceView(texture);
        }
        finally { bitmap.UnlockBits(pixels); }
    }

    public void Draw(ID3D11DeviceContext context)
    {
        context.IASetVertexBuffer(0, vertices, (uint)Marshal.SizeOf<Vertex>());
        context.IASetVertexBuffer(1, instances, (uint)Marshal.SizeOf<Instance>());
        context.IASetIndexBuffer(indices, Format.R32_UInt, 0);
        context.DrawIndexedInstanced(IndexCount, Count, 0, 0, 0);
    }

    public void Dispose()
    {
        vertices.Dispose();
        indices.Dispose();
        instances.Dispose();
        Texture?.Dispose();
    }
}

internal sealed class Meshes : IDisposable
{
    public readonly List<Batch> Batches = [];
    private readonly ID3D11Device device;
    private readonly Scene scene;
    private readonly Random random;

    public Meshes(ID3D11Device device, Scene scene)
    {
        this.device = device;
        this.scene = scene;
        random = new Random(scene.Spec.Seed);
        try
        {
            for (int i = 0; i < scene.Groups.Length; i++)
            {
                var group = scene.Groups[i];
                var model = ModelRoot.Load(Path.Combine(scene.ModelDirectory, group.Id + ".glb"));
                foreach (var node in model.DefaultScene.VisualChildren) LoadNode(node, i);
            }
            var env = scene.Spec.Environment;
            if (scene.Spec.Detail == "final")
            {
                Meadow(env.Grass, false);
                Meadow(env.Flowers, true);
            }
            if (env.Birds > 0) Flock(env.Birds);
            if (env.Sea) Sea(env.WaterLevel);
        }
        catch { Dispose(); throw; }
    }

    private void LoadNode(Node node, int group)
    {
        foreach (var child in node.VisualChildren) LoadNode(child, group);
        if (node.Mesh == null) return;
        var transform = node.WorldMatrix;
        if (!Matrix4x4.Invert(transform, out var inverse)) throw new InvalidDataException(node.Name);
        var normalTransform = Matrix4x4.Transpose(inverse);
        foreach (var part in node.Mesh.Primitives)
        {
            var positions = part.GetVertexAccessor("POSITION").AsVector3Array();
            var normals = part.GetVertexAccessor("NORMAL").AsVector3Array();
            var colors = part.GetVertexAccessor("COLOR_0").AsColorArray(1f);
            var uv = part.GetVertexAccessor("TEXCOORD_0").AsVector2Array();
            var material = part.Material;
            var channel = material.FindChannel("BaseColor");
            var tint = channel?.Color ?? Vector4.One;
            var vertices = new Vertex[positions.Count];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector4 c = colors[i] * tint;
                vertices[i] = new(Vector3.Transform(positions[i], transform),
                    Vector3.Normalize(Vector3.TransformNormal(normals[i], normalTransform)),
                    new(c.X, c.Y, c.Z), uv[i]);
            }
            var surface = material.Name switch
            {
                "Leaves" => Surface.Leaves,
                "Window" => Surface.Window,
                "Light" => Surface.Lantern,
                "Ground" or "GrassBank" => Surface.Ground,
                "Stone" or "Rock" or "Gravel" => Surface.Rock,
                "Timber" or "Bark" => Surface.Wood,
                "Metal" => Surface.Metal,
                "Tile" => Surface.Tile,
                "Dirt" => Surface.Dirt,
                _ => Surface.Solid
            };
            Batches.Add(new(device, Batches.Count + 1, group, surface, vertices, part.GetIndices().ToArray(),
                image: channel?.Texture?.PrimaryImage.Content.Content));
        }
    }

    private void Meadow(int count, bool flowers)
    {
        if (count < 1) return;
        var rows = scene.Spec.Site.Rows;
        var terrain = scene.Terrain;
        var palette = scene.Spec.Environment.BloomColors.Select(color => color.Linear()).ToArray();
        List<Instance> copies = new(count);
        Vector2 center = default;
        for (int trial = 0; trial < count * 7 && copies.Count < count; trial++)
        {
            if (trial % (flowers ? 16 : 6) == 0)
            {
                float z = float.Lerp(rows[0][0], rows[^1][0], random.NextSingle());
                var (left, right) = terrain.Limits(z);
                center = new(float.Lerp(left, right, random.NextSingle()), z);
            }
            var p = center + 2.4f * (new Vector2(random.NextSingle(), random.NextSingle()) - new Vector2(.5f));
            if (terrain.Blocked(p, .06f, .52f)) continue;
            var gap = terrain.TrailDistance(p);
            if (gap < -.12f || (flowers && gap > 2.6f && random.NextSingle() < .59f)) continue;
            var scale = (.54f + .81f * random.NextSingle()) * Math.Clamp(.49f + gap, .44f, 1.05f);
            var color = flowers ? palette[random.Next(palette.Length)] : new Vector3(.55f + random.NextSingle() * .55f, .9f, .7f);
            color *= .71f + random.NextSingle() * .44f;
            copies.Add(new(new(p.X, terrain.Height(p) - .007f, p.Y, scale), new(color, random.NextSingle() * MathF.Tau)));
        }
        if (copies.Count == 0) return;
        List<Vertex> verts = [];
        var root = new Vector3(.14f, .21f, .03f);
        var leaf = new Vector3(.65f, .82f, .16f);
        void Add(Vector3 p, Vector3 c, float petal = 0) => verts.Add(new(p, Vector3.UnitY, c, new(petal, 0)));
        for (int i = 0; i < (flowers ? 2 : 5); i++)
        {
            var (s, c) = MathF.SinCos(i * 2.4f);
            Vector3 dir = new(c, 0, s), side = new(-s * .038f, 0, c * .038f);
            var foot = dir * (.072f + random.NextSingle() * .16f) - .035f * Vector3.UnitY;
            float h = .17f + .23f * random.NextSingle();
            var joint = foot + .073f * dir + .67f * h * Vector3.UnitY;
            var tip = foot + .16f * dir + h * Vector3.UnitY;
            Add(foot + side, root); Add(foot - side, root); Add(joint, leaf);
            Add(foot - side, root); Add(tip, leaf); Add(joint, leaf);
        }
        if (flowers)
        {
            Vector3 head = new(0, .51f, 0), pollen = new(1, .48f, .026f);
            Add(new(-.014f, 0, 0), root); Add(new(.014f, 0, 0), root); Add(head, leaf);
            Vector3 Edge(float a, float r) => head + r * new Vector3(MathF.Cos(a), .31f - .6f * MathF.Sin(a), MathF.Sin(a));
            for (int i = 0; i < 7; i++)
            {
                var angle = i * MathF.Tau / 7;
                Add(head, Vector3.One, 1); Add(Edge(angle - .39f, .105f), Vector3.One, 1); Add(Edge(angle + .39f, .105f), Vector3.One, 1);
                Add(head + .05f * Vector3.UnitY, pollen); Add(Edge(angle - .46f, .043f), pollen); Add(Edge(angle + .46f, .043f), pollen);
            }
        }
        AddInstances(flowers ? Surface.Petal : Surface.Grass, verts, copies);
    }

    private void AddInstances(Surface kind, List<Vertex> vertices, List<Instance> instances)
    {
        var ids = Enumerable.Range(0, vertices.Count).Select(i => (uint)i).ToArray();
        Batches.Add(new(device, Batches.Count + 1, -1, kind, vertices.ToArray(), ids, instances.ToArray()));
    }

    private void Flock(int count)
    {
        List<Vertex> wings = [];
        foreach (float sign in new[] { -1f, 1f })
        {
            void Point(float x, float y, float z) => wings.Add(new(new(sign * x, y, z), Vector3.UnitY, new(1, .95f, .82f), default));
            Point(0, 0, -.21f); Point(.45f, .16f, .03f); Point(0, 0, .19f);
            Point(0, 0, -.21f); Point(.43f, .14f, -.16f); Point(.45f, .16f, .03f);
            Point(.43f, .14f, -.16f); Point(.87f, .033f, .16f); Point(.45f, .16f, .03f);
        }
        List<Instance> copies = [];
        for (int i = 0; i < count; i++)
        {
            var phase = random.NextSingle() * MathF.Tau;
            var offset = random.NextSingle() * 6.5f;
            copies.Add(new(new(-10, scene.Spec.Site.Base + 5.2f + offset * .73f, -4, 7 + offset), new(1, 1, 1, phase)));
        }
        AddInstances(Surface.Bird, wings, copies);
    }

    private void Sea(float level)
    {
        const int n = 150;
        var mesh = new Vertex[(n + 1) * (n + 1)];
        List<uint> triangles = new(6 * n * n);
        for (int z = 0; z <= n; z++)
        for (int x = 0; x <= n; x++)
        {
            float Spread(int v)
            {
                var t = 2f * v / n - 1;
                return t * (70 + 330 * t * t);
            }
            int rowIndex = z * (n + 1) + x;
            mesh[rowIndex] = new(new(Spread(x), level, Spread(z)), Vector3.UnitY, Vector3.One, default);
            if (x == n || z == n) continue;
            uint a = (uint)rowIndex, b = a + n + 1;
            triangles.AddRange([a, b, b + 1, a, b + 1, a + 1]);
        }
        Batches.Add(new(device, Batches.Count + 1, -1, Surface.Water, mesh, triangles.ToArray()));
    }

    public void Dispose()
    {
        foreach (var batch in Batches) batch.Dispose();
    }
}
