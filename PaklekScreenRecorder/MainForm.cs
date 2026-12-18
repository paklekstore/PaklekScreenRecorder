using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PaklekScreenRecorder;

public sealed class MainForm : Form
{
    [DllImport("ntdll.dll")] private static extern int NtSuspendProcess(IntPtr processHandle);
    [DllImport("ntdll.dll")] private static extern int NtResumeProcess(IntPtr processHandle);

    private readonly Panel content = new();
    private readonly Label pageTitle = new();
    private readonly Label pageSubtitle = new();
    private readonly Label statusBadge = new();
    private readonly Label fileLabel = new();
    private readonly Button recordButton = new();
    private readonly Button pauseButton = new();
    private readonly Button stopButton = new();

    private readonly ComboBox monitorBox = new();
    private readonly ComboBox fpsBox = new();
    private readonly TextBox folderBox = new();
    private readonly CheckBox highlightCheck = new();
    private readonly TrackBar opacityTrack = new();
    private readonly TrackBar sizeTrack = new();
    private readonly Label opacityValue = new();
    private readonly Label sizeValue = new();
    private readonly Button colorButton = new();

    private readonly Button navHome = new();
    private readonly Button navScreen = new();
    private readonly Button navMouse = new();
    private readonly Button navOutput = new();

    private Process? recorder;
    private CursorOverlay? cursorOverlay;
    private bool paused;
    private string outputFile = "";
    private Color highlightColor = Color.FromArgb(255, 205, 55);
    private string currentPage = "home";

    private static readonly Color Bg = Color.FromArgb(13, 17, 25);
    private static readonly Color Sidebar = Color.FromArgb(17, 23, 33);
    private static readonly Color Card = Color.FromArgb(24, 32, 45);
    private static readonly Color CardAlt = Color.FromArgb(30, 40, 55);
    private static readonly Color Line = Color.FromArgb(43, 54, 71);
    private static readonly Color MainText = Color.FromArgb(239, 244, 250);
    private static readonly Color Muted = Color.FromArgb(145, 159, 179);
    private static readonly Color Blue = Color.FromArgb(72, 133, 255);
    private static readonly Color Red = Color.FromArgb(226, 69, 83);
    private static readonly Color Green = Color.FromArgb(54, 194, 137);

    public MainForm()
    {
        Text = "Paklek Screen Recorder";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1000, 720);
        Size = new Size(1240, 820);
        BackColor = Bg;
        ForeColor = MainText;
        Font = new Font("Segoe UI", 9.5F);
        DoubleBuffered = true;

        BuildShell();
        RefreshMonitorList();
        ShowPage("home");

