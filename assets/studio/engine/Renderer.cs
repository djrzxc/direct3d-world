using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using static Vortice.Direct3D11.D3D11;

namespace World;

internal sealed class Renderer : IDisposable
{
    private readonly record struct DrawData(Vector4 Material, Vector4 Pivot);
    private const uint ShadowSize = 2048;
    public readonly ID3D11Device Device;
    public readonly ID3D11DeviceContext Context;
    public readonly string Adapter;
    public readonly string Driver;
    public readonly string Level;
    public Scene Scene { get; private set; }
    public Camera Camera { get; private set; }
    public Meshes Meshes { get; private set; }
    private readonly DepthMap shadow;
    private readonly ID3D11Buffer frameBuffer, drawBuffer;
    private readonly ID3D11RasterizerState rasterizer;
    private readonly ID3D11DepthStencilState testDepth, ignoreDepth;
    private readonly ID3D11SamplerState linear, compare, wrap;
    private readonly string shaderFolder;
    private GroundMap field;
    private Shaders shaders;
    public Targets Targets { get; private set; }
    public int Calls { get; private set; }
    public int Triangles { get; private set; }

    public Renderer(string root, bool live, bool warp, int? width = null, int? height = null)
    {
        Scene = new Scene(root, live);
        Camera = new(Scene);
        Camera.Select(0);
        var flags = DeviceCreationFlags.BgraSupport;
        var type = warp ? DriverType.Warp : DriverType.Hardware;
        var result = D3D11CreateDevice(null, type, flags, [FeatureLevel.Level_11_0],
            out var device, out var feature, out var context);
        if (result.Failure && !warp)
        {
            type = DriverType.Warp;
            result = D3D11CreateDevice(null, type, flags, [FeatureLevel.Level_11_0], out device, out feature, out context);
        }
        result.CheckError();
        Driver = type.ToString();
        Level = feature.ToString();
        Device = device!;
        Context = context!;
        try
        {
            using var dxgi = Device.QueryInterface<IDXGIDevice>();
            using var adapter = dxgi.GetAdapter();
            Adapter = adapter.Description.Description;
            shaderFolder = Path.Combine(root, "shaders");
            shaders = new Shaders(Device, shaderFolder);
            Meshes = new Meshes(Device, Scene);
            field = new GroundMap(Device, Context, Scene, shaders);
            shadow = new DepthMap(Device, ShadowSize, ShadowSize);
            Targets = new Targets(Device, width ?? Scene.Spec.Quality.Width, height ?? Scene.Spec.Quality.Height);
            frameBuffer = Device.CreateBuffer((uint)Marshal.SizeOf<Frame>(), BindFlags.ConstantBuffer);
            drawBuffer = Device.CreateBuffer((uint)Marshal.SizeOf<DrawData>(), BindFlags.ConstantBuffer);
            rasterizer = Device.CreateRasterizerState(RasterizerDescription.CullNone);
            testDepth = Device.CreateDepthStencilState(DepthStencilDescription.Default);
            ignoreDepth = Device.CreateDepthStencilState(DepthStencilDescription.None);
            linear = Device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Clamp));
            wrap = Device.CreateSamplerState(new SamplerDescription(Filter.MinMagMipLinear, TextureAddressMode.Wrap));
            compare = Device.CreateSamplerState(new SamplerDescription(Filter.ComparisonMinMagLinearMipPoint,
                TextureAddressMode.Clamp, 0, 1, ComparisonFunction.LessEqual));
        }
        catch { Dispose(); throw; }
    }

    public double? VideoMiB()
    {
        using var dxgi = Device.QueryInterface<IDXGIDevice>();
        using var adapter = dxgi.GetAdapter();
        using var monitor = adapter.QueryInterfaceOrNull<IDXGIAdapter3>();
        if (monitor == null || Driver != "Hardware") return null;
        var info = monitor.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local);
        return Math.Round(info.CurrentUsage / 1048576d, 2);
    }

    public void ReloadShaders()
    {
        var replacement = new Shaders(Device, shaderFolder, shaders);
        GroundMap updated;
        try { updated = new GroundMap(Device, Context, Scene, replacement); }
        catch { replacement.Dispose(); throw; }
        field.Dispose();
        shaders.Dispose();
        field = updated;
        shaders = replacement;
    }

    public void ReloadScene(string root, bool modelsChanged)
    {
        var scene = new Scene(root, true);
        var camera = new Camera(scene);
        camera.Select(Camera.Index);
        camera.Resume(Camera, Scene.Time);
        var env = scene.Spec.Environment;
        var old = Scene.Spec.Environment;
        if (modelsChanged || env.Grass != old.Grass || env.Flowers != old.Flowers || env.Birds != old.Birds ||
            env.WaterLevel != old.WaterLevel || env.Sea != old.Sea || !env.BloomColors.SequenceEqual(old.BloomColors))
        {
            var meshes = new Meshes(Device, scene);
            GroundMap map;
            try { map = new GroundMap(Device, Context, scene, shaders); }
            catch { meshes.Dispose(); throw; }
            field.Dispose();
            Meshes.Dispose();
            field = map;
            Meshes = meshes;
        }
        Scene = scene;
        Camera = camera;
    }

    public void Resize(int w, int h)
    {
        if (w == Targets.Width && h == Targets.Height) return;
        var next = new Targets(Device, w, h);
        Targets.Dispose();
        Targets = next;
    }

    private void DrawGeometry(bool shadows)
    {
        Context.IASetInputLayout(shaders.Layout);
        Context.OMSetDepthStencilState(testDepth);
        Context.VSSetShader(shadows ? shaders.Shadow : shaders.World);
        Context.PSSetShader(shadows ? null : shaders.Surface);
        foreach (var mesh in Meshes.Batches)
        {
            if (shadows && !mesh.Casts) continue;
            var pivot = mesh.Group >= 0 ? Scene.Groups[mesh.Group].Pivot : null;
            var data = new DrawData(new((float)mesh.Material, mesh.Group >= 0 && Scene.Active(mesh.Group) ? 1 : 0,
                mesh.Texture != null ? 1 : 0, mesh.ObjectId), pivot != null ? new(pivot.V3(), 1) : default);
            Context.UpdateSubresource(data, drawBuffer);
            if (!shadows && mesh.Texture != null) Context.PSSetShaderResource(2, mesh.Texture);
            mesh.Draw(Context);
            Calls++;
            Triangles += (int)(mesh.IndexCount / 3 * mesh.Count);
        }
    }

    private void FullScreen(ID3D11PixelShader shader)
    {
        Context.IASetInputLayout(null);
        Context.OMSetDepthStencilState(ignoreDepth);
        Context.VSSetShader(shaders.Screen);
        Context.PSSetShader(shader);
        Context.Draw(3, 0);
        Calls++;
        Triangles++;
    }

    public void Draw(float time, int mode = 0, GpuTimer? timer = null)
    {
        Calls = Triangles = 0;
        var frame = Frame.Create(Scene, Camera, field.Domain, Targets.Width, Targets.Height, time, mode);
        timer?.Start();
        Context.UpdateSubresource(frame, frameBuffer);
        Context.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        Context.RSSetState(rasterizer);
        Context.VSSetConstantBuffer(0, frameBuffer);
        Context.PSSetConstantBuffer(0, frameBuffer);
        Context.VSSetConstantBuffer(1, drawBuffer);
        Context.PSSetConstantBuffer(1, drawBuffer);
        Context.PSSetSampler(0, linear);
        Context.PSSetSampler(1, compare);
        Context.PSSetSampler(2, wrap);
        Context.OMSetRenderTargets(Array.Empty<ID3D11RenderTargetView>(), shadow.Target);
        Context.ClearDepthStencilView(shadow.Target, DepthStencilClearFlags.Depth, 1, 0);
        Context.RSSetViewport(0, 0, ShadowSize, ShadowSize);
        DrawGeometry(true);
        timer?.Mark(1);
        Context.RSSetViewport(0, 0, Targets.Width, Targets.Height);
        Context.OMSetRenderTargets(Targets.Color, Targets.Depth.Target);
        Context.ClearDepthStencilView(Targets.Depth.Target, DepthStencilClearFlags.Depth, 1, 0);
        Context.PSSetShaderResource(0, shadow.View);
        Context.PSSetShaderResource(1, field.View);
        FullScreen(shaders.Sky);
        DrawGeometry(false);
        timer?.Mark(2);
        Context.OMSetRenderTargets(Targets.Final, null);
        Context.PSSetShaderResource(3, Targets.ColorView);
        Context.PSSetShaderResource(4, Targets.Depth.View);
        FullScreen(shaders.Post);
        Context.OMSetRenderTargets(Array.Empty<ID3D11RenderTargetView>(), null);
        Context.PSUnsetShaderResources(0, 5);
        timer?.Finish();
    }

    public void Dispose()
    {
        Context.ClearState();
        Targets?.Dispose();
        shadow?.Dispose();
        field?.Dispose();
        Meshes?.Dispose();
        shaders?.Dispose();
        frameBuffer?.Dispose();
        drawBuffer?.Dispose();
        rasterizer?.Dispose();
        testDepth?.Dispose();
        ignoreDepth?.Dispose();
        linear?.Dispose();
        compare?.Dispose();
        wrap?.Dispose();
        Context.Flush();
        Context.Dispose();
        Device.Dispose();
    }
}

