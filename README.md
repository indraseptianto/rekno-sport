# Rekno Sport

Aplikasi Windows untuk analisis video sepak bola pascapertandingan. Spesifikasi lengkap ada di [prd.md](prd.md).

**Status:** 0.13.0, versi uji (belum untuk dipakai produksi).

## Fitur

- **Tagging:** tombol kode dan hotkey, seret kode ke timeline, pemain, label, catatan, lokasi di lapangan.
- **Timeline:** toolbar potong, hapus kiri/kanan, hapus, bekukan; geser dan potong klip, hapus, salin-tempel, catatan (klik kanan).
- **Edit video:** potong dan buang bagian, frame beku 2-30 detik, slow motion, zoom dengan keyframe, rekam voiceover. File asli tidak diubah.
- **Telestrasi:** cincin yang mengikuti pemain, zona, panah, teks lapangan, kalibrasi (offside, jarak, kecepatan).
- **Analisis:** filter, matrix, peta lapangan, laporan PDF dan XLSX. Tiap panel statistik bisa diekspor, diimpor, dan punya template (Excel/JSON); data impor ditampilkan terpisah dari data tag.
- **Berbagi:** playlist, video presentasi, ekspor klip, paket proyek `.zip`, impor/ekspor Excel, JSON, XML, CSV.

**Baru di 0.13.0:** potongan yang dihapus hilang dari timeline; daftar impor/ekspor event (LiveTag.Pro, Focus, Metrica, Nacsport, Playmaker, Sportscode, Stats Perform, StatsBomb, Wyscout, SICS, Ubitrack, Focus JSON; belum diuji dengan file asli); catatan momen; statistik dua tim; impor/ekspor lineup; klip per pemain.

## Mencoba tanpa build

