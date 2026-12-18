using System.Diagnostics;
using System.Drawing.Imaging;
using System.Numerics;
using System.Text.Json;

namespace World;

internal sealed class Inspection(Renderer renderer, string folder, string? previous, string? project)
{
    private const float ShotTime = 2.5f;
    private readonly List<string> issues = [];
    private Scene Scene => renderer.Scene;
    private Camera Camera => renderer.Camera;
    private Quality Quality => Scene.Spec.Quality;
    private readonly Dictionary<string, ImageMetrics> references = [];
    private readonly Dictionary<string, View> last = [];
    private readonly List<string> skippedReferences = [];

    private void Check(bool ok, string reason)
    {
        if (!ok) issues.Add(reason);
    }

    private void LoadComparisons()
    {
        if (previous != null && File.Exists(Path.Combine(previous, "report.json")))
        {
            var report = Values.Read<JsonElement>(Path.Combine(previous, "report.json"));
            foreach (var row in report.GetProperty("captures").EnumerateArray())
            {
                var view = row.GetProperty("view").Deserialize<View>(Values.Json)!;
                last[view.Id] = view;
            }
        }
        if (project == null) return;
        foreach (var name in Scene.Spec.References)
        {
            try
            {
                using var source = new Bitmap(Path.Combine(project, name));
                using var image = new Bitmap(source, new Size(240, 240));
                references[name] = new ImageMetrics(image);
            }
            catch (Exception error) when (error is ArgumentException or IOException or OutOfMemoryException)
            {
                skippedReferences.Add(name);
            }
        }
    }

    private ImageMetrics Snapshot(string? name, float time = ShotTime, int mode = 0)
    {
        renderer.Draw(time, mode);
        using var image = renderer.Targets.Read(renderer.Context);
        if (name != null) image.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
        return new ImageMetrics(image);
    }

    private object CaptureView(int index)
    {
        var view = Scene.Spec.Cameras[index];
        Camera.Select(index);
        var image = Snapshot(view.Id);
        int calls = renderer.Calls, triangles = renderer.Triangles;
        var depths = renderer.Targets.DepthSamples(renderer);
        var nearHits = depths.Count(z => z < 1.6f);
        Check(nearHits <= view.MaxNearHits, $"{view.Id}: {nearHits}/9 central depth samples are closer than 1.6 m");
        Check(image.Mean > 3 && image.Mean < 252 && image.Deviation > 3, $"{view.Id}: blank, dark or clipped frame");
        Check(calls <= Quality.DrawCalls, $"{view.Id}: {calls} draw calls");
        Check(triangles <= Quality.Triangles, $"{view.Id}: {triangles} triangles");
        var projection = Camera.Projection((float)Quality.Width / Quality.Height);
        var markers = (view.Markers ?? []).Select(m =>
        {
            var clip = Vector4.Transform(new Vector4(m.At.V3(), 1), projection);
            float x = .5f + clip.X * .5f / Math.Max(.00001f, clip.W);
            float y = .5f - clip.Y * .5f / Math.Max(.00001f, clip.W);
            var inside = clip.W > 0 && clip.Z >= 0 && clip.Z <= clip.W && x >= m.Rect[0] && x <= m.Rect[2] && y >= m.Rect[1] && y <= m.Rect[3];
            Check(inside, $"{view.Id}: marker {m.Id} outside target rectangle");
            return new { m.Id, x, y, inside };
        }).ToArray();
        var second = Snapshot(null, ShotTime + 1.1f);
        var motionPercent = image.ChangedPercent(second, 12);
        bool? sameFraming = null;
        double? changedPercent = null;
        if (previous != null && last.TryGetValue(view.Id, out var prior))
        {
            var path = Path.Combine(previous, view.Id + ".png");
            if (File.Exists(path))
            {
                using var old = new Bitmap(path);
                changedPercent = image.ChangedPercent(new ImageMetrics(old));
                sameFraming = changedPercent.HasValue && view.Fov == prior.Fov && view.Target.SequenceEqual(prior.Target)
                    && view.Eye.SequenceEqual(prior.Eye) && view.Time == prior.Time;
            }
        }
        var referenceColorDifferences = references.ToDictionary(kv => kv.Key, kv => image.Differences(kv.Value));
        return new { view, calls, triangles, markers, nearHits, centralDepthMetres = depths, image.Mean, image.Deviation,
            image.ClippedPercent, motionPercent, changedPercent, sameFraming, referenceColorDifferences };
    }

