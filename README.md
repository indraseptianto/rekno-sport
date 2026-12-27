# Rekno Sport

Aplikasi Windows untuk analisis video sepak bola pascapertandingan. Spesifikasi lengkap ada di [prd.md](prd.md).

**Status:** milestone M1 (tagging), belum untuk dipakai produksi.

## Menjalankan

Butuh Windows 10/11 x64 dan [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet test tests/ReknoSport.Tests
dotnet run --project src/ReknoSport.App
```

## Alur pakai

1. **Tim dan pemain** → tambah tim, isi pemain atau impor CSV.
2. **Pertandingan baru** → tim kita, lawan, tanggal, kompetisi, skor, venue → **Buka**.
3. **Tambah video** (bisa beberapa file), lalu tandai **Kickoff babak 1 / 2** di posisi kickoff.
4. **Lineup** → starter, cadangan, menit masuk dan keluar.
5. Tag lewat tombol kode atau hotkey. Lengkapi dengan pemain, label, catatan, dan lokasi di diagram lapangan.
6. Review di daftar event atau timeline, filter, lalu ekspor XML atau CSV.

### Format CSV pemain

Pemisah koma atau titik koma, baris judul opsional:

```
nomor,nama,posisi
1,Andi,GK
7,Budi,RW
```

Nomor punggung yang sudah ada di tim akan diperbarui.

## Hotkey

| Tombol | Fungsi |
|---|---|
| `Space` | Play / pause |
| `←` `→` | Mundur / maju 5 detik |
| `↓` `↑` | Mundur / maju 1 detik |
| `,` `.` | Mundur / maju sekitar 1 frame |
| `[` `]` | Turunkan / naikkan kecepatan (0,25x–4x) |
| `Enter` | Hentikan semua rekaman kontinu |
| `Esc` | Batalkan rekaman terakhir |
| `Backspace` | Hapus tag terakhir |
| `Ctrl+Z` / `Ctrl+Y` | Undo / redo |
| Huruf dan angka | Tombol kode sesuai template |

Saat mengetik di kolom teks, hotkey nonaktif sampai `Enter` atau `Esc`.

## Data

Semua data disimpan di `%LOCALAPPDATA%\ReknoSport\library.db` (SQLite). Video tidak disalin; bila dipindah, pakai **Relink video**. Backup otomatis belum ada, jadi salin file itu (saat aplikasi tertutup) untuk cadangan.

File `<video>.rekno.json` dari versi awal ditawarkan untuk diimpor saat videonya ditambahkan.

## Struktur

| Folder | Isi |
|---|---|
| `src/ReknoSport.Domain` | Model dan aturan tagging |
| `src/ReknoSport.Data` | SQLite + EF Core |
| `src/ReknoSport.Interop` | XML bergaya Sportscode, CSV |
| `src/ReknoSport.App` | UI WPF |
| `tests/ReknoSport.Tests` | Tes xUnit |

## Pengujian

GitHub Actions (`.github/workflows/build.yml`) menjalankan tes, build, dan smoke test UI di Windows pada setiap push. Screenshot tiap layar tersedia sebagai artifact `tangkapan-layar`.

Belum diuji: pemakaian manual, pemutaran video asli, relink dan dialog file, performa pada ribuan event, dan impor XML ke tool lain.

## Keterbatasan dibanding PRD

- Playback memakai `MediaElement` WPF, bukan FlyleafLib. Frame step hanya perkiraan (40 ms), dan dukungan codec (terutama MKV) tergantung Windows.
- Pemain, label, dan catatan dipasang setelah tag dibuat; yang bisa dipilih sebelum tag hanya tim.
- Satu database bersama untuk semua pertandingan, bukan satu file per proyek.
- Belum ada migrasi database.
- UI memakai code-behind, belum MVVM.
- Belum ada: statistik, matrix, laporan PDF/XLSX, telestrasi, playlist, ekspor video, proxy, installer (M2 ke atas).
