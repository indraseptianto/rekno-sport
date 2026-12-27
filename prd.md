# PRD: Rekno Sport
Aplikasi desktop Windows untuk analisis video sepak bola pascapertandingan.

- Versi dokumen: 1.1
- Tanggal: 26 Desember 2026
- Status: siap direview engineering

## 1. Ringkasan

Rekno Sport membantu analis mengubah rekaman 90 menit menjadi klip bertag, statistik, anotasi taktik, dan paket presentasi untuk pelatih serta pemain. Aplikasi bekerja **offline** di satu PC, dengan semua data dan video tetap di perangkat pengguna.

**Alur inti:** Buat pertandingan → impor video → tagging → review dan filter → gambar taktik → susun playlist → ekspor.

## 2. Hasil Studi Referensi

| Aspek | LiveTag.Pro | Once Sport Analyser | Keputusan Rekno Sport |
|---|---|---|---|
| Tagging | Tag durasi tetap dan tag kontinu, hotkey, tag berlawanan | Mode Single Click dan Continuous, hotkey, label, good/bad/favorit | Ambil semuanya (P0) |
| Statistik | Grafik per tag dan pemain, heatmap, laporan PDF | Dihitung dari tag manual, ekspor XLSX/HTML; tanpa statistik otomatis | Matrix + XLSX + PDF |
| Lokasi di lapangan | Ada (Unlimited) | Lewat label area, tanpa pembagian zona bawaan | Koordinat x/y bawaan (P0) |
| Telestrasi | Efek statis dan dinamis, 2D/3D | Spotlight, garis, area, formasi, freeze, slow motion, keyframe | Set dasar (P0), lanjutan (P1) |
| AI | Tracking pemain, pemetaan lapangan | Deteksi dan tracking pemain, automapper, chroma key | P2 |
| Playlist/montase | Timeline montase, render sampai 4K | Playlist, gabung atau pisah klip | Playlist (P0) |
| Interoperabilitas | Impor XML Wyscout, Sportscode, StatsBomb; ekspor XML | Impor XML/CSV dari beberapa tool; XML-nya sendiri berformat khusus | Ekspor format bergaya Sportscode |
| Live dan cloud | OBS, streaming, cloud berbayar | Live analysis, share link | Di luar cakupan |
| Platform | Windows, macOS, Linux | Windows, macOS, Linux | Windows saja |

**Harga pembanding** (dilihat 26 Des 2026):
- LiveTag.Pro, tagihan tahunan: Lite €187, Unlimited €347; Cloud €49/bulan tambahan.
- Once Analyser, belum termasuk pajak, dikutip dari sumber pihak ketiga: Basic €12, Pro €36, Elite €72 per bulan.

**Peluang pembeda**
1. Antarmuka Bahasa Indonesia dan template sepak bola siap pakai (dukungan Bahasa Indonesia di kedua produk referensi belum diverifikasi).
2. Lokasi kejadian di lapangan tersedia sejak versi pertama.
3. Data tidak terkunci: ekspor XML bergaya Sportscode, CSV, dan XLSX.
4. Berjalan offline tanpa paket cloud tambahan.

## 3. Pengguna

| Persona | Kebutuhan utama | Ukuran berhasil |
|---|---|---|
| Analis klub/akademi (utama) | Breakdown cepat dan konsisten | Laporan selesai di hari yang sama |
| Pelatih kepala/asisten | Klip per tema untuk rapat tim | Menemukan momen dalam hitungan detik |
| Pemain | Video berisi aksinya sendiri | Menerima file MP4 per pemain |

## 4. Tujuan dan Non-Tujuan

**Tujuan v1.0**
- Analis dapat menyelesaikan satu pertandingan penuh tanpa tool tambahan.
- Tagging bisa dilakukan penuh dari keyboard.
- Semua klip dan statistik dapat ditelusuri balik ke detik videonya.

