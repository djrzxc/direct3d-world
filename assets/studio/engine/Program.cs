using System.Diagnostics;
using System.Drawing.Imaging;

namespace World;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        string? Argument(string flag)
        {
            var index = Array.IndexOf(args, flag);
            if (index < 0) return null;
            if (index+1 >= args.Length) throw new ArgumentException($"Missing value for {flag}");
            return args[index+1];
        }

        var started = Stopwatch.StartNew();
        try
        {
            ApplicationConfiguration.Initialize();
            var live = Argument("--live");
            var root = Path.GetFullPath(live ?? Argument("--content") ?? AppContext.BaseDirectory);
            var warp = args.Contains("--warp");
            using var renderer = new Renderer(root, live != null, warp);
            if (Argument("--capture") is string output)
            {
                renderer.Draw(2.5f);
                new Inspection(renderer, output, Argument("--previous"), Argument("--project")).Run(started);
                return 0;
            }
            var shot = Argument("--shot");
            if (shot == null && !args.Contains("--check"))
            {
                using var player = new Player(renderer, live == null ? null : new LivePreview(root));
                if (args.Contains("--smoke")) player.SmokeTest();
                else Application.Run(player);
                return 0;
            }
            if (Argument("--camera") is string name)
            {
                int index = Array.FindIndex(renderer.Scene.Spec.Cameras, c => c.Id == name);
                if (index < 0) throw new ArgumentException($"Unknown camera {name}");
                renderer.Camera.Select(index);
            }
            renderer.Draw(2.5f);
            using var bitmap = renderer.Targets.Read(renderer.Context);
            if (shot != null) bitmap.Save(shot, ImageFormat.Png);
            return 0;
        }
        catch (Exception error)
        {
            var log = Environment.GetEnvironmentVariable("WORLD_ERROR_LOG") ?? Path.Combine(AppContext.BaseDirectory, "world-error.log");
            try { File.WriteAllText(log, error.ToString()); }
            catch (IOException) { Console.Error.WriteLine(error); }
            catch (UnauthorizedAccessException) { Console.Error.WriteLine(error); }
            if (args.Length == 0) MessageBox.Show(error.Message, "Direct3D 11", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