        FormClosing += (_, _) =>
        {
            StopCursorOverlay();
            if (recorder is { HasExited: false }) StopRecording();
        };
    }

    private void BuildShell()
    {
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 226, BackColor = Sidebar, Padding = new Padding(16, 18, 16, 14) };
        var brandMark = new Panel { Location = new Point(16, 20), Size = new Size(38, 38), BackColor = Blue };
        brandMark.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var f = new Font("Segoe UI", 16, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, "P", f, new Rectangle(0, 1, 38, 36), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        };
        sidebar.Controls.Add(brandMark);
        AddLabel(sidebar, "PAKLEK", 64, 20, 130, 20, 11, true, MainText);
        AddLabel(sidebar, "SCREEN RECORDER", 64, 40, 145, 18, 7.5F, true, Muted);

        var divider = new Panel { Location = new Point(16, 78), Size = new Size(194, 1), BackColor = Line };
        sidebar.Controls.Add(divider);
        AddLabel(sidebar, "WORKSPACE", 18, 98, 180, 18, 7.5F, true, Muted);

        ConfigureNav(navHome, "⌂   Dashboard", 126, "home");
        ConfigureNav(navScreen, "▣   Pengaturan Layar", 174, "screen");
        ConfigureNav(navMouse, "◉   Pengaturan Mouse", 222, "mouse");
        ConfigureNav(navOutput, "▤   Penyimpanan", 270, "output");
        sidebar.Controls.AddRange(new Control[] { navHome, navScreen, navMouse, navOutput });

        var sidebarBottom = new Panel { Dock = DockStyle.Bottom, Height = 72, BackColor = Sidebar };
        var sideLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Line };
        sidebarBottom.Controls.Add(sideLine);
        AddLabel(sidebarBottom, "PAKLEK SCREEN RECORDER", 2, 18, 190, 18, 7.5F, true, Muted);
        AddLabel(sidebarBottom, "Free • No watermark", 2, 38, 190, 18, 8, false, Green);
        sidebar.Controls.Add(sidebarBottom);

        var main = new Panel { Dock = DockStyle.Fill, BackColor = Bg };
        var topbar = new Panel { Dock = DockStyle.Top, Height = 86, BackColor = Bg, Padding = new Padding(30, 16, 30, 10) };
        pageTitle.Font = new Font("Segoe UI", 20, FontStyle.Bold);
        pageTitle.ForeColor = MainText;
        pageTitle.Location = new Point(30, 13);
        pageTitle.AutoSize = true;
        pageSubtitle.Font = new Font("Segoe UI", 9);
        pageSubtitle.ForeColor = Muted;
        pageSubtitle.Location = new Point(32, 48);
        pageSubtitle.AutoSize = true;
        statusBadge.Text = "●  SIAP MEREKAM";
        statusBadge.Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        statusBadge.ForeColor = Green;
        statusBadge.BackColor = Card;
        statusBadge.TextAlign = ContentAlignment.MiddleCenter;
        statusBadge.Size = new Size(150, 32);
        statusBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        statusBadge.Location = new Point(Width - 430, 24);
        topbar.Controls.AddRange(new Control[] { pageTitle, pageSubtitle, statusBadge });
        topbar.Resize += (_, _) => statusBadge.Left = topbar.ClientSize.Width - statusBadge.Width - 2;

        content.Dock = DockStyle.Fill;
        content.BackColor = Bg;
        content.Padding = new Padding(30, 8, 30, 18);
        content.AutoScroll = true;

        var bottom = BuildRecordingBar();
        main.Controls.Add(content);
        main.Controls.Add(bottom);
        main.Controls.Add(topbar);

        Controls.Add(main);
        Controls.Add(sidebar);
    }

    private void ConfigureNav(Button button, string text, int top, string page)
    {
        button.Text = text;
        button.Location = new Point(10, top);
        button.Size = new Size(198, 40);
        button.TextAlign = ContentAlignment.MiddleLeft;
        button.Padding = new Padding(12, 0, 0, 0);
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.BackColor = Sidebar;
        button.ForeColor = Muted;
        button.Font = new Font("Segoe UI", 9.2F, FontStyle.Bold);
        button.Cursor = Cursors.Hand;
        button.Click += (_, _) => ShowPage(page);
    }

    private Panel BuildRecordingBar()
    {
        var bar = new Panel { Dock = DockStyle.Bottom, Height = 104, BackColor = Sidebar, Padding = new Padding(26, 12, 26, 12) };
        var line = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Line };
        bar.Controls.Add(line);

        fileLabel.Text = "Belum ada rekaman pada sesi ini";
        fileLabel.ForeColor = Muted;
        fileLabel.Font = new Font("Segoe UI", 8.5F);
        fileLabel.Location = new Point(26, 20);
        fileLabel.Size = new Size(370, 22);
        fileLabel.AutoEllipsis = true;

        recordButton.Text = "●  MULAI REKAM";
        StyleButton(recordButton, Red, Color.White);
        recordButton.Size = new Size(190, 44);
        recordButton.Location = new Point(420, 18);
        recordButton.Anchor = AnchorStyles.Top;
        recordButton.Click += (_, _) => StartRecording();

        pauseButton.Text = "Ⅱ  JEDA";
        StyleButton(pauseButton, CardAlt, MainText);
        pauseButton.Size = new Size(112, 44);
        pauseButton.Location = new Point(622, 18);
        pauseButton.Enabled = false;
        pauseButton.Anchor = AnchorStyles.Top;
        pauseButton.Click += (_, _) => TogglePause();

        stopButton.Text = "■  STOP";
        StyleButton(stopButton, CardAlt, Muted);
        stopButton.Size = new Size(112, 44);
        stopButton.Location = new Point(746, 18);
        stopButton.Enabled = false;
        stopButton.Anchor = AnchorStyles.Top;
        stopButton.Click += (_, _) => StopRecording();

        bar.Controls.AddRange(new Control[] { fileLabel, recordButton, pauseButton, stopButton });
        bar.Resize += (_, _) =>
        {
            int center = Math.Max(360, (bar.ClientSize.Width - 414) / 2);
            recordButton.Left = center;
            pauseButton.Left = center + 202;
            stopButton.Left = center + 326;
        };
        return bar;
    }

    private void ShowPage(string page)
    {
        currentPage = page;
        content.SuspendLayout();
        content.Controls.Clear();

        foreach (var pair in new[] {
            (navHome, "home"), (navScreen, "screen"), (navMouse, "mouse"), (navOutput, "output")
        })
        {
            bool active = pair.Item2 == page;
            pair.Item1.BackColor = active ? CardAlt : Sidebar;
            pair.Item1.ForeColor = active ? MainText : Muted;
            pair.Item1.FlatAppearance.BorderColor = active ? Blue : Sidebar;
            pair.Item1.FlatAppearance.BorderSize = active ? 1 : 0;
        }

        switch (page)
        {
            case "screen":
                pageTitle.Text = "Pengaturan Layar";
                pageSubtitle.Text = "Pilih monitor dan kualitas video yang ingin direkam.";
                BuildScreenPage();
                break;
            case "mouse":
                pageTitle.Text = "Pengaturan Mouse";
                pageSubtitle.Text = "Atur tampilan kursor agar gerakan dan klik mudah terlihat.";
                BuildMousePage();
                break;
            case "output":
                pageTitle.Text = "Penyimpanan";
                pageSubtitle.Text = "Tentukan lokasi file video hasil rekaman.";
                BuildOutputPage();
                break;
            default:
                pageTitle.Text = "Dashboard";
                pageSubtitle.Text = "Selamat datang di Paklek Screen Recorder.";
                BuildHomePage();
                break;
        }
        content.ResumeLayout();
    }

    private Panel MakeCard(string title, string subtitle, int height = 250)
    {
        var p = new Panel { BackColor = Card, Height = height, Dock = DockStyle.Top, Padding = new Padding(22), Margin = new Padding(0, 0, 0, 16) };
        var h = AddLabel(p, title, 22, 18, 600, 24, 11, true, MainText);
        var s = AddLabel(p, subtitle, 22, 45, 700, 22, 8.7F, false, Muted);
        return p;
    }

    private void BuildHomePage()
    {
        var welcome = new Panel { Dock = DockStyle.Top, Height = 116, BackColor = Card, Padding = new Padding(22) };
        AddLabel(welcome, "Siap membuat rekaman?", 22, 18, 500, 32, 17, true, MainText);
        AddLabel(welcome, "Atur layar, sorotan mouse, dan penyimpanan melalui menu di sebelah kiri.", 22, 57, 760, 24, 9, false, Muted);
        content.Controls.Add(welcome);

        var stats = new TableLayoutPanel { Dock = DockStyle.Top, Height = 132, ColumnCount = 3, Padding = new Padding(0, 14, 0, 14) };
        stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));
        stats.Controls.Add(StatCard("SCREEN CAPTURE", "Monitor pilihan", "▣"), 0, 0);
        stats.Controls.Add(StatCard("MOUSE HIGHLIGHT", highlightCheck.Checked ? "Aktif" : "Nonaktif", "◉"), 1, 0);
        stats.Controls.Add(StatCard("VIDEO FORMAT", "MP4 • H.264", "▤"), 2, 0);
        content.Controls.Add(stats);

        var quick = new Panel { Dock = DockStyle.Top, Height = 150, BackColor = Card };
        AddLabel(quick, "PENGATURAN CEPAT", 22, 18, 300, 22, 10, true, Blue);
        AddLabel(quick, "Layar", 22, 54, 100, 20, 9, true, Muted);
        AddLabel(quick, monitorBox.SelectedItem?.ToString() ?? "Belum dipilih", 22, 77, 550, 24, 10, true, MainText);
        var screenBtn = MakeActionButton("Atur layar", 600, 62, 125);
        screenBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        screenBtn.Click += (_, _) => ShowPage("screen");
        quick.Controls.Add(screenBtn);
        AddLabel(quick, "Mouse", 22, 108, 100, 18, 8.5F, false, Muted);
        AddLabel(quick, $"Sorotan {(highlightCheck.Checked ? "aktif" : "nonaktif")} • {opacityTrack.Value}% opacity • {sizeTrack.Value}px", 100, 106, 470, 22, 9, false, MainText);
        content.Controls.Add(quick);
    }

    private Control StatCard(string heading, string value, string glyph)
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = Card, Margin = new Padding(0, 0, 10, 0) };
        AddLabel(p, glyph, 18, 17, 35, 32, 20, true, Blue);
        AddLabel(p, heading, 62, 17, 220, 20, 8, true, Muted);
        AddLabel(p, value, 18, 63, 250, 28, 12, true, MainText);
        return p;
    }

    private void BuildScreenPage()
    {
        var card = MakeCard("PILIH MONITOR", "Tentukan layar yang akan masuk ke dalam video.", 300);
        AddLabel(card, "Monitor / Display", 22, 90, 250, 22, 9, true, MainText);
        StyleCombo(monitorBox);
        monitorBox.Location = new Point(22, 119);
        monitorBox.Size = new Size(Math.Max(350, content.ClientSize.Width - 100), 38);
        monitorBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        card.Controls.Add(monitorBox);
        AddLabel(card, "Informasi layar", 22, 174, 200, 20, 8.5F, true, Muted);
        var info = AddLabel(card, "Resolusi dan posisi monitor terdeteksi otomatis oleh Windows.", 22, 198, 700, 24, 9, false, Green);
        monitorBox.SelectedIndexChanged += (_, _) =>
        {
            if (monitorBox.SelectedItem is MonitorChoice m)
                info.Text = $"{m.Bounds.Width} × {m.Bounds.Height} px  •  Posisi {m.Bounds.X}, {m.Bounds.Y}";
        };
        if (monitorBox.SelectedItem is MonitorChoice selected)
            info.Text = $"{selected.Bounds.Width} × {selected.Bounds.Height} px  •  Posisi {selected.Bounds.X}, {selected.Bounds.Y}";

        var fps = MakeCard("KUALITAS VIDEO", "Pilih frame rate sesuai kebutuhan rekaman.", 160);
        AddLabel(fps, "Frame rate", 22, 88, 150, 20, 9, true, MainText);
        StyleCombo(fpsBox);
        fpsBox.Items.Clear();
        fpsBox.Items.AddRange(new object[] { "15 FPS", "24 FPS", "30 FPS", "60 FPS" });
        fpsBox.SelectedItem ??= "30 FPS";
        fpsBox.Location = new Point(22, 115);
        fpsBox.Size = new Size(190, 36);
        fps.Controls.Add(fpsBox);
        content.Controls.Add(fps);
        content.Controls.Add(card);
    }

    private void BuildMousePage()
    {
        var card = MakeCard("SOROTAN KURSOR", "Tampilkan lingkaran warna di sekitar pointer selama proses rekaman.", 420);
        highlightCheck.Text = "Aktifkan Mouse Cursor Highlight";
        highlightCheck.Checked = true;
        highlightCheck.AutoSize = true;
        highlightCheck.Location = new Point(22, 91);
        highlightCheck.ForeColor = MainText;
        highlightCheck.BackColor = Color.Transparent;
        highlightCheck.CheckedChanged += (_, _) => UpdateHighlightControls();
        card.Controls.Add(highlightCheck);

        AddLabel(card, "Opacity / Transparansi", 22, 145, 300, 22, 9, true, MainText);
        opacityValue.Text = $"{opacityTrack.Value}%";
        opacityValue.Location = new Point(690, 145);
        opacityValue.Size = new Size(70, 22);
        opacityValue.TextAlign = ContentAlignment.MiddleRight;
        opacityValue.ForeColor = Green;
        card.Controls.Add(opacityValue);
        ConfigureTrack(opacityTrack, 10, 100, 65, 22, 170, card);
        opacityTrack.ValueChanged += (_, _) => { opacityValue.Text = $"{opacityTrack.Value}%"; UpdateOverlaySettings(); };

        AddLabel(card, "Ukuran lingkaran", 22, 235, 300, 22, 9, true, MainText);
        sizeValue.Text = $"{sizeTrack.Value}px";
        sizeValue.Location = new Point(690, 235);
        sizeValue.Size = new Size(70, 22);
        sizeValue.TextAlign = ContentAlignment.MiddleRight;
        sizeValue.ForeColor = Green;
        card.Controls.Add(sizeValue);
        ConfigureTrack(sizeTrack, 30, 220, 90, 22, 260, card);
        sizeTrack.ValueChanged += (_, _) => { sizeValue.Text = $"{sizeTrack.Value}px"; UpdateOverlaySettings(); };

        AddLabel(card, "Warna sorotan", 22, 325, 180, 22, 9, true, MainText);
        colorButton.Text = "PILIH WARNA";
        StyleButton(colorButton, highlightColor, Color.Black);
        colorButton.Location = new Point(22, 354);
        colorButton.Size = new Size(150, 38);
        colorButton.Click += (_, _) => ChooseHighlightColor();
        card.Controls.Add(colorButton);
        AddLabel(card, "Efek klik mouse akan membesarkan lingkaran sesaat saat tombol ditekan.", 190, 361, 550, 22, 8.5F, false, Muted);
        UpdateHighlightControls();
        content.Controls.Add(card);
    }

    private void BuildOutputPage()
    {
        var card = MakeCard("FOLDER HASIL REKAMAN", "Semua video akan disimpan dalam format MP4.", 230);
        AddLabel(card, "Lokasi penyimpanan", 22, 92, 220, 22, 9, true, MainText);
        folderBox.Text = string.IsNullOrWhiteSpace(folderBox.Text)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Paklek Recordings")
            : folderBox.Text;
        folderBox.Location = new Point(22, 122);
        folderBox.Size = new Size(Math.Max(350, content.ClientSize.Width - 250), 38);
        folderBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        folderBox.ReadOnly = true;
        folderBox.BackColor = CardAlt;
        folderBox.ForeColor = MainText;
        folderBox.BorderStyle = BorderStyle.FixedSingle;
        card.Controls.Add(folderBox);
        var browse = MakeActionButton("Pilih folder", 22, 176, 145);
        browse.Click += (_, _) => ChooseFolder();
        card.Controls.Add(browse);
        content.Controls.Add(card);
    }

    private Button MakeActionButton(string text, int x, int y, int width)
    {
        var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(width, 36) };
        StyleButton(b, CardAlt, MainText);
        return b;
    }

    private Label AddLabel(Control parent, string text, int x, int y, int width, int height,
        float size, bool bold, Color color)
    {
        var l = new Label {
            Text = text, Location = new Point(x, y), Size = new Size(width, height),
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = color, BackColor = Color.Transparent
        };
        parent.Controls.Add(l);
        return l;
    }

    private void StyleCombo(ComboBox box)
    {
        box.DropDownStyle = ComboBoxStyle.DropDownList;
        box.Font = new Font("Segoe UI", 9.5F);
        box.BackColor = CardAlt;
        box.ForeColor = MainText;
        box.FlatStyle = FlatStyle.Flat;
    }

    private void ConfigureTrack(TrackBar track, int min, int max, int value, int x, int y, Control parent)
    {
        track.Minimum = min;
        track.Maximum = max;
        track.Value = value;
        track.TickFrequency = Math.Max(1, (max - min) / 5);
        track.Location = new Point(x, y);
        track.Size = new Size(Math.Max(320, content.ClientSize.Width - 120), 48);
        track.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        track.BackColor = Card;
        parent.Controls.Add(track);
    }

    private void StyleButton(Button b, Color back, Color fore)
    {
        b.BackColor = back;
        b.ForeColor = fore;
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.Cursor = Cursors.Hand;
        b.Font = new Font("Segoe UI", 9, FontStyle.Bold);
    }

    private void RefreshMonitorList()
    {
        monitorBox.Items.Clear();
        monitorBox.Items.Add(new MonitorChoice("Semua layar (Virtual Desktop)", SystemInformation.VirtualScreen));
        foreach (var screen in Screen.AllScreens)
        {
            string primary = screen.Primary ? " — Layar utama" : "";
            monitorBox.Items.Add(new MonitorChoice(
                $"{screen.DeviceName}{primary}  |  {screen.Bounds.Width} × {screen.Bounds.Height}",
                screen.Bounds));
        }
        monitorBox.SelectedIndex = 0;
    }

    private void UpdateHighlightControls()
    {
        bool on = highlightCheck.Checked;
        opacityTrack.Enabled = sizeTrack.Enabled = colorButton.Enabled = on;
        opacityTrack.ForeColor = sizeTrack.ForeColor = on ? MainText : Muted;
    }

    private void UpdateOverlaySettings()
    {
        if (cursorOverlay != null)
            cursorOverlay.SetOptions(highlightColor, opacityTrack.Value / 100f, sizeTrack.Value);
    }

    private void ChooseHighlightColor()
    {
        using var dialog = new ColorDialog { Color = highlightColor, FullOpen = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            highlightColor = dialog.Color;
            colorButton.BackColor = highlightColor;
            colorButton.ForeColor = highlightColor.GetBrightness() > 0.55 ? Color.Black : Color.White;
            UpdateOverlaySettings();
        }
    }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Pilih folder hasil rekaman" };
        if (dialog.ShowDialog(this) == DialogResult.OK) folderBox.Text = dialog.SelectedPath;
    }

    private void StartRecording()
    {
        string ffmpeg = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        if (!File.Exists(ffmpeg))
        {
            MessageBox.Show(this, "ffmpeg.exe tidak ditemukan. Pastikan file ini berada satu folder dengan aplikasi.", "Komponen hilang", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        if (monitorBox.SelectedItem is not MonitorChoice selected) return;

        try
        {
            Directory.CreateDirectory(folderBox.Text);
            outputFile = Path.Combine(folderBox.Text, $"Paklek_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
            int fps = int.Parse((fpsBox.SelectedItem?.ToString() ?? "30 FPS").Split(' ')[0]);
            Rectangle b = selected.Bounds;
            string args = $"-hide_banner -y -f gdigrab -framerate {fps} -offset_x {b.X} -offset_y {b.Y} -video_size {b.Width}x{b.Height} -i desktop -an -c:v libx264 -preset ultrafast -crf 23 -pix_fmt yuv420p -movflags +faststart \"{outputFile}\"";

            recorder = new Process {
                StartInfo = new ProcessStartInfo {
                    FileName = ffmpeg, Arguments = args, WorkingDirectory = AppContext.BaseDirectory,
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardError = true
                },
                EnableRaisingEvents = true
            };
            recorder.ErrorDataReceived += (_, _) => { };
            recorder.Exited += (_, _) => { if (!IsDisposed) BeginInvoke(new Action(ResetAfterStop)); };
            recorder.Start();
            recorder.BeginErrorReadLine();

            if (highlightCheck.Checked)
            {
                cursorOverlay = new CursorOverlay(SystemInformation.VirtualScreen, highlightColor, opacityTrack.Value / 100f, sizeTrack.Value);
                cursorOverlay.Show();
            }

            SetSettingsEnabled(false);
            pauseButton.Enabled = stopButton.Enabled = true;
            statusBadge.Text = "●  SEDANG MEREKAM";
            statusBadge.ForeColor = Red;
            fileLabel.Text = $"{selected.Label}  •  {Path.GetFileName(outputFile)}";
        }
        catch (Exception ex)
        {
            StopCursorOverlay();
            MessageBox.Show(this, ex.Message, "Gagal memulai rekaman", MessageBoxButtons.OK, MessageBoxIcon.Error);
            ResetAfterStop();
        }
    }

    private void SetSettingsEnabled(bool enabled)
    {
        monitorBox.Enabled = fpsBox.Enabled = folderBox.Enabled = enabled;
        highlightCheck.Enabled = opacityTrack.Enabled = sizeTrack.Enabled = colorButton.Enabled = enabled;
    }

    private void TogglePause()
    {
        if (recorder is null || recorder.HasExited) return;
        try
        {
            if (!paused)
            {
                if (cursorOverlay != null) cursorOverlay.Visible = false;
                NtSuspendProcess(recorder.Handle);
                paused = true;
                pauseButton.Text = "▶  LANJUT";
                statusBadge.Text = "Ⅱ  DIJEDA";
                statusBadge.ForeColor = Color.Gold;
            }
            else
            {
                NtResumeProcess(recorder.Handle);
                paused = false;
                if (cursorOverlay != null) cursorOverlay.Visible = true;
                pauseButton.Text = "Ⅱ  JEDA";
                statusBadge.Text = "●  SEDANG MEREKAM";
                statusBadge.ForeColor = Red;
            }
        }
        catch (Exception ex) { MessageBox.Show(this, "Tidak dapat menjeda proses: " + ex.Message); }
    }

    private void StopRecording()
    {
        if (recorder is null || recorder.HasExited) { StopCursorOverlay(); ResetAfterStop(); return; }
        try
        {
            if (paused) { NtResumeProcess(recorder.Handle); paused = false; }
            recorder.StandardInput.WriteLine("q");
            if (!recorder.WaitForExit(8000))
            {
                recorder.Kill(true);
                recorder.WaitForExit(2000);
            }
        }
        catch { }
        StopCursorOverlay();
        ResetAfterStop();
        if (File.Exists(outputFile))
        {
            statusBadge.Text = "✓  REKAMAN SELESAI";
            statusBadge.ForeColor = Green;
            fileLabel.Text = Path.GetFileName(outputFile);
        }
    }

    private void StopCursorOverlay()
    {
        if (cursorOverlay is null) return;
        try { cursorOverlay.Close(); cursorOverlay.Dispose(); } catch { }
        cursorOverlay = null;
    }

    private void ResetAfterStop()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action(ResetAfterStop)); return; }
        StopCursorOverlay();
        SetSettingsEnabled(true);
        pauseButton.Enabled = stopButton.Enabled = false;
        pauseButton.Text = "Ⅱ  JEDA";
        paused = false;
        if (statusBadge.Text.Contains("MEREKAM") || statusBadge.Text.Contains("DIJEDA"))
        {
            statusBadge.Text = "●  SIAP MEREKAM";
            statusBadge.ForeColor = Green;
        }
    }

    private sealed class MonitorChoice
    {
        public string Label { get; }
        public Rectangle Bounds { get; }
        public MonitorChoice(string label, Rectangle bounds) { Label = label; Bounds = bounds; }
        public override string ToString() => Label;
    }
}