**Non-tujuan v1.0:** live capture dan live tagging (masuk v2.0), streaming, cloud dan kolaborasi real-time, aplikasi mobile, tampilan virtual 3D, papan taktik animasi, statistik otomatis dari video, olahraga selain sepak bola.

**Metrik keberhasilan (beta, target awal)**
- ≥ 80% pengguna beta menyelesaikan breakdown pertandingan pertamanya.
- Median waktu dari impor video sampai tag pertama < 5 menit.
- Sesi bebas crash ≥ 99,5%.
- Nol kejadian kehilangan data tag.

## 5. Kebutuhan Fungsional

Prioritas: **P0** wajib di v1.0, **P1** di v1.1, **P2** di v1.2.

### 5.1 Proyek dan Pertandingan

| ID | Kebutuhan | Prio | Kriteria terima |
|---|---|---|---|
| PRJ-01 | Buat pertandingan: tim, kompetisi, tanggal, skor, venue | P0 | Tersimpan dan bisa dicari |
| PRJ-02 | Database tim dan pemain (nama, nomor, posisi), impor CSV | P0 | Impor 30 pemain sekali jalan |
| PRJ-03 | Susunan pemain per pertandingan: starter, cadangan, pergantian | P0 | Pemain aktif sesuai menit |
| PRJ-04 | Impor MP4, MOV, MKV; beberapa file per pertandingan | P0 | Babak 1 dan 2 terpisah berjalan dalam satu proyek |
| PRJ-05 | Sinkronisasi jam pertandingan: tandai kickoff tiap babak | P0 | Menit pertandingan tampil benar di setiap event |
| PRJ-06 | Relink video yang dipindah | P0 | Tag tetap utuh |
| PRJ-07 | Buat proxy untuk video berat | P1 | Waktu tag identik antara proxy dan asli |
| PRJ-08 | Ekspor dan impor paket proyek (.zip, opsi sertakan video) | P1 | Terbuka di PC lain |

### 5.2 Panel Kode (Template Tagging)

| ID | Kebutuhan | Prio | Kriteria terima |
|---|---|---|---|
| COD-01 | Editor tombol: nama, warna, grup, hotkey, visibilitas | P0 | Hotkey bentrok ditolak |
| COD-02 | Mode instan dengan lead/lag detik | P0 | Default 5 detik sebelum, 5 sesudah |
| COD-03 | Mode kontinu (mulai/stop); beberapa rekaman bisa bersamaan | P0 | `Enter` menghentikan semua, `Esc` membatalkan yang terakhir |
| COD-04 | Grup eksklusif: mulai A otomatis menutup B | P0 | Contoh: penguasaan kita/lawan |
| COD-05 | Label deskriptor (hasil, zona, tekanan) | P0 | Banyak label per event |
| COD-06 | Simpan, duplikat, ekspor, impor template | P0 | File JSON berversi |
| COD-07 | Tombol tertaut: satu klik memicu label tambahan | P1 | |

**Template sepak bola bawaan**
- **Menyerang:** Build-up, Progresi, Final Third, Peluang, Tembakan, Gol.
- **Bertahan:** High Press, Mid Block, Low Block, Duel, Intersep.
- **Transisi:** Menyerang ke bertahan, bertahan ke menyerang.
- **Bola mati:** Corner, Free Kick, Throw-in, Penalti, Goal Kick.
- **Label:** Berhasil, Gagal, sisi Kiri/Tengah/Kanan.

### 5.3 Tagging dan Review

