# Panduan uji Rekno Sport 0.16.0

## Pasang

Jalankan `ReknoSport-Setup.exe`, atau ekstrak `ReknoSport-Portable.zip` lalu buka `Rekno Sport` di dalamnya.
Installer belum bertanda tangan, jadi Windows SmartScreen akan memperingatkan: **More info → Run anyway**.

## A. Coba cepat dengan data contoh (sekitar 10 menit)

- [ ] Klik **Isi data contoh**, tunggu, lalu buka pertandingannya
- [ ] Video berputar (`Space`), bisa maju mundur (panah)
- [ ] Tag beberapa kejadian lewat tombol atau hotkey, coba `Ctrl+Z`
- [ ] Double-klik event "Gol" di **Daftar event**, buka tab **Detail**: ada satu gambar
- [ ] Jeda di dalam sebuah event, tekan `F2`, coba semua alat gambar, **Simpan gambar**
- [ ] Di editor, **Simpan PNG** lalu buka file-nya
- [ ] **Playlist** → **Tambah hasil filter** → **Presentasi**: video berhenti saat ada gambar
- [ ] **Ekspor video** dengan "Sertakan gambar", putar hasilnya
- [ ] **Statistik** → PDF dan XLSX, buka keduanya

Catatan: playlist menyimpan salinan. Gambar yang dibuat setelah klip masuk playlist tidak ikut; buang klipnya lalu tambahkan lagi.

## B. Rekaman pertandingan asli (yang paling penting)

- [ ] **Pertandingan baru** → tambah video babak 1 dan 2
- [ ] Video bisa diputar (catat format kalau gagal, misalnya MKV)
- [ ] Lompat ke menit mana pun terasa cepat atau lambat?
- [ ] Set **Kickoff 1** dan **Kickoff 2**, menit di daftar event benar
- [ ] Tag satu babak penuh. Ada tombol yang merepotkan?
- [ ] Gambar di satu momen, lalu ekspor: posisi gambar sama dengan di editor?
- [ ] Frame di editor sama dengan momen saat tombol Gambar ditekan?
- [ ] Ekspor playlist panjang: berapa lama, suaranya sinkron?

## C. Cincin mengikuti pemain (baru)

- [ ] Data contoh: putar event "Gol": setelah berhenti, cincin bergerak bersama empat pemain
- [ ] Rekaman asli: tandai event, jeda, `F2`, pakai **Formasi** di kaki 2-4 pemain, pilih **lalu ikuti pemain 5 dtk**, simpan
- [ ] Tunggu "Pelacakan selesai", lalu putar. Cincin lepas dari pemain? Catat menit dan situasinya
- [ ] Coba saat pemain saling silang dan saat kamera bergeser
- [ ] Ekspor klip itu: gerak cincin sama dengan di aplikasi?
- [ ] **Jejak gerak** dan ekspor 2160p

## D. Efek telestrasi (baru)

- [ ] Jeda di mana saja, tekan `F2` (tidak perlu menandai event dulu)
- [ ] Coba **Cakram, Sorot cahaya, Zona pemain, Panah tebal, Lari, Formasi**
- [ ] **Di belakang pemain**: kaki dan badan pemain tampil di atas grafis? Catat bila ada bagian yang bocor
- [ ] **Animasi masuk**: cek di **Presentasi** dan hasil ekspor

## E. Zona dan tulisan (baru)

- [ ] **Zona warna** dan **Zona arsir** di 3-6 pemain: bentuk dan arsirannya rapi?
- [ ] **Teks lapangan**: isi teks, seret garis alas sejajar garis lapangan
- [ ] **Keterangan** di bagian bawah, **Sorot kaki** di pemain lawan
- [ ] Zona dengan **lalu ikuti pemain**: tiap sudut ikut pemainnya?

## F. Koreksi pelacakan dan kalibrasi lapangan (baru)