Unduh installer atau versi portabel dari halaman [Releases](https://github.com/indraseptianto/rekno-sport/releases). Keduanya sudah membawa FFmpeg. Panduan uji ada di [UJI.md](UJI.md).

## Menjalankan

Butuh Windows 10/11 x64 dan [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet test tests/ReknoSport.Tests
dotnet run --project src/ReknoSport.App
```

### FFmpeg (ekspor video, gambar, dan data contoh)

Paket unduhan sudah menyertakannya. Bila menjalankan dari kode sumber:

Unduh build **LGPL** Windows x64, misalnya `ffmpeg-master-latest-win64-lgpl.zip` dari [BtbN/FFmpeg-Builds](https://github.com/BtbN/FFmpeg-Builds/releases), lalu ekstrak. Di layar **Ekspor video**, klik **Pilih...** dan arahkan ke `bin\ffmpeg.exe`.

## Alur pakai

1. **Tim dan pemain** → tambah tim, isi pemain atau impor CSV.
2. **Pertandingan baru** → tim kita, lawan, tanggal, kompetisi, skor, venue → **Buka**.
3. **Tambah video** (bisa beberapa file), lalu tandai **Kickoff babak 1 / 2** di posisi kickoff.
4. **Lineup** → starter, cadangan, menit masuk dan keluar.
5. Tag lewat tombol di tab **Kode** (pilih tim dulu) atau hotkey. Lengkapi pemain, label, catatan, dan lokasi lapangan di tab **Detail**.
6. **Gambar** (atau F2): jeda di momen dalam event, gambar di frame beku. Tampil di presentasi dan ekspor. Bentuk bisa diseret dengan **Pilih & seret**. Tidak perlu menandai event dulu.
   - Efek: Cakram, Cincin, Sorot cahaya, Spotlight, Label nama, Lensa, Formasi, Zona pemain, Panah tebal, Lari, Panah, Garis, Coret, Lingkaran, Area, Teks, Zona warna, Zona arsir, Sorot kaki, Teks lapangan, Keterangan, Garis offside, Jarak.
   - **Kalibrasi**: klik 4 sudut kotak penalti (atau kotak gawang, setengah lapangan). Cincin, cakram, dan teks lapangan mengikuti perspektif; garis offside, jarak (m), dan kecepatan pemain (km/j) bisa ditampilkan.
   - **Koreksi**: bila cincin lepas dari pemain, seret ke pemain yang benar; pelacakan dilanjutkan dari situ.
   - **Di belakang pemain**: grafis lapangan tampil di bawah pemain (dikenali dari warna rumput). **Animasi masuk**: gambar muncul bertahap di presentasi dan ekspor.
   - **Lalu ikuti pemain**: setelah frame beku, video jalan lagi dan Cincin pemain, Formasi, Area, Spotlight, serta Lensa bergerak bersama pemain (tracker CSRT dari OpenCV). Label dan panah di dekatnya ikut. **Jejak gerak** menggambar jalur yang dilalui.
7. Review di tab **Timeline** atau **Daftar event** (dengan filter).
8. **Statistik** → matrix (klik angka untuk memutar klip), ringkasan, peta lapangan, laporan PDF, XLSX, CSV. Isinya mengikuti filter aktif.
9. **Playlist** → tambahkan klip, seret untuk mengurutkan, beri catatan, lalu **Presentasi** (F11 layar penuh), **Ekspor video** (klip), atau **Video presentasi**: satu MP4 dengan slide judul, transisi pudar, dan editan video. **Ekspor video** biasa tidak membawa editan video.
10. Di timeline, klik strip video atau buka tab **Edit** untuk memotong, membekukan, slow motion, zoom, dan voiceover; hasilnya diekspor lewat **Ekspor video** di tab itu.

XML bergaya Sportscode, Excel, dan JSON bisa diekspor dan diimpor lewat menu impor/ekspor (CSV hanya ekspor). Kolom wajib Excel: **Kode**, **Mulai**, **Selesai**. Logo tim untuk PDF dipilih di **Tim dan pemain**.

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
| `F2` | Gambar di frame ini |
| `Enter` | Hentikan semua rekaman kontinu |
| `Esc` | Batalkan rekaman terakhir |
| `Backspace` | Hapus tag terakhir |
| `Delete` | Hapus klip yang dipilih di timeline |
| `Ctrl+C` / `Ctrl+V` | Salin klip, tempel di posisi video |
| `Ctrl+B` | Potong di garis: klip terpilih, atau video |
| `Ctrl+S` | Simpan proyek ke `Dokumen\\Rekno Sport\\Proyek` (tanpa video) |
| `Ctrl+F` | Bekukan frame di posisi sekarang |

| `Ctrl+Z` / `Ctrl+Y` | Urungkan / ulangi tag dan editan video |
| Huruf dan angka | Tombol kode sesuai template |

Saat mengetik di kolom teks, hotkey nonaktif sampai `Enter` atau `Esc`.

## Data

**Ekspor proyek** di layar awal menyimpan satu pertandingan (tag, gambar, playlist, potongan, rekaman suara, logo, dan video bila dipilih) menjadi satu `.zip`; **Impor proyek** membukanya di komputer lain sebagai pertandingan baru.

Semua data disimpan di `%LOCALAPPDATA%\ReknoSport\library.db` (SQLite). Video tidak disalin; bila dipindah, pakai **Cari ulang file video**. Cadangan database dibuat sekali sehari di subfolder `cadangan` (7 terbaru). Kesalahan dicatat di `log.txt`.

Database dari versi M1 ditingkatkan otomatis; salinan lamanya disimpan sebagai `library.db.v1.bak`.

File `<video>.rekno.json` dari versi awal ditawarkan untuk diimpor saat videonya ditambahkan.

## Struktur

| Folder | Isi |
|---|---|
| `src/ReknoSport.Domain` | Model dan aturan tagging |
| `src/ReknoSport.Data` | SQLite + EF Core |
| `src/ReknoSport.Interop` | XML bergaya Sportscode, CSV |
| `src/ReknoSport.Export` | Ekspor video lewat FFmpeg |
| `src/ReknoSport.Reports` | Laporan XLSX (ClosedXML) dan PDF (MigraDoc) |
| `src/ReknoSport.App` | UI WPF |
| `tests/ReknoSport.Tests` | Tes xUnit |

## Pengujian

GitHub Actions (`.github/workflows/build.yml`) menjalankan tes (termasuk ekspor video dengan FFmpeg LGPL), build, dan smoke test UI di Windows pada setiap push. Screenshot tiap layar tersedia sebagai artifact `tangkapan-layar`.

Belum diuji: pemakaian manual, pemutaran dan ekspor rekaman pertandingan asli, encoder NVENC/Quick Sync/AMF (runner CI tanpa GPU), tampilan isi PDF, relink dan dialog file, performa pada ribuan event, dan kecocokan XML dengan tool lain.

## Keterbatasan dibanding PRD

- Playback memakai `MediaElement` WPF, bukan FlyleafLib. Frame step hanya perkiraan (40 ms), dan dukungan codec (terutama MKV) tergantung Windows.
- Pemain, label, dan catatan dipasang setelah tag dibuat; yang bisa dipilih sebelum tag hanya tim.
- Satu database bersama untuk semua pertandingan, bukan satu file per proyek.
- UI memakai code-behind, belum MVVM.
- Ekspor memanggil `ffmpeg.exe`, bukan DLL FFmpeg.
- Pelacakan pemain mengikuti titik yang diklik, bukan deteksi pemain otomatis. Bisa lepas saat pemain tertutup, kamera berpindah (replay, zoom cepat), atau pemain sangat kecil; bisa dikoreksi manual lewat **Koreksi**. Lensa hanya tampil di frame beku.
- Kalibrasi berlaku untuk satu frame; saat video berjalan, kalibrasi digeser mengikuti gerak kamera yang dibaca dari gambar, sehingga bisa melenceng pada pan panjang atau zoom cepat. Jarak dan kecepatan adalah perkiraan, belum diuji terhadap data acuan.
- "Di belakang pemain" hanya bekerja di lapangan hijau dan di sekitar pemain yang diberi efek; pemain berbaju hijau tidak terpisah. Saat cincin mengikuti pemain, efek ini berlaku di hasil ekspor, belum di pemutaran dalam aplikasi.
- Gambar dirender WPF (bukan SkiaSharp). Keyframe manual untuk gambar belum ada.
- Installer belum ditandatangani dan belum ada pembaruan otomatis.
- Antrean ekspor tidak disimpan; menutup aplikasi membatalkan ekspor yang berjalan.
- Belum ada: proxy video, bahasa Inggris, musik latar, perbandingan antar pertandingan, tombol tertaut.
- Voiceover dengan mikrofon asli dan pratinjau zoom saat video berjalan belum diuji manual.
