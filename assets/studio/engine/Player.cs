using System.Diagnostics;
using System.Text.Json;
using Vortice.Direct3D11;
using Vortice.DXGI;
using static Vortice.DXGI.DXGI;

namespace World;

internal sealed class LivePreview(string root)
{
    private readonly string scene = Path.Combine(root, "scene.json");
    private readonly string ready = Path.Combine(root, ".world", "models.ready");
    private readonly string log = Path.Combine(root, ".world", "live.log");
    private readonly string folder = Path.Combine(root, "shaders");
    private DateTime sceneTime, modelsTime, loadedModels;
    private string shaderTimes = "";
    private long nextCheck;

    private string ShaderTimes() => string.Join('|', Directory.EnumerateFiles(folder, "*.hlsl*")
        .Order().Select(p => $"{p}:{File.GetLastWriteTimeUtc(p).Ticks}"));

    private void CheckModels()
    {
        var built = Values.Read<JsonElement>(ready);
        var spec = Values.Read<JsonElement>(scene);
        foreach (var entry in built.EnumerateObject())
            if (!JsonElement.DeepEquals(entry.Value, spec.GetProperty(entry.Name)))
                throw new InvalidDataException($"{entry.Name} changed. Run python world.py models");
    }

    public void Start()
    {
        sceneTime = File.GetLastWriteTimeUtc(scene);
        loadedModels = modelsTime = File.GetLastWriteTimeUtc(ready);
        shaderTimes = ShaderTimes();
        CheckModels();
        File.WriteAllText(log, "Live preview started\n");
    }

    public string? Update(Renderer renderer)
    {
        if (Environment.TickCount64 < nextCheck) return null;
        nextCheck = Environment.TickCount64 + 350;
        var result = new List<string>();
        try
        {
            var stamp = ShaderTimes();
            if (stamp != shaderTimes)
            {
                shaderTimes = stamp;
                renderer.ReloadShaders();
                result.Add("HLSL loaded");
            }
            var source = File.GetLastWriteTimeUtc(scene);
            var models = File.GetLastWriteTimeUtc(ready);
            if (source != sceneTime || models != modelsTime)
            {
                sceneTime = source;
                modelsTime = models;
                CheckModels();
                renderer.ReloadScene(root, models != loadedModels);
                loadedModels = models;
                result.Add("scene loaded");
            }
        }
        catch (Exception error) { result.Add(error.Message); }
        if (result.Count == 0) return null;
        var text = string.Join(" | ", result);
        File.AppendAllText(log, $"{DateTime.Now:T} {text}\n");
        return text.Split('\n')[0];
    }
}

internal sealed class Player : Form
{
    private readonly Renderer renderer;
    private readonly LivePreview? preview;
    private readonly IDXGISwapChain1 swap;
    private readonly HashSet<Keys> held = [];
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 1 };
    private readonly Ambient audio = new();
    private Point? pointer;
    private double last;
    private float elapsed = 2.5f;
    private bool paused;
    private Camera Camera => renderer.Camera;
    private Scene Scene => renderer.Scene;

    public Player(Renderer renderer, LivePreview? preview)
    {
        this.renderer = renderer;
        this.preview = preview;
        preview?.Start();
        Text = Scene.Spec.Title;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(renderer.Targets.Width, renderer.Targets.Height);
        MinimumSize = new Size(360, 240);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
        using var factory = CreateDXGIFactory1<IDXGIFactory2>();
        var desc = new SwapChainDescription1((uint)ClientSize.Width, (uint)ClientSize.Height, Targets.OutputFormat,
            false, Usage.RenderTargetOutput, 2, Scaling.Stretch, SwapEffect.FlipDiscard);
        swap = factory.CreateSwapChainForHwnd(renderer.Device, Handle, desc);
        factory.MakeWindowAssociation(Handle, WindowAssociationFlags.IgnoreAltEnter);
        timer.Tick += (_, _) => TickFrame();
        Shown += (_, _) => timer.Start();
        KeyDown += (_, e) => Press(e.KeyCode);
        KeyUp += (_, e) => held.Remove(e.KeyCode);
        MouseDown += (_, e) => { Capture = true; pointer = e.Location; };
        MouseUp += (_, _) => { Capture = false; pointer = null; };
        MouseMove += (_, e) =>
        {
            if (pointer is not Point from) return;
            Camera.Turn((e.X - from.X) * .004f, (e.Y - from.Y) * .004f);
            pointer = e.Location;
        };
        Deactivate += (_, _) => { held.Clear(); pointer = null; Capture = false; };
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) is
        Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);

    private void Press(Keys key)
    {
        if (!held.Add(key)) return;
        int number = key - Keys.D1;
        if (number >= 0 && number < Math.Min(Scene.Spec.Cameras.Length, 9)) Camera.Select(number);
        switch (key)
        {
            case Keys.R: case Keys.Home: Camera.Select(0); break;
            case Keys.C: Camera.Select(Camera.Index + 1); break;
            case Keys.T: Scene.CycleTime(); break;
            case Keys.E: Scene.Interact(Camera.Eye); break;
            case Keys.M: audio.Toggle(Scene.Spec.Environment.Sound); break;
            case Keys.P: paused = !paused; break;
            case Keys.Escape: Close(); break;
        }
    }

    private void TickFrame()
    {
        if (WindowState == FormWindowState.Minimized || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        var now = clock.Elapsed.TotalSeconds;
        float dt = Math.Clamp((float)(now - last), .00001f, .08f);
        last = now;
        if (!paused) elapsed += dt;
        if (preview?.Update(renderer) is string status) Text = Scene.Spec.Title + "  |  " + status;
        float Down(Keys key) => held.Contains(key) ? 1f : 0f;
        Camera.Turn((Down(Keys.Right) - Down(Keys.Left)) * dt * 1.63f, (Down(Keys.PageDown) - Down(Keys.PageUp)) * dt * 1.23f);
        Camera.Move(Down(Keys.D) - Down(Keys.A), Down(Keys.W) + Down(Keys.Up) - Down(Keys.S) - Down(Keys.Down),
            (held.Contains(Keys.ShiftKey) ? 5.7f : 3.05f) * dt);
        if (renderer.Targets.Width != ClientSize.Width || renderer.Targets.Height != ClientSize.Height)
        {
            renderer.Resize(ClientSize.Width, ClientSize.Height);
            swap.ResizeBuffers(2, (uint)ClientSize.Width, (uint)ClientSize.Height, Targets.OutputFormat, SwapChainFlags.None).CheckError();
        }
        renderer.Draw(elapsed);
        using var back = swap.GetBuffer<ID3D11Texture2D>(0);
        renderer.Context.CopyResource(back, renderer.Targets.Output);
        swap.Present(1, PresentFlags.None).CheckError();
    }

    // Exercise the real swap chain and the same control handlers on a hidden HWND.
    public void SmokeTest()
    {
        TickFrame();
        var size = ClientSize;
        ClientSize = new Size(640, 400);
        Press(Keys.W);
        TickFrame();
        if (!Camera.Walking || renderer.Targets.Width != 640) throw new InvalidOperationException("Window navigation or resize failed");
        held.Clear();
        var time = Scene.Time;
        Press(Keys.T);
        if (Scene.Time == time) throw new InvalidOperationException("Time switching failed");
        Press(Keys.R);
        ClientSize = size;
        TickFrame();
        if (Camera.Walking || Camera.Index != 0) throw new InvalidOperationException("Camera reset failed");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            swap?.Dispose();
            audio.Dispose();
        }
        base.Dispose(disposing);
    }
}
