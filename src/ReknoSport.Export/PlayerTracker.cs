using System.Diagnostics;
using System.Globalization;
using OpenCvSharp;
using OpenCvSharp.Tracking;
using ReknoSport.Domain;

namespace ReknoSport.Export;

/// <summary>Melacak pemain yang diberi gambar dengan tracker CSRT (OpenCV). Frame dibaca lewat ffmpeg.</summary>
public sealed class PlayerTracker(string ffmpeg)
{
    // Ukuran kerja tetap; koordinat dinormalisasi sehingga rasio video tidak berpengaruh.
    private const int Width = 960, Height = 540;

    // Loncatan lebih besar dari ini dalam satu frame dianggap salah sasaran.
    private const double MaximumJump = 0.06;

    private sealed class Target(int shape, int point, FramePoint anchor, Rect box) : IDisposable
    {
        public readonly int Shape = shape, Point = point;
        public readonly TrackerCSRT Tracker = TrackerCSRT.Create();
        public Rect Box = box;
        // Jarak jangkar (mis. kaki) dari pusat kotak.
        public readonly double Dx = anchor.X * Width - (box.X + box.Width / 2.0);
        public readonly double Dy = anchor.Y * Height - (box.Y + box.Height / 2.0);
        public readonly List<FramePoint> Positions = [anchor];
        public void Dispose() => Tracker.Dispose();
    }

    public async Task<IReadOnlyList<Track>> TrackAsync(
        string video, Scene scene, IProgress<double>? progress, CancellationToken token)
    {
        var targets = new List<Target>();
        try
        {
            foreach (var (shape, point) in Follow.Anchors(scene.Shapes))
                targets.Add(new(shape, point, Follow.Anchor(scene.Shapes[shape], point), Box(scene.Shapes[shape], point)));
            if (targets.Count == 0 || scene.FollowMs <= 0) return [];
            await Task.Run(() => RunAsync(video, scene, targets, progress, token), token);
            return targets.Select(t => new Track(t.Shape, t.Point, t.Positions)).ToList();
        }
        finally
        {
            foreach (var target in targets) target.Dispose();
        }
    }

    // Kotak yang membungkus pemain di sekitar titik yang diklik.
    private static Rect Box(Shape shape, int point)
    {
        var anchor = Follow.Anchor(shape, point);
        var (x, y) = (anchor.X * Width, anchor.Y * Height);
        double width = Height * 0.06, height = Height * 0.11;
        if (point < 0)
        {
            // Spotlight/lingkaran: pengguna sudah mengotaki pemainnya.
            width = Math.Abs(shape.Points[1].X - shape.Points[0].X) * Width * 0.7;
            height = Math.Abs(shape.Points[1].Y - shape.Points[0].Y) * Height * 0.7;
            y -= height / 2;
        }
        else if (shape.Kind == ShapeKind.Lens) y -= height / 2;
        else y -= height * 0.92; // titik ada di kaki
        width = Math.Clamp(width, 12, Width / 3.0);
        height = Math.Clamp(height, 16, Height / 2.0);
        var left = (int)Math.Clamp(x - width / 2, 0, Width - width);
        var top = (int)Math.Clamp(y, 0, Height - height);
        return new Rect(left, top, (int)width, (int)height);
    }

    private async Task RunAsync(
        string video, Scene scene, List<Target> targets, IProgress<double>? progress, CancellationToken token)
    {
        var frames = (int)(scene.FollowMs / Follow.StepMs) + 1;
        var info = new ProcessStartInfo(ffmpeg)
        {
            RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true
        };
        foreach (var argument in new[]
        {
            "-hide_banner", "-loglevel", "quiet", "-ss", Seconds(scene.TimeMs), "-i", Path.GetFullPath(video),
            "-frames:v", frames.ToString(CultureInfo.InvariantCulture), "-an",
            "-vf", $"fps={1000 / Follow.StepMs},scale={Width}:{Height}", "-f", "rawvideo", "-pix_fmt", "bgr24", "pipe:1"
        })
            info.ArgumentList.Add(argument);

        using var process = Process.Start(info) ?? throw new InvalidOperationException("FFmpeg tidak bisa dijalankan.");
        try
        {
            var buffer = new byte[Width * Height * 3];
            using var image = new Mat(Height, Width, MatType.CV_8UC3);
            var output = process.StandardOutput.BaseStream;
            var index = 0;
            for (; index < frames; index++)
            {
                if (await output.ReadAtLeastAsync(buffer, buffer.Length, false, token) < buffer.Length) break;
                System.Runtime.InteropServices.Marshal.Copy(buffer, 0, image.Data, buffer.Length);
                if (index == 0)
                {
                    foreach (var target in targets) target.Tracker.Init(image, target.Box);
                    continue;
                }
                Parallel.ForEach(targets, target => Step(target, image));
                progress?.Report((index + 1.0) / frames);
            }
            if (index < 2) throw new InvalidOperationException("Video habis; tidak ada gerakan untuk diikuti.");
        }
        finally
        {
            if (!process.HasExited) process.Kill();
        }
    }

    private static void Step(Target target, Mat image)
    {
        var last = target.Positions[^1];
        var box = target.Box;
        if (target.Tracker.Update(image, ref box))
        {
            var next = new FramePoint(
                (box.X + box.Width / 2.0 + target.Dx) / Width, (box.Y + box.Height / 2.0 + target.Dy) / Height);
            if (Math.Abs(next.X - last.X) < MaximumJump && Math.Abs(next.Y - last.Y) < MaximumJump)
            {
                target.Box = box;
                last = next;
            }
        }
        // Hilang: tahan di posisi terakhir.
        target.Positions.Add(last);
    }

    private static string Seconds(long ms) => (ms / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);
}