| ID | Kebutuhan | Prio | Kriteria terima |
|---|---|---|---|
| TAG-01 | Tag lewat klik atau hotkey, saat video jalan atau pause | P0 | Respons visual < 50 ms |
| TAG-02 | Pasang tim, pemain, label, catatan pada event | P0 | Bisa sebelum atau sesudah tag |
| TAG-03 | Lokasi x/y (dan titik akhir untuk umpan) di diagram lapangan | P0 | Opsional, satu klik per titik |
| TAG-04 | Tandai good, bad, favorit | P0 | Bisa difilter |
| TAG-05 | Edit, ganti kode, hapus, undo/redo | P0 | Undo minimal 50 langkah |
| TAG-06 | Timeline multitrack: satu baris per kode, geser awal/akhir | P0 | Lancar pada 3.000 event |
| TAG-07 | Geser massal waktu event untuk menyamakan video | P0 | Per file video |
| TAG-08 | Kontrol video: kecepatan 0,25x–4x, frame-step, lompat 1 dan 5 detik | P0 | Semua punya hotkey |
| TAG-09 | Filter gabungan: kode, pemain, label, babak, menit, hasil | P0 | Hasil < 500 ms pada 10.000 event |

### 5.4 Statistik dan Laporan

| ID | Kebutuhan | Prio | Kriteria terima |
|---|---|---|---|
| STA-01 | Matrix kode × label/pemain/babak | P0 | Klik sel memutar klipnya |
| STA-02 | Ringkasan tim dan pemain: jumlah, persentase berhasil, durasi | P0 | Cocok dengan jumlah event |
| STA-03 | Peta lokasi event, peta umpan/tembakan, heatmap | P0 | Mengikuti filter aktif |
| STA-04 | Laporan PDF tim dan pemain dengan logo klub | P0 | |
| STA-05 | Ekspor XLSX dan CSV | P0 | Satu baris per event |
| STA-06 | Perbandingan lintas pertandingan | P1 | Minimal 5 pertandingan |

Definisi: persentase berhasil = Berhasil / (Berhasil + Gagal). Event tanpa label hasil tidak dihitung. "Penguasaan" hanya ditampilkan bila kode penguasaan kontinu dipakai.

### 5.5 Telestrasi

Gambar disimpan sebagai data vektor pada event, sehingga video asli tidak diubah.

| ID | Kebutuhan | Prio |
|---|---|---|
| DRW-01 | Panah, garis, lingkaran, highlight pemain, spotlight, area, teks | P0 |
| DRW-02 | Freeze frame dengan durasi yang bisa diatur | P0 |
| DRW-03 | Formasi (garis antarpemain), lensa pembesar, garis bebas | P0 |
| DRW-04 | Simpan screenshot PNG beserta gambar | P0 |
| DRW-05 | Kalibrasi lapangan manual (minimal 4 titik, homografi) | P1 |
| DRW-06 | Garis offside, jarak, dan gambar mengikuti perspektif | P1 |
| DRW-07 | Keyframe, animasi masuk/keluar, slow motion per segmen | P1 |

Kriteria terima P0: posisi dan waktu gambar pada hasil ekspor sama dengan preview (toleransi 1 frame dan 2 piksel pada 1080p).

### 5.6 Playlist dan Ekspor

| ID | Kebutuhan | Prio | Kriteria terima |
|---|---|---|---|
| PLY-01 | Buat playlist, seret klip, ubah urutan, beri catatan | P0 | Klip berupa salinan; event asli aman |
| PLY-02 | Mode presentasi layar penuh, layar kedua | P0 | Gambar ikut tampil |
| EXP-01 | Ekspor MP4 H.264 720p/1080p: gabungan atau terpisah | P0 | Dengan atau tanpa gambar |
| EXP-02 | Teks overlay: nama aksi, pemain, menit, catatan | P0 | Bisa dipilih |
| EXP-03 | Otomatis buat folder per pemain dan per kode | P0 | |
| EXP-04 | Antrean ekspor di latar belakang, bisa dibatalkan | P0 | UI tetap responsif |
| EXP-05 | Transisi, intro/outro, musik, voice-over, 4K | P1 | |

### 5.7 Interoperabilitas

| ID | Kebutuhan | Prio |
|---|---|---|
| IOP-01 | Impor dan ekspor XML bergaya Sportscode | P0 |
| IOP-02 | Impor CSV dengan pemetaan kolom | P1 |
| IOP-03 | Impor data event StatsBomb/Wyscout | P2 |