internal sealed class GpuTimer : IDisposable
{
    private readonly ID3D11Query interval;
    private readonly ID3D11Query[] stamps;
    private readonly ID3D11DeviceContext context;
    public GpuTimer(Renderer renderer)
    {
        context = renderer.Context;
        interval = renderer.Device.CreateQuery(QueryType.TimestampDisjoint);
        stamps = Enumerable.Range(0, 4).Select(_ => renderer.Device.CreateQuery(QueryType.Timestamp)).ToArray();
    }

    public void Start() { context.Begin(interval); Mark(0); }
    public void Mark(int index) => context.End(stamps[index]);
    public void Finish() { Mark(3); context.End(interval); }

    private T Read<T>(ID3D11Query query) where T : unmanaged
    {
        var start = Stopwatch.GetTimestamp();
        T data;
        while (!context.GetData(query, out data))
        {
            if (Stopwatch.GetElapsedTime(start).TotalSeconds > 12) throw new TimeoutException("GPU timestamp timeout");
            Thread.Yield();
        }
        return data;
    }

    public double[]? Resolve()
    {
        var timing = Read<QueryDataTimestampDisjoint>(interval);
        if (timing.Disjoint || timing.Frequency == 0) return null;
        var ticks = stamps.Select(Read<ulong>).ToArray();
        return Enumerable.Range(0, 3).Select(i => (ticks[i+1]-ticks[i])*1000.0/timing.Frequency).ToArray();
    }

    public void Dispose()
    {
        interval.Dispose();
        foreach (var stamp in stamps) stamp.Dispose();
    }
}
