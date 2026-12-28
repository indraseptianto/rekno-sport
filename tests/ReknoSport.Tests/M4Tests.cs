using ReknoSport.Domain;
using Xunit;

namespace ReknoSport.Tests;

public sealed class M4Tests
{
    private static readonly Shape Formation = new()
    {
        Kind = ShapeKind.Formation, Points = [new(0.2, 0.2), new(0.5, 0.6), new(0.8, 0.3)]
    };

    [Fact]
    public void Menyeret_cincin_formasi_hanya_memindah_titik_itu()
    {
        var hit = ShapeEditing.Hit([Formation], new(0.5, 0.6), 1280, 720);
        Assert.Equal(new ShapeHit(0, 1), hit);
        var moved = ShapeEditing.Move(Formation, 1, 0.1, -0.1);
        Assert.Equal(0.6, moved.Points[1].X, 6);
        Assert.Equal(0.5, moved.Points[1].Y, 6);
        Assert.Equal(Formation.Points[0], moved.Points[0]);
    }

    [Fact]
    public void Menyeret_garis_memindah_seluruh_bentuk_tanpa_keluar_frame()
    {
        Assert.Equal(new ShapeHit(0, -1), ShapeEditing.Hit([Formation], new(0.35, 0.4), 1280, 720));
        Assert.Null(ShapeEditing.Hit([Formation], new(0.9, 0.9), 1280, 720));
        var moved = ShapeEditing.Move(Formation, -1, 0.5, 0);
        Assert.Equal(1.0, moved.Points[2].X, 6);
        Assert.Equal(0.4, moved.Points[0].X, 6);
    }

    [Fact]
    public void Cincin_pemain_dipindah_utuh_dan_yang_teratas_menang()
    {
        var ring = new Shape { Kind = ShapeKind.Highlight, Points = [new(0.5, 0.6), new(0.55, 0.6)] };
        Assert.Equal(new ShapeHit(1, -1), ShapeEditing.Hit([Formation, ring], new(0.5, 0.6), 1280, 720));
        Assert.Equal(new ShapeHit(1, 1), ShapeEditing.Hit([Formation, ring], new(0.55, 0.6), 1280, 720));
    }

    [Theory]
    [InlineData(ClipDragMode.Move, 1_900, 12_000, 22_000)]  // ujung kiri menempel ke 12 detik
    [InlineData(ClipDragMode.Move, -50_000, 0, 10_000)]
    [InlineData(ClipDragMode.Start, 50_000, 19_800, 20_000)]
    [InlineData(ClipDragMode.End, 9_950, 10_000, 30_000)]
    [InlineData(ClipDragMode.End, 500_000, 10_000, 60_000)]
    public void Seret_klip_dibatasi_dan_menempel(ClipDragMode mode, long delta, long start, long end) =>
        Assert.Equal((start, end),
            ClipDrag.Apply(10_000, 20_000, mode, delta, 60_000, [12_000, 30_000], 150));
}
