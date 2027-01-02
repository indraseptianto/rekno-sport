# Rekno Sport

Aplikasi Windows untuk analisis video sepak bola pascapertandingan. Spesifikasi lengkap ada di [prd.md](prd.md).

**Status:** 0.16.0, versi uji (belum untuk dipakai produksi).

## Fitur

- **Tagging:** tombol kode dan hotkey, seret kode ke timeline, label, catatan, lokasi di lapangan.
- **Pemain:** lineup dua tim (tambah satu per satu atau impor Excel/JSON), tautkan pemain ke klip lewat bilah di bawah timeline (klik atau seret), tab **Klip pemain** untuk memutar dan mengekspor klip tiap pemain. Pilih nomor pemain di tab **Kode** lalu tekan kode: tag langsung tertaut. **Laporan PDF** per pemain.
- **Pembaruan otomatis:** saat dibuka, aplikasi memeriksa rilis baru dan menawarkan **Perbarui sekarang** (butuh internet; data tidak berubah).
- **Timeline:** potong video, hapus potongan (hilang dari timeline, bisa dikembalikan), hapus kiri/kanan, bekukan; geser, potong, hapus, dan salin-tempel klip.
- **Catatan:** catatan per klip dan per momen video, terkumpul di tab **Catatan**.
- **Edit video:** frame beku 2-30 detik, slow motion, zoom dengan keyframe, rekam voiceover. File asli tidak diubah.
- **Telestrasi:** cincin yang mengikuti pemain, zona, panah, teks lapangan, kalibrasi (offside, jarak, kecepatan).
- **Analisis dua tim:** filter, matrix, ringkasan, peta lapangan, laporan PDF dan XLSX. Tiap panel statistik bisa diekspor, diimpor, dan punya template (Excel/JSON); data impor ditampilkan terpisah dari data tag.
- **Salinan ringan:** tombol **Buat salinan ringan** membuat video 540p agar rekaman panjang lancar di-scrub. Hanya untuk diputar di layar tagging; ekspor dan gambar tetap memakai file asli.
- **Pass map:** Statistik, tab **Pass map**. Klik titik awal lalu tujuan; per tim atau pemain; akurat, umpan kunci, atau gagal; bisa diubah, dihapus, diimpor, dan diekspor.
- **Peta gawang:** di tab **Detail**, klik arah tembakan pada gambar gawang (di luar bingkai berarti melenceng). Tab **Peta gawang** di Statistik menampilkannya per tim dengan jumlah per zona.
- **Bandingkan:** tombol **Bandingkan** di layar awal menampilkan jumlah dan persen berhasil tiap kode per pertandingan, rata-rata, grafik tren, dan pola lawan (bisa disaring per tim lawan); ekspor ke Excel/JSON.
- **Berbagi:** playlist, video presentasi, ekspor klip, paket proyek `.zip`.

**Baru di 0.16.0:** Matrix dan Ringkasan selalu menampilkan dua tim dan bisa diedit lalu disimpan, pass map per tim atau pemain, tombol **Cek pembaruan**.\n\n**Baru di 0.15.0:** salinan ringan untuk rekaman besar, peta gawang, perbandingan antar pertandingan, pilih pemain saat tagging, laporan PDF per pemain, pembaruan otomatis. Dari 0.13.0 ke bawah, 0.15.0 masih harus dipasang manual sekali.

## Impor dan ekspor event

Tombol **Impor** dan **Ekspor** ada di tab **Daftar event**.

| Format | Cara dibaca |
|---|---|
| LiveTag.Pro, Focus, Metrica, Nacsport, Playmaker, Sportscode, StatsBomb, Wyscout (XML) | Struktur XML Sportscode |
| Stats Perform (XML) | Struktur Opta F24; butuh **Kickoff** sudah ditandai |
| SICS, Ubitrack, XML lain | Dibaca umum dari nama kolom waktu dan kode |
| Focus JSON | Dibaca umum dari nama kolom |
| Excel, JSON Rekno Sport | Format bawaan (kolom wajib Excel: **Kode**, **Mulai**, **Selesai**) |
| CSV | Hanya ekspor |