Struktur target (waktu dalam detik):

```xml
<file>
  <ALL_INSTANCES>
    <instance>
      <ID>1</ID>
      <start>754.20</start>
      <end>764.20</end>
      <code>Build-up</code>
      <label><group>Hasil</group><text>Berhasil</text></label>
    </instance>
  </ALL_INSTANCES>
  <ROWS>
    <row><code>Build-up</code><R>0</R><G>32768</G><B>65535</B></row>
  </ROWS>
</file>
```

Format XML berbeda antar tool dan tidak ada standar bersama. Kompatibilitas wajib diuji dengan file asli dari tool target sebelum diklaim didukung.

### 5.8 AI Berbantuan (P2)

| ID | Kebutuhan | Kriteria terima |
|---|---|---|
| AI-01 | Deteksi pemain untuk snap gambar | Precision dan recall ≥ 0,85 pada set uji internal |
| AI-02 | Gambar mengikuti pemain | Bisa dikoreksi dan dilanjutkan dari frame mana pun |
| AI-03 | Kalibrasi lapangan otomatis | Selalu bisa diperbaiki manual |
| AI-04 | Pemain ditampilkan di atas gambar (segmentasi) | |

Ambang angka adalah target awal; divalidasi dengan footage nyata. AI tidak boleh membuat atau mengubah event tanpa persetujuan analis.

## 6. UX

**Layar utama**
1. **Library:** daftar pertandingan, pencarian, tim, template.
2. **Tagging:** video di tengah, panel kode di kanan, strip pemain di atas, timeline di bawah.
3. **Review:** daftar event, filter, matrix.
4. **Draw:** kanvas, toolbar, timeline gambar, playlist.
5. **Report:** statistik, peta lapangan, ekspor.

**Hotkey default:** `Space` play/pause · `←/→` 5 detik · `↑/↓` 1 detik · `,` `.` satu frame · `Backspace` hapus tag terakhir · `Ctrl+Z/Y` undo/redo. Huruf dan angka lain bebas untuk tombol kode.

Tema gelap default. Hotkey nonaktif saat fokus di kolom teks.

## 7. Arsitektur dan Stack

| Lapisan | Keputusan | Alasan |
|---|---|---|
| Runtime | .NET 10 LTS, C#, x64 | Didukung sampai 14 November 2028 |
| UI | WPF + CommunityToolkit.Mvvm | Matang untuk desktop Windows |
| Playback | FlyleafLib (LGPL-3.0) | FFmpeg + Direct3D 11, frame stepping, overlay |
| Gambar | SkiaSharp | Satu renderer untuk preview dan ekspor |
| Ekspor | FFmpeg shared DLL, build LGPL | Hindari kewajiban GPL |
| Encoder | NVENC / Quick Sync / AMF; fallback Media Foundation | Tanpa libx264 |
| Data | SQLite + EF Core | Offline, satu file per proyek |
| Grafik | ScottPlot | Grafik dan heatmap |
| XLSX / PDF | ClosedXML / PDFsharp-MigraDoc | Lisensi permisif |
| AI | ONNX Runtime lewat Windows ML | Akselerasi lintas GPU |
| Model | RF-DETR ukuran Small/Medium (Apache 2.0) + ByteTrack | Hindari AGPL |
| Instalasi/update | Velopack, installer bertanda tangan digital | Update otomatis, bisa ditunda |
| Log dan uji | Serilog, xUnit | |

### 7.1 Modul

```
ReknoSport.App            UI WPF, ViewModel
ReknoSport.Domain         Match, Event, Template, aturan tagging
ReknoSport.Data           EF Core, migrasi, backup
ReknoSport.Media          playback, seek, proxy
ReknoSport.Render         model gambar, renderer SkiaSharp
ReknoSport.Export         FFmpeg, antrean job
ReknoSport.Interop        XML, CSV, XLSX, PDF
ReknoSport.Vision  (P2)   deteksi, tracking, kalibrasi
```

