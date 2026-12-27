# Rekno Sport

Potongan pertama milestone M1 dari `prd.md`.

## Menjalankan (Windows 10/11, .NET 10 SDK)

```powershell
dotnet test tests/ReknoSport.Tests
dotnet run --project src/ReknoSport.App
```

Data tag disimpan di `<nama video>.rekno.json` di samping file video.

## Sudah ada
- Template sepak bola dengan hotkey; tag instan dan kontinu; grup eksklusif
- Undo/redo, hapus, label Berhasil/Gagal, tim Kita/Lawan
- Kickoff babak 1 dan 2 untuk menit pertandingan
- Catatan, favorit, good/bad, label sisi, ganti kode, edit waktu, geser massal
- Filter kode, tim, hasil, babak, favorit; kecepatan 0,25x-4x
- Impor/ekspor template tombol (JSON berversi, hotkey bentrok ditolak); disalin per video
- Simpan otomatis ke file JSON
- Ekspor XML bergaya Sportscode dan CSV

## Belum ada
- Editor template di dalam aplikasi, database tim dan pemain, susunan pemain
- Timeline multitrack, filter pemain dan menit di UI, lokasi di diagram lapangan, matrix, statistik, PDF, XLSX
- Telestrasi, playlist, ekspor video, impor XML di UI
- Satu proyek dengan beberapa file video (saat ini satu file proyek per video)

## Penyimpangan sementara dari PRD
- Playback memakai `MediaElement` bawaan WPF, bukan FlyleafLib. Frame step hanya perkiraan (40 ms),
  dan codec yang didukung tergantung Windows. Ganti saat spike M0.
- UI memakai code-behind, belum MVVM.
- Penyimpanan memakai file JSON, belum SQLite + EF Core.