Format pihak ketiga **belum diuji dengan file asli** dari aplikasinya. Bila impor gagal atau hasilnya aneh, sertakan contoh filenya di laporan.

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
4. **Lineup** → tambah pemain atau impor (Excel/JSON, ada **Template**), lalu starter, cadangan, menit masuk dan keluar.
5. Tag lewat tombol di tab **Kode** (pilih tim dulu) atau hotkey. Tautkan pemain lewat bilah **Pemain** di bawah timeline; label, catatan, dan lokasi lapangan di tab **Detail**.
6. **Gambar** (atau F2): jeda di momen dalam event, gambar di frame beku. Tampil di presentasi dan ekspor. Bentuk bisa diseret dengan **Pilih & seret**. Tidak perlu menandai event dulu.
   - Efek: Cakram, Cincin, Sorot cahaya, Spotlight, Label nama, Lensa, Formasi, Zona pemain, Panah tebal, Lari, Panah, Garis, Coret, Lingkaran, Area, Teks, Zona warna, Zona arsir, Sorot kaki, Teks lapangan, Keterangan, Garis offside, Jarak.
   - **Kalibrasi**: klik 4 sudut kotak penalti (atau kotak gawang, setengah lapangan). Cincin, cakram, dan teks lapangan mengikuti perspektif; garis offside, jarak (m), dan kecepatan pemain (km/j) bisa ditampilkan.
   - **Koreksi**: bila cincin lepas dari pemain, seret ke pemain yang benar; pelacakan dilanjutkan dari situ.
   - **Di belakang pemain**: grafis lapangan tampil di bawah pemain (dikenali dari warna rumput). **Animasi masuk**: gambar muncul bertahap di presentasi dan ekspor.
   - **Lalu ikuti pemain**: setelah frame beku, video jalan lagi dan Cincin pemain, Formasi, Area, Spotlight, serta Lensa bergerak bersama pemain (tracker CSRT dari OpenCV). Label dan panah di dekatnya ikut. **Jejak gerak** menggambar jalur yang dilalui.
7. Review di tab **Timeline** atau **Daftar event** (dengan filter).
8. **Statistik** → matrix (klik angka untuk memutar klip), ringkasan, peta lapangan, laporan PDF, XLSX, CSV. Isinya mengikuti filter aktif.
9. **Playlist** → tambahkan klip, seret untuk mengurutkan, beri catatan, lalu **Presentasi** (F11 layar penuh), **Ekspor video** (klip), atau **Video presentasi**: satu MP4 dengan slide judul, transisi pudar, dan editan video. **Ekspor video** biasa tidak membawa editan video.
10. Di timeline, **Potong** di dua titik, klik potongannya, lalu `Delete` untuk menghapusnya. Buka tab **Edit** untuk membekukan, slow motion, zoom, dan voiceover; hasilnya diekspor lewat **Ekspor video** di tab itu.

Logo tim untuk PDF dipilih di **Tim dan pemain**.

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
| `Delete` | Hapus yang dipilih: klip, potongan video, atau frame beku |
| `Ctrl+C` / `Ctrl+V` | Salin klip, tempel di posisi video |
| `Ctrl+B` | Potong video di garis (klip dipotong lewat klik kanan) |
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
| `src/ReknoSport.Interop` | Impor/ekspor event: XML, JSON, CSV |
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
- Installer belum ditandatangani.
- Antrean ekspor tidak disimpan; menutup aplikasi membatalkan ekspor yang berjalan.
- Belum ada: proxy video, bahasa Inggris, musik latar, perbandingan antar pertandingan, tombol tertaut.
- Voiceover dengan mikrofon asli, pratinjau zoom saat video berjalan, klik dan seret di timeline, dan `Ctrl+S` belum diuji manual.
- Tag di bagian video yang dihapus tidak tampil di timeline, tetapi tetap ada di daftar event dan statistik.

## Rencana berikutnya (usulan)

Urutan menurut manfaat untuk analis; belum dikerjakan.

1. **Multi-kamera:** dua video disinkronkan, pindah sudut di momen yang sama.
2. **Live tagging (v2.0 di [prd.md](prd.md)).**