- [ ] Di tab **Detail**, klik **Koreksi** pada gambar yang mengikuti pemain
- [ ] Geser slider sampai cincin lepas, seret bulatannya ke pemain yang benar, tunggu, putar lagi
- [ ] Di editor gambar: **Kalibrasi**, klik 4 sudut kotak penalti sesuai petunjuk. Garis biru pas dengan lapangan?
- [ ] **Garis offside** dan **Jarak**: angkanya masuk akal?
- [ ] Nyalakan **Kecepatan pemain**, ikuti 5 dtk, saat kamera bergeser: angkanya wajar?

## Kalau ada masalah

Kirim: langkahnya, screenshot, dan `log.txt` (menu **Lainnya → Buka folder data**).

## G. Hapus dan seret di timeline

1. Seret petak kode (misalnya **Tembakan**) dari panel kanan ke timeline. Garis kuning menunjukkan waktu jatuhnya; lepas, klipnya muncul di baris kode itu.
2. Klik klip lalu tekan `Delete`. `Ctrl+Z` mengembalikan.
3. Klik kanan klip atau nama baris: **Hapus klip ini** atau **Hapus semua klip** di baris itu.

## H. Salin, catatan, potong, bekukan, Excel/JSON

1. Klik kanan klip: **Salin**, **Tambah catatan…**. Geser playhead, tekan `Ctrl+V`. Klip bercatatan punya lipatan putih di pojok; arahkan kursor untuk membacanya.
2. Tekan `Ctrl+B` di dua tempat, klik bagian di tengah strip video, lalu **Buang bagian ini**. Putar: bagian itu dilompati.
3. Tekan `Ctrl+F`, atur lama beku 2-30 detik di tab **Edit**. Putar dari sebelum titik itu: gambar berhenti selama waktu tersebut.
4. Tab **Edit**, **Ekspor video**. Periksa hasilnya: bagian yang dibuang tidak ada, frame beku sesuai lamanya.
5. **Lainnya**: ekspor lalu impor lagi Excel dan JSON. Excel buatan sendiri cukup berkolom `Kode`, `Mulai`, `Selesai` (detik atau `mm:ss`).

## I. Slow motion, zoom, voiceover

1. Klik bagian di strip video, tab **Edit**, pilih `0,5x`. Atau **Perlambat 5 detik dari sini**. Putar: bagian itu melambat.
2. **Zoom di sini**, klik titik di video. Putar dari sedikit sebelumnya: gambar membesar halus, tahan 3 detik, lalu kembali. Ubah besarnya lewat slider.
3. **Rekam voiceover**, bicara sambil video berjalan, lalu **Berhenti merekam**. Putar ulang: suara terdengar dan suara asli mengecil. Bila mikrofon tidak jalan, periksa izin mikrofon di Windows.
4. **Ekspor video**: periksa slow motion, zoom, dan apakah suara pas dengan gambarnya.

## J. Paket proyek dan Urungkan editan

1. Di layar awal, pilih pertandingan lalu **Ekspor proyek**, jawab **Ya** untuk menyertakan video.
2. Pindahkan file `.zip` ke laptop lain (atau pakai di laptop yang sama), lalu **Impor proyek**. Masuknya sebagai pertandingan baru; tag, gambar, playlist, potongan, dan rekaman suara harus ikut.
3. Ulangi dengan jawaban **Tidak**. Di laptop lain, aplikasi akan meminta lokasi video.
4. Potong, buang satu bagian, bekukan, lalu tekan `Ctrl+Z` berkali-kali dan `Ctrl+Y`. Urutannya harus sama dengan urutan kerja, termasuk tag.
5. Hapus rekaman suara, lalu `Ctrl+Z`: rekamannya harus kembali.

## K. Video presentasi

1. Buka **Playlist**, isi beberapa klip, lalu klik **Video presentasi**.
2. Periksa judul dan keterangan, lalu **Buat video**.
3. Tonton hasilnya: slide pembuka, slide tiap klip, transisi pudar, dan klipnya.
4. Beri slow motion, zoom, atau rekam suara di salah satu klip dari tab **Edit**, lalu buat lagi. Semuanya harus ikut.
5. Coba **Batal** saat sedang dibuat.