    private object? FollowRoute()
    {
        var spawn = Scene.Spec.Spawn;
        if (spawn.Route == null) return null;
        var eye = Scene.Terrain.Eye(spawn.At.XZ());
        int passed = 0;
        foreach (var target in spawn.Route)
        {
            var goal = target.XZ();
            eye = Scene.Terrain.Slide(eye, goal - new Vector2(eye.X, eye.Z));
            if (Vector3.Distance(eye, Scene.Terrain.Eye(goal)) > .05f)
            {
                issues.Add($"spawn.route[{passed}] blocked before ({goal.X}, {goal.Y})");
                break;
            }
            passed++;
        }
        string? switched = null;
        if (spawn.Interact != null && passed == spawn.Route.Length)
        {
            int index = Scene.Interact(eye);
            if (index >= 0)
            {
                switched = Scene.Groups[index].Id;
                Scene.Interact(eye);
            }
            Check(switched == spawn.Interact, $"Expected to operate {spawn.Interact} at end of spawn.route");
        }
        return new { passed, total = spawn.Route.Length, switched };
    }

    private object InteractionTest()
    {
        Camera.Enter();
        var start = Camera.Eye;
        Camera.Move(0, 1, .72f);
        var step = Vector3.Distance(Camera.Eye, start);
        Check(step > .25f, "Less than 25 cm of clearance ahead of spawn");
        var terrain = Scene.Terrain;
        var lights = Scene.Groups.SelectMany((g, i) => g.Lights.Select(l => (Group: i, l.Switch))).ToArray();
        var reached = new bool[lights.Length];
        int remaining = lights.Length;
        var queue = new Queue<(int X, int Z, int Steps)>();
        var seen = new HashSet<(int X, int Z)> { (0, 0) };
        var directions = new (int X, int Z)[] { (1,0), (-1,0), (0,1), (0,-1) };
        var routes = new List<object>();
        bool stopped = false;
        var origin = Scene.Spec.Spawn.At.XZ();
        queue.Enqueue((0,0,0));
        const float stride = .24f;
        while (queue.TryDequeue(out var node) && (remaining > 0 || !stopped))
        {
            var position = origin + stride * new Vector2(node.X, node.Z);
            var eye = terrain.Eye(position);
            for (int i = 0; i < lights.Length; i++)
            {
                if (reached[i] || Vector3.Distance(eye, lights[i].Switch.V3()) > 2.65f) continue;
                int group = lights[i].Group;
                bool initial = Scene.Active(group);
                int hit = Scene.Interact(eye);
                bool toggled = hit == group && Scene.Active(group) != initial;
                if (hit >= 0) Scene.Interact(eye);
                if (!toggled) continue;
                Check(Scene.Active(group) == initial, $"{Scene.Groups[group].Id}: switch reset failed");
                reached[i] = true;
                remaining--;
                routes.Add(new { module = Scene.Groups[group].Id, steps = node.Steps, metres = node.Steps * stride });
            }
            foreach (var delta in directions)
            {
                (int X, int Z) next = (node.X + delta.X, node.Z + delta.Z);
                if (seen.Contains(next)) continue;
                var goal = origin + stride * new Vector2(next.X, next.Z);
                var moved = terrain.Slide(eye, goal - position);
                if (Vector3.Distance(moved, terrain.Eye(goal)) > .01f)
                {
                    if (terrain.Blocked(goal) && !terrain.Blocked(new(moved.X, moved.Z))) stopped = true;
                    continue;
                }
                seen.Add(next);
                queue.Enqueue((next.X, next.Z, node.Steps + 1));
            }
            if (seen.Count > 250000) { issues.Add("Walk test exceeded 250000 reachable cells"); break; }
        }
        Check(stopped, "No boundary or collider stopped the test walk");
        for (int i = 0; i < lights.Length; i++)
            Check(reached[i], $"{Scene.Groups[lights[i].Group].Id}: switch {i} unreachable from spawn");
        return new { spawnClearance = step, blockedStep = stopped, visited = seen.Count, routes, walkthrough = FollowRoute() };
    }