`Domain` tidak bergantung pada UI atau media agar aturan tagging bisa diuji otomatis.

### 7.2 Pipeline Ekspor

Decode frame → gambar overlay berdasarkan timestamp → encode → gabung audio. Segmen tanpa gambar tetap di-encode ulang agar potongan akurat per frame dan format seragam.

### 7.3 Model Data

```
team(id, name, logo_path)
player(id, team_id, name, shirt_no, position)
match(id, home_team_id, away_team_id, date, competition, venue,
      score_home, score_away, template_snapshot_json)
video(id, match_id, path, proxy_path, duration_ms, fingerprint)
period(id, match_id, video_id, number, kickoff_video_ms, clock_start_ms, end_video_ms)
lineup(id, match_id, player_id, is_starter, on_minute, off_minute)
code(id, match_id, name, group_name, color, mode, lead_ms, lag_ms,
     hotkey, exclusive_group, visible)
event(id, match_id, video_id, code_id, team_id, start_ms, end_ms,
      x, y, end_x, end_y, rating, is_favorite, note, created_at, updated_at)
event_player(event_id, player_id)
label(id, match_id, group_name, name)
event_label(event_id, label_id)
drawing(id, owner_type, owner_id, type, start_ms, end_ms, geometry_json, style_json)
playlist(id, match_id, name, sort_order)
playlist_item(id, playlist_id, source_event_id, video_id, start_ms, end_ms,
              title, note, sort_order)
calibration(id, video_id, time_ms, homography_json)
```

Aturan:
- ID memakai UUID agar proyek bisa digabung.
- Waktu disimpan sebagai milidetik dari timestamp video (PTS), bukan nomor frame, karena rekaman ponsel sering memakai frame rate variabel.
- Koordinat lapangan dinormalisasi 0–1, arah serang tim dianalisis selalu ke kanan.
- Koordinat gambar dinormalisasi terhadap ukuran frame.
- Template disalin ke pertandingan, sehingga mengubah template tidak mengubah data lama.
- Item playlist menyalin rentang waktu dan gambar milik event.

## 8. Kebutuhan Non-Fungsional

| Area | Target |
|---|---|
| OS | Windows 11 (utama), Windows 10 22H2 (best effort) |
| Minimum | CPU 4 thread, RAM 8 GB, GPU Direct3D 11, SSD disarankan |
| Rekomendasi | 8 thread, RAM 16 GB, GPU diskret untuk AI |
| Seek | < 300 ms pada 1080p H.264 di PC rekomendasi |
| Buka proyek | < 3 detik untuk 3.000 event |
| Ekspor | Playlist 10 menit 1080p selesai ≤ 10 menit dengan encoder hardware |
| Keandalan | Setiap tag langsung di-commit (SQLite WAL); backup otomatis harian, simpan 7 |
| Bahasa | Indonesia (default), Inggris |
| Privasi | Tanpa unggah video; telemetri dan laporan crash hanya dengan izin |

## 9. Lisensi dan Kepatuhan

- FFmpeg di-build tanpa `--enable-gpl` dan `--enable-nonfree`, di-link dinamis, disertai atribusi dan source code. FlyleafLib menyarankan build FFmpeg yang sudah ditambal: cek lisensi build tersebut, atau build sendiri versi LGPL dengan tambalan yang sama.
- FlyleafLib (LGPL-3.0): tetap sebagai DLL terpisah yang dapat diganti.
- Paten codec (H.264/AAC) perlu review hukum sebelum rilis komersial.
- Model AI dan bobotnya dicek lisensinya satu per satu. Ultralytics YOLO tidak dipakai karena AGPL-3.0 atau lisensi Enterprise berbayar.
- Pengguna bertanggung jawab atas hak pakai rekaman; tampilkan pernyataan ini saat impor pertama.
- Data pemain junior diperlakukan sebagai data pribadi; sediakan hapus permanen. Kepatuhan UU PDP perlu direview.
- Jangan meniru nama, ikon, tata letak khas, atau aset produk referensi.

