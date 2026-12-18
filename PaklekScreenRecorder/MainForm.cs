using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PaklekScreenRecorder;

public sealed class MainForm : Form
{
    [DllImport("ntdll.dll")] private static extern int NtSuspendProcess(IntPtr processHandle);
    [DllImport("ntdll.dll")] private static extern int NtResumeProcess(IntPtr processHandle);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern bool DestroyIcon(IntPtr handle);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    // Color Palette (Dark Studio Theme)
    private static readonly Color Bg = Color.FromArgb(11, 15, 23);
    private static readonly Color SidebarBg = Color.FromArgb(16, 22, 33);
    private static readonly Color CardBg = Color.FromArgb(22, 30, 44);
    private static readonly Color CardAlt = Color.FromArgb(29, 39, 57);
    private static readonly Color Line = Color.FromArgb(39, 51, 72);
    private static readonly Color MainText = Color.FromArgb(238, 243, 250);
    private static readonly Color Muted = Color.FromArgb(142, 158, 181);
    private static readonly Color Blue = Color.FromArgb(59, 130, 246);
    private static readonly Color BlueHover = Color.FromArgb(79, 146, 255);
    private static readonly Color Red = Color.FromArgb(239, 68, 68);
    private static readonly Color RedHover = Color.FromArgb(248, 92, 92);
    private static readonly Color Green = Color.FromArgb(16, 185, 129);
    private static readonly Color Amber = Color.FromArgb(245, 158, 11);

    // Core UI Shell
    private readonly Panel content = new();
    private readonly Label pageTitle = new();
    private readonly Label pageSubtitle = new();
    private readonly StatusPill statusBadge = new();
    private readonly Label fileLabel = new();
    private readonly Label timerLabel = new();

    private readonly StudioButton recordButton = new();
    private readonly StudioButton pauseButton = new();
    private readonly StudioButton stopButton = new();

    private readonly SidebarNavButton navHome = new();
    private readonly SidebarNavButton navScreen = new();
    private readonly SidebarNavButton navMouse = new();
    private readonly SidebarNavButton navOutput = new();

    // Persistent Settings Controls
    private readonly DarkComboBox monitorBox = new();
    private readonly DarkComboBox fpsBox = new();
    private readonly TextBox folderBox = new();
    private readonly ModernSwitch highlightSwitch = new();
    private readonly ModernSlider opacitySlider = new();
    private readonly ModernSlider sizeSlider = new();
    private readonly Label opacityValue = new();
    private readonly Label sizeValue = new();
    private readonly StudioButton colorButton = new();
    private readonly Label monitorInfoLabel = new();

    // Recording & Overlay State
    private readonly System.Windows.Forms.Timer recordingTimer = new() { Interval = 250 };
    private readonly Stopwatch recordingStopwatch = new();
    private Process? recorder;
    private CursorOverlay? cursorOverlay;
    private CursorPreviewPanel? activeCursorPreview;
    private bool paused;
    private string outputFile = "";
    private Color highlightColor = Color.FromArgb(255, 205, 55);
    private string currentPage = "home";
    private IntPtr runtimeIconHandle = IntPtr.Zero;

    public MainForm()
    {
        Text = "Paklek Screen Recorder";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1040, 720);
        Size = new Size(1240, 820);
        BackColor = Bg;
        ForeColor = MainText;
        Font = new Font("Segoe UI", 9.5F);
        DoubleBuffered = true;

        ApplyWindowIcon();
        InitializePersistentControls();
        BuildShell();
        RefreshMonitorList();
        ShowPage("home");

        recordingTimer.Tick += (_, _) => UpdateTimerDisplay();

