using System.Numerics;
using System.Text.RegularExpressions;
using Vortice.D3DCompiler;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace World;

internal sealed class Shaders : IDisposable
{
    public readonly ID3D11VertexShader World, Shadow, Screen;
    public readonly ID3D11PixelShader Surface, Sky, Post;
    public readonly ID3D11ComputeShader Field;
    public readonly ID3D11InputLayout Layout;
    private readonly List<IDisposable> resources = [];
    private readonly Dictionary<(string Source, string Entry), ReadOnlyMemory<byte>> binaries = [];

    public Shaders(ID3D11Device device, string folder, Shaders? previous = null)
    {
        T Track<T>(T value) where T : IDisposable
        {
            resources.Add(value);
            return value;
        }
        string Source(string file, int depth = 0)
        {
            if (depth > 12 || Path.GetFileName(file) != file) throw new InvalidDataException($"Invalid HLSL include: {file}");
            var code = File.ReadAllText(Path.Combine(folder, file));
            return Regex.Replace(code, @"(?m)^[ \t]*#include[ \t]+""([\w.-]+)""[ \t]*\r?$", match =>
            {
                var line = code.AsSpan(0, match.Index).Count('\n') + 2;
                var name = match.Groups[1].Value;
                return $"#line 1 \"{name}\"\n{Source(name, depth+1)}\n#line {line} \"{file}\"";
            });
        }
        ReadOnlyMemory<byte> Compile(string file, string entry, string profile)
        {
            var source = Source(file);
            var key = (source, entry);
            if (previous != null && previous.binaries.TryGetValue(key, out var existing))
                return binaries[key] = existing;
            return binaries[key] = Compiler.Compile(source, entry, file, profile, ShaderFlags.OptimizationLevel3);
        }
        try
        {
            var vertex = Compile("World.hlsl", "WorldVS", "vs_5_0");
            World = Track(device.CreateVertexShader(vertex.Span));
            Shadow = Track(device.CreateVertexShader(Compile("World.hlsl", "ShadowVS", "vs_5_0").Span));
            Screen = Track(device.CreateVertexShader(Compile("Screen.hlsl", "ScreenVS", "vs_5_0").Span));
            Surface = Track(device.CreatePixelShader(Compile("World.hlsl", "WorldPS", "ps_5_0").Span));
            Sky = Track(device.CreatePixelShader(Compile("Screen.hlsl", "SkyPS", "ps_5_0").Span));
            Post = Track(device.CreatePixelShader(Compile("Screen.hlsl", "PostPS", "ps_5_0").Span));
            Field = Track(device.CreateComputeShader(Compile("Field.hlsl", "FieldCS", "cs_5_0").Span));
            Layout = Track(device.CreateInputLayout([
                new("POSITION",0,Format.R32G32B32_Float,0,0),
                new("NORMAL",0,Format.R32G32B32_Float,12,0),
                new("COLOR",0,Format.R32G32B32_Float,24,0),
                new("TEXCOORD",0,Format.R32G32_Float,36,0),
                new("INSTANCE",0,Format.R32G32B32A32_Float,0,1,InputClassification.PerInstanceData,1),
                new("INSTANCE",1,Format.R32G32B32A32_Float,16,1,InputClassification.PerInstanceData,1)
            ], vertex.Span));
        }
        catch { Dispose(); throw; }
    }

    public void Dispose()
    {
        foreach (var item in resources) item.Dispose();
    }
}

internal sealed class GroundMap : IDisposable
{
    private readonly record struct Parameters(Vector4 Domain, uint Features, uint Resolution, Vector2 Pad);
    private const uint Size = 512;
    public readonly Vector4 Domain;
    public readonly ID3D11ShaderResourceView View;

    public GroundMap(ID3D11Device device, ID3D11DeviceContext context, Scene scene, Shaders shaders)
    {
        var records = new List<Vector4>();
        var rows = scene.Spec.Site.Rows;
        float left = rows.Min(r => r[1]), right = rows.Max(r => r[2]);
        float far = rows[0][0], near = rows[^1][0];
        foreach (var group in scene.Groups)
        {
            foreach (var reef in group.Reefs)
            {
                records.Add(new(reef[0], reef[1], reef[2], 0));
                records.Add(Vector4.Zero);
                left = Math.Min(left, reef[0] - reef[2]); right = Math.Max(right, reef[0] + reef[2]);
                far = Math.Min(far, reef[1] - reef[2]); near = Math.Max(near, reef[1] + reef[2]);
            }
            foreach (var spot in group.Contacts)
            {
                records.Add(new(spot[0], spot[2], -spot[3], -spot[4]));
                records.Add(new(MathF.Cos(spot[5]), -MathF.Sin(spot[5]), 0, 0));
            }
        }
        Domain = new(left - 10, far - 10, right - left + 20, near - far + 20);
        var parameters = new Parameters(Domain, (uint)records.Count / 2, Size, default);
        if (records.Count == 0) records.AddRange([Vector4.Zero, Vector4.Zero]);
        using var source = device.CreateTexture2D(records.ToArray(), Format.R32G32B32A32_Float, 2,
            (uint)records.Count / 2, 1, 1, BindFlags.ShaderResource);
        using var input = device.CreateShaderResourceView(source);
        using var constants = device.CreateBuffer(new[] { parameters }, BindFlags.ConstantBuffer);
        using var map = device.CreateTexture2D(new Texture2DDescription(Format.R32G32_Float, Size, Size, 1, 1,
            BindFlags.ShaderResource | BindFlags.UnorderedAccess));
        using var output = device.CreateUnorderedAccessView(map);
        context.CSSetShader(shaders.Field);
        context.CSSetConstantBuffer(0, constants);
        context.CSSetShaderResource(0, input);
        context.CSSetUnorderedAccessView(0, output, uint.MaxValue);
        context.Dispatch(Size / 8, Size / 8, 1);
        context.CSSetUnorderedAccessView(0, null, uint.MaxValue);
        context.CSSetShaderResource(0, null);
        context.CSSetShader(null);
        View = device.CreateShaderResourceView(map);
    }

    public void Dispose() => View.Dispose();
}