    private object Profile(bool walk)
    {
        Camera.Select(0);
        if (walk) Camera.Enter();
        using var timer = new GpuTimer(renderer);
        List<double> elapsed = [];
        List<double[]> gpu = [];
        for (int frame = -6; frame < Quality.Frames; frame++)
        {
            var start = Stopwatch.GetTimestamp();
            if (walk && frame >= 0) Camera.Move(0, 1, 2.8f / Quality.Frames);
            renderer.Draw(ShotTime + frame/60f, 0, timer);
            renderer.Context.Flush();
            var passes = timer.Resolve();
            if (frame < 0) continue;
            elapsed.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            if (passes != null) gpu.Add(passes);
        }
        elapsed.Sort();
        var p95 = elapsed[(int)Math.Ceiling(elapsed.Count * .95)-1];
        Check(p95 <= Quality.P95ms, $"{(walk ? "walk" : "overview")} P95 {p95:F2} ms exceeds {Quality.P95ms} ms");
        double? Mean(Func<double[], double> part) => gpu.Count == 0 ? null : Math.Round(gpu.Average(part), 3);
        return new { frames = elapsed.Count, averageMs = Math.Round(elapsed.Average(),3), p95ms = Math.Round(p95,3),
            worstMs = Math.Round(elapsed[^1],3), gpuSamples = gpu.Count,
            gpuMs = new { shadow = Mean(x => x[0]), scene = Mean(x => x[1]), post = Mean(x => x[2]), total = Mean(x => x.Sum()) } };
    }

    public void Run(Stopwatch started)
    {
        Directory.CreateDirectory(folder);
        using (var first = renderer.Targets.Read(renderer.Context)) { }
        var loadMs = started.ElapsedMilliseconds;
        Check(loadMs <= Quality.LoadMs, $"First frame took {loadMs} ms");
        LoadComparisons();
        var captures = Enumerable.Range(0, Scene.Spec.Cameras.Length).Select(CaptureView).ToArray();
        Camera.Select(0);
        var motion = Snapshot(null).ChangedPercent(Snapshot(null, ShotTime + 1.1f), 12);
        Check(motion >= Quality.MinMotionPercent, $"Opening view motion {motion}% is below {Quality.MinMotionPercent}%");
        string[] modes = ["_normals", "_basecolor", "_objects", "_shadow", "_depth"];
        for (int i = 0; i < modes.Length; i++) Snapshot(modes[i], ShotTime, i + 1);
        var interactions = InteractionTest();
        var overview = Profile(false);
        var walk = Profile(true);
        using (var window = new Player(renderer, null)) window.SmokeTest();
        var report = new
        {
            renderer.Adapter, renderer.Driver, renderer.Level, loadMs, Quality.Width, Quality.Height,
            windowSmokePassed = true,
            processLocalVideoMiB = renderer.VideoMiB(), captures, skippedReferences, interactions,
            performance = new { method = "Offscreen wall time including GPU synchronization, no Present or PNG encoding", overview, walk },
            objects = renderer.Meshes.Batches.Select(b => new { b.ObjectId, module = b.Group < 0 ? "runtime" : Scene.Groups[b.Group].Id,
                surface = b.Material.ToString(), instances = b.Count, triangles = b.IndexCount / 3 * b.Count }),
            issues, passed = issues.Count == 0
        };
        File.WriteAllText(Path.Combine(folder, "report.json"), JsonSerializer.Serialize(report, Values.Json));
    }
}