internal sealed class CursorOverlay : Form
{
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;

    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    private readonly Rectangle virtualBounds;
    private bool leftWasDown, rightWasDown;
    private DateTime clickTime = DateTime.MinValue;
    private Color ringColor;
    private float alpha;
    private int diameter;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00000020 | 0x00080000 | 0x00000080 | 0x08000000;
            return cp;
        }
    }

    public CursorOverlay(Rectangle bounds, Color color, float opacity, int size)
    {
        virtualBounds = bounds;
        ringColor = color;
        alpha = Math.Clamp(opacity, 0.1f, 1f);
        diameter = size;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        TopMost = true;
        Opacity = alpha;
        DoubleBuffered = true;
        timer.Tick += (_, _) => UpdateCursor();
        timer.Start();
    }

    public void SetOptions(Color color, float opacity, int size)
    {
        ringColor = color;
        alpha = Math.Clamp(opacity, 0.1f, 1f);
        diameter = size;
        Opacity = alpha;
        Invalidate();
    }

    private void UpdateCursor()
    {
        bool left = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
        bool right = (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0;
        if ((left && !leftWasDown) || (right && !rightWasDown)) clickTime = DateTime.UtcNow;
        leftWasDown = left;
        rightWasDown = right;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Point p = Cursor.Position;
        int x = p.X - virtualBounds.X, y = p.Y - virtualBounds.Y;
        float age = (float)(DateTime.UtcNow - clickTime).TotalMilliseconds;
        float pulse = age >= 0 && age < 500 ? 1f - age / 500f : 0f;
        float radius = diameter / 2f + pulse * diameter * 0.45f;
        float d = radius * 2;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var fill = new SolidBrush(Color.FromArgb(48, ringColor));
        using var pen = new Pen(ringColor, Math.Max(2f, diameter / 30f));
        e.Graphics.FillEllipse(fill, x - radius, y - radius, d, d);
        e.Graphics.DrawEllipse(pen, x - radius, y - radius, d, d);
        if (pulse > 0)
        {
            using var pulsePen = new Pen(Color.FromArgb((int)(220 * pulse), ringColor), 3f);
            float outer = radius + 8 + (1 - pulse) * 18;
            e.Graphics.DrawEllipse(pulsePen, x - outer, y - outer, outer * 2, outer * 2);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        timer.Stop();
        timer.Dispose();
        base.OnFormClosing(e);
    }
}
