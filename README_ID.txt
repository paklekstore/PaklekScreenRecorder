PAKLEK SCREEN RECORDER - PAKET BUILD PORTABLE
=============================================

Target:
- Windows 10 64-bit
- Aplikasi portable (self-contained .NET)
- Rekam seluruh desktop ke MP4 menggunakan FFmpeg
- Tanpa watermark

PENTING:
Paket ini adalah SOURCE + AUTOMATIC BUILD WORKFLOW, belum file EXE final.
Build Windows dilakukan otomatis oleh GitHub Actions agar pengguna tidak perlu
memasang Qt, Visual Studio, .NET SDK, atau FFmpeg di laptop.

FITUR VERSI AWAL
- Rekam seluruh layar (desktop)
- Pilihan FPS 15 / 24 / 30 / 60
- Pilih folder output
- Start, Pause/Resume, Stop
- Simpan MP4 (H.264)
- FFmpeg disertakan dalam paket hasil build

CARA MENDAPATKAN EXE
1. Buat repository GitHub baru bernama PaklekScreenRecorder.
2. Upload seluruh isi folder paket ini ke repository tersebut.
3. Buka tab Actions.
4. Pilih workflow "Build Portable Windows".
5. Klik Run workflow.
6. Setelah selesai, buka hasil run dan unduh artifact:
   PaklekScreenRecorder-Portable-Windows-x64.zip
7. Ekstrak ZIP di Windows 10, lalu jalankan PaklekScreenRecorder.exe.

Tidak perlu memasang Qt atau compiler pada komputer yang menjalankan aplikasi.

CATATAN FITUR
Versi awal ini merekam seluruh desktop. Audio sistem, mikrofon, webcam,
game capture, area selection, drawing, dan screenshot akan ditambahkan
bertahap setelah perekaman dasar diuji.

LISENSI / DISTRIBUSI
Aplikasi ini adalah implementasi baru dan tidak memodifikasi Bandicam.
FFmpeg memiliki lisensi tersendiri; workflow menggunakan build FFmpeg
GPL dari Gyan.dev. Sebelum distribusi publik/komersial, tinjau kewajiban
lisensi FFmpeg dan .NET serta sertakan notices yang sesuai.