        FormClosing += (_, _) =>
        {
            recordingTimer.Stop();
            recordingTimer.Dispose();
            StopCursorOverlay();
            if (recorder is { HasExited: false }) StopRecording();
            if (runtimeIconHandle != IntPtr.Zero) DestroyIcon(runtimeIconHandle);
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int dark = 1;
            DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        }
        catch { /* Ignore on older Windows versions */ }
    }

    private void ApplyWindowIcon()
    {
        try
        {
            using var bmp = AppIcons.RenderAppLogoBitmap(64);
            runtimeIconHandle = bmp.GetHicon();
            Icon = Icon.FromHandle(runtimeIconHandle);
        }
        catch { /* Fallback to default icon if unavailable */ }
    }

    private void InitializePersistentControls()
    {
        // Monitor dropdown
        monitorBox.Font = new Font("Segoe UI", 9.5F);
        monitorBox.SelectedIndexChanged += (_, _) => UpdateMonitorInfoLabel();

        // FPS dropdown
        fpsBox.Font = new Font("Segoe UI", 9.5F);
        fpsBox.Items.AddRange(new object[] { "15 FPS", "24 FPS", "30 FPS", "60 FPS" });
        fpsBox.SelectedItem = "30 FPS";

        // Output folder
        folderBox.Text = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
            "Paklek Recordings"
        );
        folderBox.ReadOnly = true;
        folderBox.BackColor = CardAlt;
        folderBox.ForeColor = MainText;
        folderBox.BorderStyle = BorderStyle.None;
        folderBox.Font = new Font("Segoe UI", 9.5F);

        // Cursor highlight settings
        highlightSwitch.Checked = true;
        highlightSwitch.CheckedChanged += (_, _) =>
        {
            UpdateHighlightControls();
            UpdateOverlaySettings();
        };

        opacitySlider.Minimum = 10;
        opacitySlider.Maximum = 100;
        opacitySlider.Value = 65;
        opacitySlider.ValueChanged += (_, _) =>
        {
            opacityValue.Text = $"{opacitySlider.Value}%";
            UpdateOverlaySettings();
        };

        sizeSlider.Minimum = 30;
        sizeSlider.Maximum = 220;
        sizeSlider.Value = 90;
        sizeSlider.ValueChanged += (_, _) =>
        {
            sizeValue.Text = $"{sizeSlider.Value} px";
            UpdateOverlaySettings();
        };

        opacityValue.Text = $"{opacitySlider.Value}%";
        sizeValue.Text = $"{sizeSlider.Value} px";

        colorButton.Click += (_, _) => ChooseHighlightColor();
    }

    private void BuildShell()
    {
        // Sidebar Navigation
        var sidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 248,
            BackColor = SidebarBg,
            Padding = new Padding(16, 20, 16, 16)
        };
        sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(Line, 1);
            e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };

        var brandMark = new Panel { Location = new Point(18, 20), Size = new Size(40, 40), BackColor = Color.Transparent };
        brandMark.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            AppIcons.DrawAppLogo(e.Graphics, new Rectangle(0, 0, 40, 40));
        };
        sidebar.Controls.Add(brandMark);
        AddLabel(sidebar, "PAKLEK", 68, 20, 150, 20, 11.5F, true, MainText);
        AddLabel(sidebar, "Screen Recorder", 68, 41, 155, 18, 8.5F, false, Muted);

        var divider = new Panel { Location = new Point(18, 78), Size = new Size(210, 1), BackColor = Line };
        sidebar.Controls.Add(divider);
        AddLabel(sidebar, "MENU UTAMA", 20, 96, 180, 18, 7.5F, true, Muted);

        ConfigureNav(navHome, "Dashboard", AppIconKind.Home, 122, "home");
        ConfigureNav(navScreen, "Pengaturan Layar", AppIconKind.Monitor, 172, "screen");
        ConfigureNav(navMouse, "Pengaturan Mouse", AppIconKind.Mouse, 222, "mouse");
        ConfigureNav(navOutput, "Penyimpanan", AppIconKind.Folder, 272, "output");
        sidebar.Controls.AddRange(new Control[] { navHome, navScreen, navMouse, navOutput });

        var sidebarBottom = new Panel { Dock = DockStyle.Bottom, Height = 68, BackColor = SidebarBg };
        var sideLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Line };
        sidebarBottom.Controls.Add(sideLine);
        AddLabel(sidebarBottom, "Paklek Recorder", 4, 16, 200, 18, 8.5F, true, MainText);
        AddLabel(sidebarBottom, "MP4 · H.264 · Tanpa Watermark", 4, 36, 210, 18, 8F, false, Green);
        sidebar.Controls.Add(sidebarBottom);

        // Main Workspace Area
        var main = new Panel { Dock = DockStyle.Fill, BackColor = Bg };

        var topbar = new Panel { Dock = DockStyle.Top, Height = 88, BackColor = Bg, Padding = new Padding(32, 16, 32, 10) };
        pageTitle.Font = new Font("Segoe UI", 20, FontStyle.Bold);
        pageTitle.ForeColor = MainText;
        pageTitle.Location = new Point(32, 16);
        pageTitle.AutoSize = true;

        pageSubtitle.Font = new Font("Segoe UI", 9.2F);
        pageSubtitle.ForeColor = Muted;
        pageSubtitle.Location = new Point(33, 52);
        pageSubtitle.AutoSize = true;

        statusBadge.Text = "SIAP MEREKAM";
        statusBadge.AccentColor = Green;
        statusBadge.IsPulsing = false;
        statusBadge.Size = new Size(164, 34);
        statusBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        statusBadge.Location = new Point(topbar.Width - statusBadge.Width - 32, 26);

        topbar.Controls.AddRange(new Control[] { pageTitle, pageSubtitle, statusBadge });
        topbar.Resize += (_, _) => statusBadge.Left = topbar.ClientSize.Width - statusBadge.Width - 32;

        content.Dock = DockStyle.Fill;
        content.BackColor = Bg;
        content.Padding = new Padding(32, 8, 32, 24);
        content.AutoScroll = true;

        var bottom = BuildRecordingBar();
        main.Controls.Add(content);
        main.Controls.Add(bottom);
        main.Controls.Add(topbar);

        Controls.Add(main);
        Controls.Add(sidebar);
    }

    private void ConfigureNav(SidebarNavButton button, string text, AppIconKind icon, int top, string page)
    {
        button.Text = text;
        button.IconKind = icon;
        button.Location = new Point(14, top);
        button.Size = new Size(218, 42);
        button.Click += (_, _) => ShowPage(page);
    }

    private Panel BuildRecordingBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 92,
            BackColor = SidebarBg,
            Padding = new Padding(28, 12, 28, 12)
        };
        bar.Paint += (_, e) =>
        {
            using var pen = new Pen(Line, 1);
            e.Graphics.DrawLine(pen, 0, 0, bar.Width, 0);
        };

        // Left: Session file info + live timer
        timerLabel.Text = "00:00:00";
        timerLabel.Font = new Font("Consolas", 13F, FontStyle.Bold);
        timerLabel.ForeColor = MainText;
        timerLabel.Location = new Point(28, 18);
        timerLabel.Size = new Size(120, 26);

        fileLabel.Text = "Belum ada rekaman pada sesi ini";
        fileLabel.ForeColor = Muted;
        fileLabel.Font = new Font("Segoe UI", 8.5F);
        fileLabel.Location = new Point(28, 47);
        fileLabel.Size = new Size(340, 22);
        fileLabel.AutoEllipsis = true;

        // Center/Right: Action Controls
        recordButton.Text = "Mulai Rekam";
        recordButton.IconKind = AppIconKind.Record;
        recordButton.FillColor = Red;
        recordButton.HoverColor = RedHover;
        recordButton.ForeColor = Color.White;
        recordButton.Size = new Size(168, 44);
        recordButton.Click += (_, _) => StartRecording();

        pauseButton.Text = "Jeda";
        pauseButton.IconKind = AppIconKind.Pause;
        pauseButton.FillColor = CardAlt;
        pauseButton.HoverColor = Color.FromArgb(40, 52, 74);
        pauseButton.ForeColor = MainText;
        pauseButton.Size = new Size(118, 44);
        pauseButton.Enabled = false;
        pauseButton.Click += (_, _) => TogglePause();

        stopButton.Text = "Stop";
        stopButton.IconKind = AppIconKind.Stop;
        stopButton.FillColor = CardAlt;
        stopButton.HoverColor = Color.FromArgb(40, 52, 74);
        stopButton.ForeColor = MainText;
        stopButton.Size = new Size(112, 44);
        stopButton.Enabled = false;
        stopButton.Click += (_, _) => StopRecording();

        bar.Controls.AddRange(new Control[] { timerLabel, fileLabel, recordButton, pauseButton, stopButton });
        bar.Resize += (_, _) =>
        {
            int totalButtons = recordButton.Width + pauseButton.Width + stopButton.Width + 24;
            int startX = Math.Max(380, (bar.ClientSize.Width - totalButtons) / 2);
            recordButton.Location = new Point(startX, 24);
            pauseButton.Location = new Point(startX + recordButton.Width + 12, 24);
            stopButton.Location = new Point(pauseButton.Right + 12, 24);
        };
        return bar;
    }

    private void ShowPage(string page)
    {
        currentPage = page;
        activeCursorPreview = null;
        content.SuspendLayout();
        content.Controls.Clear();

        foreach (var (btn, key) in new[]
        {
            (navHome, "home"),
            (navScreen, "screen"),
            (navMouse, "mouse"),
            (navOutput, "output")
        })
        {
            btn.Active = key == page;
        }

        switch (page)
        {
            case "screen":
                pageTitle.Text = "Pengaturan Layar";
                pageSubtitle.Text = "Pilih monitor sumber dan frame rate rekaman video.";
                BuildScreenPage();
                break;
            case "mouse":
                pageTitle.Text = "Pengaturan Mouse";
                pageSubtitle.Text = "Atur sorotan kursor dan efek klik agar tutorial lebih jelas.";
                BuildMousePage();
                break;
            case "output":
                pageTitle.Text = "Penyimpanan";
                pageSubtitle.Text = "Tentukan folder tujuan untuk menyimpan rekaman MP4.";
                BuildOutputPage();
                break;
            default:
                pageTitle.Text = "Dashboard";
                pageSubtitle.Text = "Ringkasan konfigurasi dan kontrol cepat Paklek Screen Recorder.";
                BuildHomePage();
                break;
        }
        content.ResumeLayout();
    }

    private RoundedCard MakeCard(string title, string subtitle, int y, int height)
    {
        int w = Math.Max(640, content.ClientSize.Width - 64);
        var card = new RoundedCard
        {
            Location = new Point(32, y),
            Size = new Size(w, height),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            FillColor = CardBg,
            BorderColor = Line,
            CornerRadius = 12
        };
        AddLabel(card, title, 24, 20, 560, 24, 11F, true, MainText);
        AddLabel(card, subtitle, 24, 46, 680, 20, 8.8F, false, Muted);
        return card;
    }

    private void BuildHomePage()
    {
        int w = Math.Max(640, content.ClientSize.Width - 64);

        // Hero Welcome Card
        var welcome = new RoundedCard
        {
            Location = new Point(32, 8),
            Size = new Size(w, 118),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            FillColor = CardBg,
            BorderColor = Line,
            CornerRadius = 12
        };
        AddLabel(welcome, "Siap membuat rekaman layar?", 24, 22, 520, 32, 16F, true, MainText);
        AddLabel(welcome, "Konfigurasikan layar, sorotan kursor, dan folder simpan sebelum menekan Mulai Rekam.", 24, 60, 680, 22, 9.2F, false, Muted);

        var quickRec = new StudioButton
        {
            Text = "Pilih Layar",
            IconKind = AppIconKind.Monitor,
            FillColor = CardAlt,
            HoverColor = Color.FromArgb(40, 52, 74),
            ForeColor = MainText,
            Size = new Size(146, 40),
            Location = new Point(w - 170, 39),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        quickRec.Click += (_, _) => ShowPage("screen");
        welcome.Controls.Add(quickRec);
        content.Controls.Add(welcome);

        // 3 Summary Cards
        var statsGrid = new TableLayoutPanel
        {
            Location = new Point(32, 142),
            Size = new Size(w, 120),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Bg,
            Margin = Padding.Empty
        };
        statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));

        string fpsText = fpsBox.SelectedItem?.ToString() ?? "30 FPS";
        string mouseText = highlightSwitch.Checked ? $"Aktif · {opacitySlider.Value}%" : "Nonaktif";
        statsGrid.Controls.Add(BuildStatCard("SUMBER LAYAR", monitorBox.SelectedItem?.ToString() ?? "Semua Layar", AppIconKind.Monitor, Blue, 0), 0, 0);
        statsGrid.Controls.Add(BuildStatCard("SOROTAN MOUSE", mouseText, AppIconKind.Mouse, Green, 8), 1, 0);
        statsGrid.Controls.Add(BuildStatCard("FORMAT OUTPUT", $"MP4 · H.264 · {fpsText}", AppIconKind.Video, Amber, 8), 2, 0);
        content.Controls.Add(statsGrid);

        // Quick Configuration Summary Card
        var quick = MakeCard("Ringkasan Konfigurasi Aktif", "Akses cepat ke pengaturan utama sebelum sesi rekaman dimulai.", 278, 198);

        AddLabel(quick, "Monitor aktif", 24, 86, 140, 20, 8.8F, true, Muted);
        var monVal = AddLabel(quick, monitorBox.SelectedItem?.ToString() ?? "Belum dipilih", 24, 108, w - 210, 22, 9.8F, true, MainText);
        monVal.AutoEllipsis = true;
        monVal.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        AddLabel(quick, "Folder simpan", 24, 140, 140, 20, 8.8F, true, Muted);
        var dirVal = AddLabel(quick, folderBox.Text, 24, 162, w - 210, 22, 9.2F, false, Muted);
        dirVal.AutoEllipsis = true;
        dirVal.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        var openFolderBtn = new StudioButton
        {
            Text = "Buka Folder",
            IconKind = AppIconKind.OpenFolder,
            FillColor = CardAlt,
            HoverColor = Color.FromArgb(40, 52, 74),
            ForeColor = MainText,
            Size = new Size(146, 38),
            Location = new Point(w - 170, 126),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        openFolderBtn.Click += (_, _) => OpenOutputFolder();
        quick.Controls.Add(openFolderBtn);

        content.Controls.Add(quick);
    }

    private Control BuildStatCard(string heading, string value, AppIconKind icon, Color accent, int leftMargin)
    {
        var card = new RoundedCard
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(leftMargin, 0, leftMargin == 0 ? 8 : 0, 0),
            FillColor = CardBg,
            BorderColor = Line,
            CornerRadius = 12
        };

        var iconBox = new Panel { Location = new Point(18, 18), Size = new Size(34, 34), BackColor = Color.Transparent };
        iconBox.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var bgBrush = new SolidBrush(Color.FromArgb(26, accent));
            using var path = RoundedCard.CreateRoundedPath(new Rectangle(0, 0, 33, 33), 8);
            e.Graphics.FillPath(bgBrush, path);
            AppIcons.DrawIcon(e.Graphics, icon, new Rectangle(8, 8, 18, 18), accent);
        };
        card.Controls.Add(iconBox);

        AddLabel(card, heading, 62, 24, 190, 18, 7.8F, true, Muted);
        var valLabel = AddLabel(card, value, 18, 68, 250, 26, 11F, true, MainText);
        valLabel.AutoEllipsis = true;
        valLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        return card;
    }

    private void BuildScreenPage()
    {
        var card = MakeCard("Pilih Monitor & Area Rekam", "Tentukan layar fisik atau seluruh Virtual Desktop untuk direkam.", 8, 248);
        int innerW = card.Width - 48;

        AddLabel(card, "Sumber Display", 24, 86, 220, 20, 9F, true, MainText);
        monitorBox.Location = new Point(24, 114);
        monitorBox.Size = new Size(innerW, 40);
        monitorBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        card.Controls.Add(monitorBox);

        AddLabel(card, "Detail Resolusi Terdeteksi", 24, 174, 220, 18, 8.5F, true, Muted);
        monitorInfoLabel.Location = new Point(24, 198);
        monitorInfoLabel.Size = new Size(innerW, 24);
        monitorInfoLabel.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        monitorInfoLabel.ForeColor = Green;
        monitorInfoLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        UpdateMonitorInfoLabel();
        card.Controls.Add(monitorInfoLabel);

        var fpsCard = MakeCard("Kualitas & Frame Rate", "Sesuaikan kehalusan gerakan video sesuai kebutuhan.", 274, 180);
        AddLabel(fpsCard, "Target Frame Rate (FPS)", 24, 86, 240, 20, 9F, true, MainText);
        fpsBox.Location = new Point(24, 114);
        fpsBox.Size = new Size(210, 40);
        fpsCard.Controls.Add(fpsBox);

        AddLabel(fpsCard, "Codec: H.264 (libx264) · Preset: ultrafast · Kontainer: MP4", 254, 123, 460, 22, 8.8F, false, Muted);

        content.Controls.Add(card);
        content.Controls.Add(fpsCard);
    }

    private void BuildMousePage()
    {
        var card = MakeCard("Sorotan Kursor & Efek Klik", "Lingkaran visual mengikuti pointer saat merekam agar penonton mudah mengikuti aksi Anda.", 8, 460);
        int innerW = card.Width - 48;

        highlightSwitch.Location = new Point(24, 88);
        highlightSwitch.Size = new Size(340, 32);
        highlightSwitch.Text = "Aktifkan Mouse Cursor Highlight";
        card.Controls.Add(highlightSwitch);

        // Left column: sliders & color
        int leftW = Math.Max(320, innerW - 260);
        AddLabel(card, "Opacity / Transparansi", 24, 142, 240, 20, 9F, true, MainText);
        opacityValue.Location = new Point(24 + leftW - 70, 142);
        opacityValue.Size = new Size(70, 20);
        opacityValue.TextAlign = ContentAlignment.MiddleRight;
        opacityValue.Font = new Font("Consolas", 9.5F, FontStyle.Bold);
        opacityValue.ForeColor = Green;
        card.Controls.Add(opacityValue);

        opacitySlider.Location = new Point(24, 170);
        opacitySlider.Size = new Size(leftW, 30);
        opacitySlider.AccentColor = Blue;
        card.Controls.Add(opacitySlider);

        AddLabel(card, "Ukuran Lingkaran", 24, 224, 240, 20, 9F, true, MainText);
        sizeValue.Location = new Point(24 + leftW - 70, 224);
        sizeValue.Size = new Size(70, 20);
        sizeValue.TextAlign = ContentAlignment.MiddleRight;
        sizeValue.Font = new Font("Consolas", 9.5F, FontStyle.Bold);
        sizeValue.ForeColor = Green;
        card.Controls.Add(sizeValue);

        sizeSlider.Location = new Point(24, 252);
        sizeSlider.Size = new Size(leftW, 30);
        sizeSlider.AccentColor = Blue;
        card.Controls.Add(sizeSlider);

        AddLabel(card, "Warna Sorotan", 24, 308, 200, 20, 9F, true, MainText);
        colorButton.Text = "Pilih Warna";
        colorButton.IconKind = AppIconKind.Palette;
        colorButton.FillColor = highlightColor;
        colorButton.HoverColor = highlightColor;
        colorButton.ForeColor = highlightColor.GetBrightness() > 0.55 ? Color.Black : Color.White;
        colorButton.Location = new Point(24, 338);
        colorButton.Size = new Size(160, 40);
        card.Controls.Add(colorButton);

        AddLabel(card, "Klik tombol mouse kiri/kanan akan memunculkan animasi ripple sesaat.", 24, 396, leftW, 22, 8.5F, false, Muted);

        // Right column: Interactive Live Preview Box
        var previewBox = new CursorPreviewPanel
        {
            Location = new Point(card.Width - 244, 140),
            Size = new Size(220, 220),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            RingColor = highlightColor,
            RingOpacity = opacitySlider.Value / 100f,
            RingSize = Math.Min(130, sizeSlider.Value),
            HighlightEnabled = highlightSwitch.Checked
        };
        activeCursorPreview = previewBox;

        AddLabel(card, "Pratinjau Langsung", card.Width - 244, 114, 220, 20, 8.8F, true, Muted);
        card.Controls.Add(previewBox);

        UpdateHighlightControls();
        content.Controls.Add(card);
    }

    private void BuildOutputPage()
    {
        var card = MakeCard("Lokasi Penyimpanan Video", "Semua hasil rekaman disimpan otomatis dalam format MP4 tanpa watermark.", 8, 240);
        int innerW = card.Width - 48;

        AddLabel(card, "Folder Tujuan", 24, 86, 220, 20, 9F, true, MainText);

        var inputWrap = new RoundedCard
        {
            Location = new Point(24, 114),
            Size = new Size(innerW, 42),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            FillColor = CardAlt,
            BorderColor = Line,
            CornerRadius = 8
        };
        folderBox.Location = new Point(12, 11);
        folderBox.Size = new Size(innerW - 24, 22);
        folderBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        inputWrap.Controls.Add(folderBox);
        card.Controls.Add(inputWrap);

        var browse = new StudioButton
        {
            Text = "Pilih Folder",
            IconKind = AppIconKind.Folder,
            FillColor = Blue,
            HoverColor = BlueHover,
            ForeColor = Color.White,
            Location = new Point(24, 174),
            Size = new Size(156, 40)
        };
        browse.Click += (_, _) => ChooseFolder();
        card.Controls.Add(browse);

        var openExplorer = new StudioButton
        {
            Text = "Buka di Explorer",
            IconKind = AppIconKind.OpenFolder,
            FillColor = CardAlt,
            HoverColor = Color.FromArgb(40, 52, 74),
            ForeColor = MainText,
            Location = new Point(192, 174),
            Size = new Size(172, 40)
        };
        openExplorer.Click += (_, _) => OpenOutputFolder();
        card.Controls.Add(openExplorer);

        content.Controls.Add(card);
    }

    private Label AddLabel(Control parent, string text, int x, int y, int width, int height,
        float size, bool bold, Color color)
    {
        var l = new Label
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(width, height),
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = color,
            BackColor = Color.Transparent
        };
        parent.Controls.Add(l);
        return l;
    }

    private void RefreshMonitorList()
    {
        monitorBox.Items.Clear();
        monitorBox.Items.Add(new MonitorChoice("Semua layar (Virtual Desktop)", SystemInformation.VirtualScreen));
        foreach (var screen in Screen.AllScreens)
        {
            string primary = screen.Primary ? " — Layar Utama" : "";
            monitorBox.Items.Add(new MonitorChoice(
                $"{screen.DeviceName}{primary}  |  {screen.Bounds.Width} × {screen.Bounds.Height}",
                screen.Bounds));
        }
        monitorBox.SelectedIndex = 0;
        UpdateMonitorInfoLabel();
    }

    private void UpdateMonitorInfoLabel()
    {
        if (monitorBox.SelectedItem is MonitorChoice m)
            monitorInfoLabel.Text = $"{m.Bounds.Width} × {m.Bounds.Height} px  ·  Offset ({m.Bounds.X}, {m.Bounds.Y})";
    }

    private void UpdateHighlightControls()
    {
        bool on = highlightSwitch.Checked;
        opacitySlider.Enabled = sizeSlider.Enabled = colorButton.Enabled = on;
    }

    private void UpdateOverlaySettings()
    {
        cursorOverlay?.SetOptions(highlightColor, opacitySlider.Value / 100f, sizeSlider.Value);
        if (activeCursorPreview != null)
        {
            activeCursorPreview.RingColor = highlightColor;
            activeCursorPreview.RingOpacity = opacitySlider.Value / 100f;
            activeCursorPreview.RingSize = Math.Min(130, sizeSlider.Value);
            activeCursorPreview.HighlightEnabled = highlightSwitch.Checked;
            activeCursorPreview.Invalidate();
        }
    }

    private void ChooseHighlightColor()
    {
        using var dialog = new ColorDialog { Color = highlightColor, FullOpen = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            highlightColor = dialog.Color;
            colorButton.FillColor = highlightColor;
            colorButton.HoverColor = highlightColor;
            colorButton.ForeColor = highlightColor.GetBrightness() > 0.55 ? Color.Black : Color.White;
            UpdateOverlaySettings();
        }
    }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Pilih folder hasil rekaman" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            folderBox.Text = dialog.SelectedPath;
    }

    private void OpenOutputFolder()
    {
        try
        {
            Directory.CreateDirectory(folderBox.Text);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folderBox.Text}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Gagal membuka folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void UpdateTimerDisplay()
    {
        TimeSpan t = recordingStopwatch.Elapsed;
        timerLabel.Text = $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
    }

    private void StartRecording()
    {
        string ffmpeg = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        if (!File.Exists(ffmpeg))
        {
            MessageBox.Show(this, "ffmpeg.exe tidak ditemukan. Pastikan file ini berada satu folder dengan aplikasi.",
                "Komponen hilang", MessageBoxButtons.OK, MessageBoxIcon.Error);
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

            recorder = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = ffmpeg,
                    Arguments = args,
                    WorkingDirectory = AppContext.BaseDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardError = true
                },
                EnableRaisingEvents = true
            };
            recorder.ErrorDataReceived += (_, _) => { };
            recorder.Exited += (_, _) => { if (!IsDisposed) BeginInvoke(new Action(ResetAfterStop)); };
            recorder.Start();
            recorder.BeginErrorReadLine();

            if (highlightSwitch.Checked)
            {
                cursorOverlay = new CursorOverlay(SystemInformation.VirtualScreen, highlightColor, opacitySlider.Value / 100f, sizeSlider.Value);
                cursorOverlay.Show();
            }

            recordingStopwatch.Restart();
            recordingTimer.Start();

            SetSettingsEnabled(false);
            recordButton.Enabled = false;
            pauseButton.Enabled = stopButton.Enabled = true;

            statusBadge.Text = "MEREKAM";
            statusBadge.AccentColor = Red;
            statusBadge.IsPulsing = true;
            fileLabel.Text = $"{selected.Label} · {Path.GetFileName(outputFile)}";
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
        highlightSwitch.Enabled = enabled;
        opacitySlider.Enabled = sizeSlider.Enabled = colorButton.Enabled = enabled && highlightSwitch.Checked;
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
                recordingStopwatch.Stop();
                paused = true;

                pauseButton.Text = "Lanjut";
                pauseButton.IconKind = AppIconKind.Play;
                statusBadge.Text = "DIJEDA";
                statusBadge.AccentColor = Amber;
                statusBadge.IsPulsing = false;
            }
            else
            {
                NtResumeProcess(recorder.Handle);
                recordingStopwatch.Start();
                paused = false;
                if (cursorOverlay != null) cursorOverlay.Visible = true;

                pauseButton.Text = "Jeda";
                pauseButton.IconKind = AppIconKind.Pause;
                statusBadge.Text = "MEREKAM";
                statusBadge.AccentColor = Red;
                statusBadge.IsPulsing = true;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Tidak dapat menjeda proses: " + ex.Message);
        }
    }

    private void StopRecording()
    {
        if (recorder is null || recorder.HasExited)
        {
            StopCursorOverlay();
            ResetAfterStop();
            return;
        }

        try
        {
            if (paused)
            {
                NtResumeProcess(recorder.Handle);
                paused = false;
            }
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
            statusBadge.Text = "SELESAI";
            statusBadge.AccentColor = Green;
            statusBadge.IsPulsing = false;
            fileLabel.Text = $"Tersimpan: {Path.GetFileName(outputFile)}";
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

        recordingTimer.Stop();
        recordingStopwatch.Reset();
        UpdateTimerDisplay();

        StopCursorOverlay();
        SetSettingsEnabled(true);
        recordButton.Enabled = true;
        pauseButton.Enabled = stopButton.Enabled = false;
        pauseButton.Text = "Jeda";
        pauseButton.IconKind = AppIconKind.Pause;
        paused = false;

        if (statusBadge.Text is "MEREKAM" or "DIJEDA")
        {
            statusBadge.Text = "SIAP MEREKAM";
            statusBadge.AccentColor = Green;
            statusBadge.IsPulsing = false;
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

internal enum AppIconKind
{
    None,
    Home,
    Monitor,
    Mouse,
    Folder,
    OpenFolder,
    Video,
    Palette,
    Record,
    Pause,
    Play,
    Stop
}

internal static class AppIcons
{
    public static Bitmap RenderAppLogoBitmap(int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        DrawAppLogo(g, new Rectangle(2, 2, size - 4, size - 4));
        return bmp;
    }

    public static void DrawAppLogo(Graphics g, Rectangle rect)
    {
        float r = rect.Width * 0.24f;
        using var bgPath = RoundedCard.CreateRoundedPath(rect, r);
        using var bgBrush = new LinearGradientBrush(
            rect,
            Color.FromArgb(59, 130, 246),
            Color.FromArgb(37, 99, 235),
            45f
        );
        g.FillPath(bgBrush, bgPath);

        // Inner viewfinder screen frame
        float pad = rect.Width * 0.22f;
        var frameRect = new RectangleF(rect.X + pad, rect.Y + pad * 1.05f, rect.Width - pad * 2, rect.Height - pad * 2.1f);
        using var framePath = RoundedCard.CreateRoundedPath(frameRect, rect.Width * 0.1f);
        using var framePen = new Pen(Color.White, Math.Max(1.8f, rect.Width * 0.065f));
        g.DrawPath(framePen, framePath);

        // Red record dot inside viewfinder
        float dotSize = rect.Width * 0.24f;
        var dotRect = new RectangleF(
            rect.X + (rect.Width - dotSize) / 2f,
            rect.Y + (rect.Height - dotSize) / 2f,
            dotSize,
            dotSize
        );
        using var dotBrush = new SolidBrush(Color.FromArgb(254, 95, 95));
        g.FillEllipse(dotBrush, dotRect);
    }

    public static void DrawIcon(Graphics g, AppIconKind kind, Rectangle r, Color color)
    {
        if (kind == AppIconKind.None) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, 1.75f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);

        float x = r.X, y = r.Y, w = r.Width, h = r.Height;

        switch (kind)
        {
            case AppIconKind.Home:
                var roof = new[] {
                    new PointF(x + w * 0.12f, y + h * 0.46f),
                    new PointF(x + w * 0.50f, y + h * 0.14f),
                    new PointF(x + w * 0.88f, y + h * 0.46f)
                };
                g.DrawLines(pen, roof);
                g.DrawLine(pen, x + w * 0.22f, y + h * 0.42f, x + w * 0.22f, y + h * 0.86f);
                g.DrawLine(pen, x + w * 0.78f, y + h * 0.42f, x + w * 0.78f, y + h * 0.86f);
                g.DrawLine(pen, x + w * 0.22f, y + h * 0.86f, x + w * 0.78f, y + h * 0.86f);
                break;

            case AppIconKind.Monitor:
                using (var screenPath = RoundedCard.CreateRoundedPath(new RectangleF(x + w * 0.1f, y + h * 0.16f, w * 0.8f, h * 0.54f), 2.5f))
                    g.DrawPath(pen, screenPath);
                g.DrawLine(pen, x + w * 0.5f, y + h * 0.70f, x + w * 0.5f, y + h * 0.86f);
                g.DrawLine(pen, x + w * 0.30f, y + h * 0.86f, x + w * 0.70f, y + h * 0.86f);
                break;

            case AppIconKind.Mouse:
                g.DrawEllipse(pen, x + w * 0.15f, y + h * 0.15f, w * 0.70f, h * 0.70f);
                g.FillEllipse(brush, x + w * 0.38f, y + h * 0.38f, w * 0.24f, h * 0.24f);
                break;

            case AppIconKind.Folder:
            case AppIconKind.OpenFolder:
                var pts = new[] {
                    new PointF(x + w * 0.12f, y + h * 0.24f),
                    new PointF(x + w * 0.40f, y + h * 0.24f),
                    new PointF(x + w * 0.48f, y + h * 0.34f),
                    new PointF(x + w * 0.88f, y + h * 0.34f),
                    new PointF(x + w * 0.88f, y + h * 0.80f),
                    new PointF(x + w * 0.12f, y + h * 0.80f),
                    new PointF(x + w * 0.12f, y + h * 0.24f)
                };
                g.DrawLines(pen, pts);
                break;

            case AppIconKind.Video:
                using (var camPath = RoundedCard.CreateRoundedPath(new RectangleF(x + w * 0.10f, y + h * 0.24f, w * 0.56f, h * 0.52f), 2.5f))
                    g.DrawPath(pen, camPath);
                var lens = new[] {
                    new PointF(x + w * 0.66f, y + h * 0.42f),
                    new PointF(x + w * 0.90f, y + h * 0.28f),
                    new PointF(x + w * 0.90f, y + h * 0.72f),
                    new PointF(x + w * 0.66f, y + h * 0.58f)
                };
                g.DrawLines(pen, lens);
                break;

            case AppIconKind.Palette:
                g.DrawEllipse(pen, x + w * 0.14f, y + h * 0.14f, w * 0.72f, h * 0.72f);
                g.FillEllipse(brush, x + w * 0.36f, y + h * 0.34f, w * 0.14f, w * 0.14f);
                g.FillEllipse(brush, x + w * 0.56f, y + h * 0.46f, w * 0.14f, w * 0.14f);
                break;

            case AppIconKind.Record:
                g.DrawEllipse(pen, x + w * 0.14f, y + h * 0.14f, w * 0.72f, h * 0.72f);
                g.FillEllipse(brush, x + w * 0.31f, y + h * 0.31f, w * 0.38f, h * 0.38f);
                break;

            case AppIconKind.Pause:
                g.FillRectangle(brush, x + w * 0.24f, y + h * 0.20f, w * 0.18f, h * 0.60f);
                g.FillRectangle(brush, x + w * 0.58f, y + h * 0.20f, w * 0.18f, h * 0.60f);
                break;

            case AppIconKind.Play:
                var tri = new[] {
                    new PointF(x + w * 0.26f, y + h * 0.18f),
                    new PointF(x + w * 0.80f, y + h * 0.50f),
                    new PointF(x + w * 0.26f, y + h * 0.82f)
                };
                g.FillPolygon(brush, tri);
                break;

            case AppIconKind.Stop:
                using (var stopPath = RoundedCard.CreateRoundedPath(new RectangleF(x + w * 0.22f, y + h * 0.22f, w * 0.56f, h * 0.56f), 2.5f))
                    g.FillPath(brush, stopPath);
                break;
        }
    }
}

internal class RoundedCard : Panel
{
    public Color FillColor { get; set; } = Color.FromArgb(22, 30, 44);
    public Color BorderColor { get; set; } = Color.FromArgb(39, 51, 72);
    public int CornerRadius { get; set; } = 12;

    public RoundedCard()
    {
        DoubleBuffered = true;
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = CreateRoundedPath(rect, CornerRadius);
        using var fill = new SolidBrush(FillColor);
        using var pen = new Pen(BorderColor, 1f);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
    }

    public static GraphicsPath CreateRoundedPath(RectangleF rect, float radius)
    {
        float d = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class SidebarNavButton : Control
{
    private bool active;
    private bool hovered;

    public AppIconKind IconKind { get; set; } = AppIconKind.Home;
    public bool Active
    {
        get => active;
        set { active = value; Invalidate(); }
    }

    public SidebarNavButton()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 9.3F, FontStyle.Bold);
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        Color bg = active ? Color.FromArgb(29, 39, 57) : hovered ? Color.FromArgb(23, 31, 46) : Color.FromArgb(16, 22, 33);
        Color fg = active ? Color.FromArgb(238, 243, 250) : hovered ? Color.FromArgb(210, 220, 235) : Color.FromArgb(142, 158, 181);
        Color iconColor = active ? Color.FromArgb(59, 130, 246) : fg;

        using var path = RoundedCard.CreateRoundedPath(new RectangleF(0, 0, Width - 1, Height - 1), 8);
        using var bgBrush = new SolidBrush(bg);
        e.Graphics.FillPath(bgBrush, path);

        if (active)
        {
            using var barBrush = new SolidBrush(Color.FromArgb(59, 130, 246));
            using var barPath = RoundedCard.CreateRoundedPath(new RectangleF(3, 10, 3.5f, Height - 20), 2);
            e.Graphics.FillPath(barBrush, barPath);
        }

        AppIcons.DrawIcon(e.Graphics, IconKind, new Rectangle(16, (Height - 18) / 2, 18, 18), iconColor);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(44, 0, Width - 50, Height), fg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}

internal sealed class StudioButton : Control
{
    private bool hovered;
    private bool pressed;

    public AppIconKind IconKind { get; set; } = AppIconKind.None;
    public Color FillColor { get; set; } = Color.FromArgb(59, 130, 246);
    public Color HoverColor { get; set; } = Color.FromArgb(79, 146, 255);

    public StudioButton()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 9.2F, FontStyle.Bold);
        ForeColor = Color.White;
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color baseBg = !Enabled ? Color.FromArgb(24, 32, 46) : hovered ? HoverColor : FillColor;
        Color fg = !Enabled ? Color.FromArgb(92, 106, 128) : ForeColor;

        var rect = pressed && Enabled ? new RectangleF(1, 1, Width - 3, Height - 3) : new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = RoundedCard.CreateRoundedPath(rect, 9);
        using var fill = new SolidBrush(baseBg);
        e.Graphics.FillPath(fill, path);

        if (IconKind != AppIconKind.None)
        {
            Size textSize = TextRenderer.MeasureText(Text, Font);
            int totalW = 16 + 8 + textSize.Width;
            int startX = Math.Max(12, (Width - totalW) / 2);
            AppIcons.DrawIcon(e.Graphics, IconKind, new Rectangle(startX, (Height - 16) / 2, 16, 16), fg);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(startX + 24, 0, textSize.Width + 4, Height), fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }
        else
        {
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        }
    }
}

internal sealed class StatusPill : Control
{
    public Color AccentColor { get; set; } = Color.FromArgb(16, 185, 129);
    public bool IsPulsing { get; set; }

    public StatusPill()
    {
        DoubleBuffered = true;
        Font = new Font("Segoe UI", 8.5F, FontStyle.Bold);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = RoundedCard.CreateRoundedPath(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8);
        using var fill = new SolidBrush(Color.FromArgb(22, 30, 44));
        using var border = new Pen(Color.FromArgb(44, 58, 82), 1);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(border, path);

        using var dotBrush = new SolidBrush(AccentColor);
        e.Graphics.FillEllipse(dotBrush, 14, (Height - 8) / 2f, 8, 8);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(28, 0, Width - 34, Height), AccentColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

internal sealed class ModernSwitch : Control
{
    private bool check;
    public event EventHandler? CheckedChanged;

    public bool Checked
    {
        get => check;
        set
        {
            if (check == value) return;
            check = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ModernSwitch()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        ForeColor = Color.FromArgb(238, 243, 250);
    }

    protected override void OnClick(EventArgs e)
    {
        if (Enabled) Checked = !Checked;
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color trackColor = !Enabled ? Color.FromArgb(32, 42, 60) : check ? Color.FromArgb(59, 130, 246) : Color.FromArgb(52, 66, 90);
        using var trackPath = RoundedCard.CreateRoundedPath(new RectangleF(0, (Height - 24) / 2f, 44, 24), 12);
        using var trackBrush = new SolidBrush(trackColor);
        e.Graphics.FillPath(trackBrush, trackPath);

        float thumbX = check ? 23 : 3;
        using var thumbBrush = new SolidBrush(Color.White);
        e.Graphics.FillEllipse(thumbBrush, thumbX, (Height - 18) / 2f, 18, 18);

        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(56, 0, Width - 56, Height),
            Enabled ? ForeColor : Color.FromArgb(110, 124, 145),
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

internal sealed class ModernSlider : Control
{
    private int min = 0, max = 100, val = 50;
    private bool dragging;

    public int Minimum { get => min; set { min = value; Invalidate(); } }
    public int Maximum { get => max; set { max = Math.Max(min + 1, value); Invalidate(); } }
    public Color AccentColor { get; set; } = Color.FromArgb(59, 130, 246);
    public event EventHandler? ValueChanged;

    public int Value
    {
        get => val;
        set
        {
            int clamped = Math.Clamp(value, min, max);
            if (clamped == val) return;
            val = clamped;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public ModernSlider()
    {
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
    }

    private void UpdateFromMouse(int x)
    {
        if (!Enabled) return;
        float ratio = Math.Clamp((x - 10f) / Math.Max(1, Width - 20f), 0f, 1f);
        Value = min + (int)Math.Round(ratio * (max - min));
    }

    protected override void OnMouseDown(MouseEventArgs e) { dragging = true; UpdateFromMouse(e.X); base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (dragging) UpdateFromMouse(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e) { dragging = false; base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int cy = Height / 2;
        float trackW = Math.Max(10, Width - 20);
        float ratio = (val - min) / (float)(max - min);
        float fillW = trackW * ratio;

        using var trackPath = RoundedCard.CreateRoundedPath(new RectangleF(10, cy - 3, trackW, 6), 3);
        using var trackBrush = new SolidBrush(Color.FromArgb(40, 52, 74));
        e.Graphics.FillPath(trackBrush, trackPath);

        if (fillW > 2)
        {
            using var fillPath = RoundedCard.CreateRoundedPath(new RectangleF(10, cy - 3, fillW, 6), 3);
            using var fillBrush = new SolidBrush(Enabled ? AccentColor : Color.FromArgb(75, 90, 114));
            e.Graphics.FillPath(fillBrush, fillPath);
        }

        float tx = 10 + fillW;
        using var thumbBrush = new SolidBrush(Enabled ? Color.White : Color.FromArgb(142, 158, 181));
        using var ringPen = new Pen(Enabled ? AccentColor : Color.FromArgb(75, 90, 114), 2.5f);
        e.Graphics.FillEllipse(thumbBrush, tx - 8, cy - 8, 16, 16);
        e.Graphics.DrawEllipse(ringPen, tx - 8, cy - 8, 16, 16);
    }
}

internal sealed class DarkComboBox : ComboBox
{
    public DarkComboBox()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        BackColor = Color.FromArgb(29, 39, 57);
        ForeColor = Color.FromArgb(238, 243, 250);
        ItemHeight = 32;
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        Color bg = selected ? Color.FromArgb(59, 130, 246) : Color.FromArgb(29, 39, 57);
        using var brush = new SolidBrush(bg);
        e.Graphics.FillRectangle(brush, e.Bounds);
        string text = Items[e.Index]?.ToString() ?? "";
        TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height),
            Color.FromArgb(238, 243, 250), TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}

internal sealed class CursorPreviewPanel : RoundedCard
{
    private Point cursorPos = new(110, 110);
    private DateTime clickAt = DateTime.MinValue;
    private readonly System.Windows.Forms.Timer animTimer = new() { Interval = 16 };

    public Color RingColor { get; set; } = Color.FromArgb(255, 205, 55);
    public float RingOpacity { get; set; } = 0.65f;
    public int RingSize { get; set; } = 90;
    public bool HighlightEnabled { get; set; } = true;

    public CursorPreviewPanel()
    {
        FillColor = Color.FromArgb(14, 19, 28);
        BorderColor = Color.FromArgb(39, 51, 72);
        CornerRadius = 12;
        animTimer.Tick += (_, _) => Invalidate();
        animTimer.Start();
    }

    protected override void OnMouseMove(MouseEventArgs e) { cursorPos = e.Location; base.OnMouseMove(e); }
    protected override void OnMouseDown(MouseEventArgs e) { clickAt = DateTime.UtcNow; base.OnMouseDown(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        // Subtle grid dots
        using var dotBrush = new SolidBrush(Color.FromArgb(32, 44, 64));
        for (int gx = 20; gx < Width - 10; gx += 24)
            for (int gy = 20; gy < Height - 10; gy += 24)
                e.Graphics.FillEllipse(dotBrush, gx, gy, 2, 2);

        if (HighlightEnabled)
        {
            float age = (float)(DateTime.UtcNow - clickAt).TotalMilliseconds;
            float pulse = age is >= 0 and < 450 ? 1f - age / 450f : 0f;
            float radius = RingSize / 2f + pulse * RingSize * 0.25f;
            int alphaFill = (int)(60 * RingOpacity);
            int alphaStroke = (int)(255 * RingOpacity);

            using var fill = new SolidBrush(Color.FromArgb(alphaFill, RingColor));
            using var pen = new Pen(Color.FromArgb(alphaStroke, RingColor), 2.5f);
            e.Graphics.FillEllipse(fill, cursorPos.X - radius, cursorPos.Y - radius, radius * 2, radius * 2);
            e.Graphics.DrawEllipse(pen, cursorPos.X - radius, cursorPos.Y - radius, radius * 2, radius * 2);
        }

        // Minimal pointer arrow
        var arrow = new[] {
            cursorPos,
            new Point(cursorPos.X, cursorPos.Y + 14),
            new Point(cursorPos.X + 4, cursorPos.Y + 11),
            new Point(cursorPos.X + 9, cursorPos.Y + 10)
        };
        using var arrowBrush = new SolidBrush(Color.White);
        e.Graphics.FillPolygon(arrowBrush, arrow);

        TextRenderer.DrawText(e.Graphics, "Arahkan & klik di sini", new Font("Segoe UI", 8F),
            new Rectangle(0, Height - 26, Width, 20), Color.FromArgb(142, 158, 181),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) animTimer.Dispose();
        base.Dispose(disposing);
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
        float pulse = age is >= 0 and < 500 ? 1f - age / 500f : 0f;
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