## 10. Roadmap

| Milestone | Isi | Syarat lulus |
|---|---|---|
| M0 Spike teknis | Playback + overlay + ekspor satu klip beranotasi | Gambar di ekspor sama dengan preview; seek memenuhi target |
| M1 Tagging | PRJ, COD, TAG (P0) | Satu pertandingan penuh ditag tanpa kehilangan data |
| M2 Analisis | STA, playlist, ekspor, XML | Analis beta menghasilkan laporan utuh |
| M3 v1.0 | Telestrasi P0, installer, stabilisasi | Seluruh P0 lulus uji |
| v1.1 | P1: kalibrasi, keyframe, lintas pertandingan | |
| v1.2 | P2: AI | Ambang akurasi tercapai |
| v2.0 | Live tagging: menandai event saat pertandingan berlangsung dari sumber video langsung, sambil direkam | Satu pertandingan ditag live tanpa kehilangan tag maupun rekaman |

**Gerbang M0:** bila overlay di atas FlyleafLib tidak memenuhi akurasi atau performa, ganti dengan compositor Direct3D 11 sendiri yang menerima frame dari decoder.

## 11. Strategi Pengujian

- **Unit:** aturan tagging (lead/lag, grup eksklusif, batas video), perhitungan statistik, konversi waktu dan koordinat.
- **Integrasi:** migrasi database, round-trip XML/CSV, ekspor terhadap frame referensi.
- **Korpus video:** 25/30/50/60 fps, VFR, H.264/H.265, file terpotong, resolusi campuran.
- **Ketahanan:** matikan proses saat tagging dan ekspor, lalu verifikasi data.
- **UAT:** 3–5 analis memakai rekaman pertandingan mereka sendiri.

## 12. Risiko

| Risiko | Dampak | Mitigasi |
|---|---|---|
| Overlay dan sinkronisasi frame sulit | Telestrasi tidak akurat | Spike M0 |
| Kualitas rekaman amatir rendah | AI gagal | Semua fungsi inti tanpa AI |
| Encoder berbeda antar PC | Ekspor gagal | Deteksi saat start, fallback, matriks uji GPU |
| Windows edisi N tanpa Media Foundation | Fallback encoder tidak ada | Deteksi dan minta Media Feature Pack |
| Cakupan melebar mengejar kompetitor | Rilis mundur | Patuhi P0; live tagging baru di v2.0 |

## 13. Asumsi dan Keputusan Terbuka

**Asumsi**
- Satu pengguna per PC, rekaman sudah tersedia (kamera sendiri, drone, atau file siaran).
- Fokus sepak bola 11 lawan 11.
- Target awal klub dan akademi di Indonesia.

**Sudah diputuskan**
- Nama produk: Rekno Sport.
- Live tagging masuk v2.0. Detail sumber video (capture card, kamera jaringan) ditentukan saat perencanaan v2.

**Perlu keputusan pemilik produk**
1. Model harga (usulan: lisensi tahunan per perangkat, aktivasi offline dengan masa tenggang).

## 14. Referensi

Halaman Help Once Sport hanya dibaca sebagian (telestrasi, tagging, ekspor, playlist, tracking, sebagian penyimpanan). Dari Help LiveTag.Pro dibaca indeks serta artikel pembuatan tag dan statistik.

- https://livetag.pro/en
- https://livetag.pro/en/pricing
- https://livetag.pro/en/requirements
- https://help.livetag.pro/
- https://once.sport/help/
- https://enlyo.com/compare/dartfish-alternatives (harga Once)
- https://github.com/SuRGeoNix/Flyleaf
- https://www.ffmpeg.org/legal.html
- https://dotnet.microsoft.com/platform/support/policy/dotnet-core
- https://learn.microsoft.com/en-us/windows/ai/new-windows-ml/webgpu-ep
- https://roboflow.com/blog/apache-2-rf-detr-vs-agpl
- https://ultralytics.com/licenses
