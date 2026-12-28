using System.Diagnostics;
using System.Globalization;
using OpenCvSharp;
using OpenCvSharp.Tracking;
using ReknoSport.Domain;

namespace ReknoSport.Export;

public sealed record TrackResult(IReadOnlyList<Track> Tracks, IReadOnlyList<Homography> Camera);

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

    /// <summary>Melacak semua pemain yang diberi gambar, sekaligus membaca gerak kamera.</summary>
    public async Task<TrackResult> TrackAsync(
        string video, Scene scene, IProgress<double>? progress, CancellationToken token)
    {
        if (scene.FollowMs <= 0 || !Follow.CanFollow(scene.Shapes)) return new([], []);
        var targets = new List<Target>();
        try
        {
            foreach (var (shape, point) in Follow.Anchors(scene.Shapes))
                targets.Add(new(shape, point, Follow.Anchor(scene.Shapes[shape], point), Box(scene.Shapes[shape], point)));
            var camera = new List<Homography> { Homography.Identity };
            var frames = (int)(scene.FollowMs / Follow.StepMs) + 1;
            await Task.Run(() => RunAsync(video, scene.TimeMs, frames, targets, camera, progress, token), token);
            return new(targets.Select(t => new Track(t.Shape, t.Point, t.Positions)).ToList(), camera);
        }
        finally
        {
            foreach (var target in targets) target.Dispose();
        }
    }

    /// <summary>Koreksi manual: pemain ada di <paramref name="position"/> pada langkah itu; lacak ulang sesudahnya.</summary>
    public async Task<Track> RetrackAsync(string video, Scene scene, int track, int step, FramePoint position,
        IProgress<double>? progress, CancellationToken token)
    {
        var old = scene.Tracks[track];
        var shape = scene.Shapes[old.Shape];
        var drawn = Follow.Anchor(shape, old.Point);
        var box = Box(shape, old.Point);
        box.X = Math.Clamp(box.X + (int)((position.X - drawn.X) * Width), 0, Width - box.Width);
        box.Y = Math.Clamp(box.Y + (int)((position.Y - drawn.Y) * Height), 0, Height - box.Height);
        using var target = new Target(old.Shape, old.Point, position, box);
        var frames = (int)(scene.FollowMs / Follow.StepMs) + 1 - step;
        await Task.Run(() => RunAsync(
            video, scene.TimeMs + step * Follow.StepMs, frames, [target], null, progress, token), token);
        return Follow.Splice(old, step, target.Positions);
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

    private async Task RunAsync(string video, long fromMs, int frames, List<Target> targets,
        List<Homography>? camera, IProgress<double>? progress, CancellationToken token)
    {
        var info = new ProcessStartInfo(ffmpeg)
        {
            RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true
        };
        foreach (var argument in new[]
        {
            "-hide_banner", "-loglevel", "quiet", "-ss", Seconds(fromMs), "-i", Path.GetFullPath(video),
            "-frames:v", frames.ToString(CultureInfo.InvariantCulture), "-an",
            "-vf", $"fps={1000 / Follow.StepMs},scale={Width}:{Height}", "-f", "rawvideo", "-pix_fmt", "bgr24", "pipe:1"
        })
            info.ArgumentList.Add(argument);

        using var process = Process.Start(info) ?? throw new InvalidOperationException("FFmpeg tidak bisa dijalankan.");
        try
        {
            var buffer = new byte[Width * Height * 3];
            using var image = new Mat(Height, Width, MatType.CV_8UC3);
            using var gray = new Mat();
            using var motion = new CameraMotion();
            var output = process.StandardOutput.BaseStream;
            var index = 0;
            for (; index < frames; index++)
            {
                if (await output.ReadAtLeastAsync(buffer, buffer.Length, false, token) < buffer.Length) break;
                System.Runtime.InteropServices.Marshal.Copy(buffer, 0, image.Data, buffer.Length);
                if (index == 0)
                {
                    foreach (var target in targets) target.Tracker.Init(image, target.Box);
                }
                else Parallel.ForEach(targets, target => Step(target, image));
                if (camera is not null)
                {
                    Cv2.CvtColor(image, gray, ColorConversionCodes.BGR2GRAY);
                    var moved = motion.Next(gray, targets);
                    if (index > 0) camera.Add(moved);
                }
                progress?.Report((index + 1.0) / frames);
            }
            if (index < 2) throw new InvalidOperationException("Video habis; tidak ada gerakan untuk diikuti.");
        }
        finally
        {
            if (!process.HasExited) process.Kill();
            // Tunggu sampai benar-benar keluar agar file video tidak lagi terkunci.
            process.WaitForExit();
        }
    }

    // Gerak kamera dihitung terhadap frame acuan, bukan frame sebelumnya: pemain yang bergerak pelan
    // menumpuk selisih sehingga terbuang oleh RANSAC, dan kesalahan kecil tidak terakumulasi.
    private sealed class CameraMotion : IDisposable
    {
        private readonly Mat _previous = new();
        private Homography _base = Homography.Identity, _last = Homography.Identity;
        private Point2f[] _key = [], _points = [];
        private int _detected;

        /// <summary>Homografi dari frame ini ke frame pertama (koordinat dinormalisasi).</summary>
        public Homography Next(Mat gray, List<Target> targets)
        {
            if (_points.Length > 0) Flow(gray);
            // Banyak titik hilang (kamera jauh bergeser): ambil acuan baru di frame ini.
            if (_points.Length < Math.Max(12, _detected * 0.6)) Detect(gray, targets);
            gray.CopyTo(_previous);
            return _last;
        }

        private void Flow(Mat gray)
        {
            using var from = Mat.FromArray(_points);
            using var to = new Mat();
            using var status = new Mat();
            using var error = new Mat();
            Cv2.CalcOpticalFlowPyrLK(_previous, gray, from, to, status, error);
            if (!to.GetArray(out Point2f[] moved) || !status.GetArray(out byte[] found))
            {
                _points = [];
                return;
            }
            var kept = Enumerable.Range(0, _points.Length).Where(i => found[i] != 0).ToList();
            _key = kept.Select(i => _key[i]).ToArray();
            _points = kept.Select(i => moved[i]).ToArray();
            if (_points.Length < 12) return;

            using var h = Cv2.FindHomography(
                _points.Select(p => new Point2d(p.X, p.Y)),
                _key.Select(p => new Point2d(p.X, p.Y)), HomographyMethods.Ransac, 0.7);
            if (h.Empty()) return;

            double At(int r, int c) => h.At<double>(r, c);
            // Dari satuan piksel ke 0-1.
            _last = _base.After(new Homography(
            [
                At(0, 0), At(0, 1) * Height / Width, At(0, 2) / Width,
                At(1, 0) * Width / Height, At(1, 1), At(1, 2) / Height,
                At(2, 0) * Width, At(2, 1) * Height, At(2, 2)
            ]));
        }

        private void Detect(Mat gray, List<Target> targets)
        {
            using var mask = new Mat(Height, Width, MatType.CV_8UC1, Scalar.All(255));
            foreach (var target in targets) Cv2.Rectangle(mask, target.Box, Scalar.All(0), -1);
            _points = Cv2.GoodFeaturesToTrack(gray, 500, 0.01, 8, mask, 3, false, 0.04);
            _key = _points;
            _detected = _points.Length;
            _base = _last;
        }

        public void Dispose() => _previous.Dispose();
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