## L. Simpan, statistik per panel, dan toolbar timeline

- [ ] `Ctrl+S` atau tombol **Simpan** (juga saat mengetik catatan). File ada di `Dokumen\Rekno Sport\Proyek`
- [ ] **Statistik**: di tiap panel coba **Template**, isi di Excel, **Impor**, lalu **Ekspor** ke Excel dan JSON
- [ ] Matikan **Tampilkan data impor**: angka dari tag kembali
- [ ] Seret garis putih di timeline, lalu **Potong**, **Hapus kiri**, **Hapus kanan**, **Hapus**, dan `Ctrl+Z`
- [ ] Ulangi dengan satu klip dipilih: yang dipotong klipnya, bukan videonya

## M. Hapus potongan, catatan, format data, dua tim, lineup, klip pemain

1. Potong video di dua tempat, klik potongan tengah, tekan **Delete**. Potongan itu hilang dari timeline dan sambungannya bergaris merah. Klik kanan garis merah atau `Ctrl+Z` untuk mengembalikan.
2. Tab **Daftar event**: tombol **Impor** dan **Ekspor** menampilkan daftar format. Coba dengan file asli dari aplikasi yang Anda pakai; format-format ini belum diuji dengan file asli.
3. Klik kanan strip video, **Tambah catatan momen…**. Lihat hasilnya di tab **Catatan**.
4. **Statistik**: Matrix, Ringkasan, Peta, dan Template menampilkan dua tim.
5. **Lineup**: Template, isi, lalu Impor. Atau **Tambah pemain** satu per satu.
6. Pilih klip di timeline, klik nama pemain di bawahnya (atau seret nama ke klip). Buka tab **Klip pemain**, klik pemain, lalu **Putar semua** atau **Ekspor video pemain**.

## N. Pemain saat tagging, laporan pemain, pembaruan

1. Tab **Kode**: klik satu atau dua nomor pemain, lalu tekan kode. Tag tertaut ke pemain itu dan pilihan kosong lagi.
2. Tab **Klip pemain**: pilih pemain, **Laporan PDF**. Buka PDF-nya dan periksa ringkasan, peta, dan daftar klip.
3. Pembaruan: pasang 0.15.0 manual. Mulai rilis berikutnya, muncul bilah **Perbarui sekarang** di layar awal.

## O. Salinan ringan, peta gawang, bandingkan

1. Buka rekaman pertandingan penuh, klik **Buat salinan ringan** di bawah video, sebelah kanan. Tunggu sampai 100%, lalu geser-geser timeline dan bandingkan dengan **Pakai file asli**. Catat lama pembuatannya.
2. Pilih sebuah tembakan, tab **Detail**, klik arahnya di gawang (klik di luar bingkai bila melenceng). Buka **Statistik**, tab **Peta gawang**.
3. Setelah ada minimal dua pertandingan bertag, layar awal, **Bandingkan**. Pilih baris untuk grafiknya, ganti ke **Lawan**, saring satu tim lawan, lalu **Ekspor**.

## P. Edit statistik, pass map, cek pembaruan

1. **Statistik**, tab **Matrix**: kedua tim tampil, kode tanpa tag bernilai 0. Klik **Edit**, ubah angka (klik dua kali di sel), **Simpan**. **Hapus edit/impor** mengembalikan hitungan dari tag. Ulangi di **Ringkasan**.
2. Tab **Pass map**: pilih tim dan pemain, klik titik awal lalu tujuan. Klik kanan panah untuk memilih, ubah hasil, **Gambar ulang**, atau **Hapus**. Coba **Ekspor** lalu **Impor**.
3. Menu **Lainnya**, **Cek pembaruan**.

Hasil edit tabel hanya berlaku di panel Statistik dan ekspor panelnya; Laporan PDF dan XLSX tetap dihitung dari tag.
