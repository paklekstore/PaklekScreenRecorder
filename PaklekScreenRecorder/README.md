# Paklek Screen Recorder

Aplikasi perekam layar desktop Windows (.NET 8 WinForms) berbasis **FFmpeg (gdigrab)** dengan antarmuka studio gelap modern, ikon vektor GDI+, kontrol jeda/lanjut proses, webcam *Green Screen*, dan sorotan kursor (*Mouse Cursor Highlight*) lengkap dengan efek klik ripple.

## Fitur Utama

- **Installer Windows Resmi (.exe)** — Bukan lagi portabel! Dilengkapi skrip **Inno Setup 6** untuk membuat `PaklekScreenRecorder-Setup-v1.0.0.exe` lengkap dengan pilihan lokasi instalasi, pintasan *Start Menu* & *Desktop*, serta *Uninstaller* di Windows Settings.
- **Ikon Aplikasi Mudah Diganti** — Cukup ganti `assets/app.ico` dan aplikasi otomatis memakainya di file `.exe`, titlebar, taskbar, installer, dan *Add/Remove Programs*.
- **Pemilihan Monitor Fleksibel** — Rekam layar utama, monitor sekunder, atau seluruh *Virtual Desktop*.
- **Input Audio Mikrofon** — Deteksi otomatis perangkat audio Windows (*DirectShow*) dan rekam suara dalam AAC 192 kbps.
- **Webcam Mengambang + Green Screen (Chroma Key)** — Overlay kamera *TopMost* yang bisa digeser saat merekam, mendukung bentuk **Tanpa Bingkai / Kotak / Bulat**, opsi sembunyikan bingkai tepi, serta penghapusan background *Green Screen* (*per-pixel alpha*) agar hanya pembicara yang tampil di atas layar utama.
- **Pratinjau Live Komposit** — Cek tampilan layar terpilih, webcam (*Green Screen*, bentuk, bingkai), sorotan kursor, serta HUD status secara langsung sebelum merekam, dan geser posisi webcam langsung dari pratinjau.
- **Kualitas Video MP4 (H.264)** — Pilihan frame rate 15, 24, 30, hingga 60 FPS tanpa watermark.
- **Pengaturan Tersimpan Otomatis** — Semua konfigurasi disimpan otomatis di `%AppData%\PaklekScreenRecorder\settings.json`, sehingga tetap aman saat aplikasi di-upgrade.

## Struktur Repositori

```text
PaklekScreenRecorder/
├── assets/
│   ├── app.ico                        # Ikon aplikasi multi-resolusi (16–256px)
│   ├── icon.svg                       # Sumber ikon vektor
│   └── icon-512.png                   # Ikon resolusi tinggi untuk README / rilis
├── installer/
│   └── PaklekScreenRecorder.iss       # Skrip Inno Setup 6 (membuat Setup .exe)
├── .github/workflows/
│   └── build-windows.yml              # Build otomatis installer di GitHub Actions
├── build-installer.bat                # Script 1-klik build installer di Windows
├── MainForm.cs                        # Form utama, kontrol kustom, live preview & overlay
├── Program.cs                         # Entry point aplikasi WinForms
├── PaklekScreenRecorder.csproj
├── .gitignore
└── README.md
```

## Cara Mengganti Ikon Aplikasi

1. Siapkan gambar logo baru (format PNG/JPG/SVG persegi, disarankan minimal 512×512 px).
2. Anda bisa menggantinya langsung dari panel **Paket Ikon Aplikasi** di halaman pratinjau web lalu unduh `app.ico` (otomatis multi-resolusi 16, 32, 48, 256 px).
3. Timpa file `assets/app.ico`, lalu jalankan ulang `build-installer.bat` — ikon baru otomatis diterapkan ke aplikasi, shortcut, taskbar, dan installer.

## Cara Membuat Installer Windows (.exe) — Bukan Portabel

1. Pastikan **.NET 8 SDK** (Windows) dan **[Inno Setup 6](https://jrsoftware.org/isdl.php)** (gratis) sudah terpasang.
2. Unduh `ffmpeg.exe` (build Windows statis dari [gyan.dev](https://www.gyan.dev/ffmpeg/builds/) atau [BtbN](https://github.com/BtbN/FFmpeg-Builds/releases)), lalu letakkan di folder utama proyek sejajar dengan `build-installer.bat`.
3. Klik dua kali **`build-installer.bat`** (mode *self-contained* sudah aktif, jadi komputer tujuan tidak perlu install .NET 8 terpisah).
4. File installer jadi di `dist-installer/PaklekScreenRecorder-Setup-v1.0.0.exe`. Siap dibagikan dan diinstal layaknya aplikasi Windows lainnya!

## Build Otomatis via GitHub Actions

Push folder ini ke GitHub, buka tab **Actions** → pilih workflow **Build Windows App & Installer** → unduh artefak `PaklekScreenRecorder-Setup-win-x64`.

> Catatan: Karena `ffmpeg.exe` tidak di-commit ke GitHub (ukurannya besar), letakkan `ffmpeg.exe` ke folder instalasi aplikasi setelah install jika menggunakan hasil build dari GitHub Actions, atau gunakan `build-installer.bat` di komputer lokal agar `ffmpeg.exe` ikut terbungkus ke dalam installer.

## Lisensi

Proyek ini dirilis di bawah lisensi MIT. Silakan gunakan, modifikasi, dan kembangkan lebih lanjut.
