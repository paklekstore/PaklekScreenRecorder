using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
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
    private readonly SidebarNavButton navMedia = new();
    private readonly SidebarNavButton navMouse = new();
    private readonly SidebarNavButton navOutput = new();

    // Persistent Settings Controls: Screen
    private readonly DarkComboBox monitorBox = new();
    private readonly DarkComboBox fpsBox = new();
    private readonly Label monitorInfoLabel = new();

    // Persistent Settings Controls: Audio Input & Draggable Webcam + Green Screen
    private readonly ModernSwitch audioSwitch = new();
    private readonly DarkComboBox audioBox = new();
    private readonly ModernSwitch webcamSwitch = new();
    private readonly DarkComboBox webcamBox = new();
    private readonly DarkComboBox webcamShapeBox = new();
    private readonly DarkComboBox webcamPosBox = new();
    private readonly DarkComboBox webcamSizeBox = new();
    private readonly ModernSwitch webcamBorderSwitch = new();
    private readonly ModernSwitch greenScreenSwitch = new();
    private readonly StudioButton keyColorButton = new();
    private readonly ModernSlider similaritySlider = new();
    private readonly ModernSlider blendSlider = new();
    private readonly Label similarityValue = new();
    private readonly Label blendValue = new();
    private readonly Label mediaStatusLabel = new();

    // Persistent Settings Controls: Mouse & Storage
    private readonly TextBox folderBox = new();
    private readonly ModernSwitch highlightSwitch = new();
    private readonly ModernSlider opacitySlider = new();
    private readonly ModernSlider sizeSlider = new();
    private readonly Label opacityValue = new();
    private readonly Label sizeValue = new();
    private readonly StudioButton colorButton = new();

    // Recording & Overlay State
    private readonly System.Windows.Forms.Timer recordingTimer = new() { Interval = 250 };
    private readonly Stopwatch recordingStopwatch = new();
    private Process? recorder;
    private CursorOverlay? cursorOverlay;
    private WebcamOverlay? webcamOverlay;
    private Point? savedWebcamLocation;
    private CursorPreviewPanel? activeCursorPreview;
    private LiveCompositePreviewPanel? activeLivePreview;
    private StudioButton? activePreviewToggleBtn;
    private bool paused;
    private string outputFile = "";
    private Color highlightColor = Color.FromArgb(255, 205, 55);
    private Color keyColor = Color.FromArgb(0, 177, 64);
    private string currentPage = "home";
    private IntPtr runtimeIconHandle = IntPtr.Zero;
    private bool isLoadingSettings;
    private RecorderSettings settings = new();
    private static readonly string SettingsFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "PaklekScreenRecorder",
        "settings.json"
    );

    public MainForm()
    {
        Text = "Paklek Screen Recorder";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1060, 740);
        Size = new Size(1260, 860);
        BackColor = Bg;
        ForeColor = MainText;
        Font = new Font("Segoe UI", 9.5F);
        DoubleBuffered = true;

        settings = LoadSettingsFromDisk();

        ApplyWindowIcon();
        InitializePersistentControls();
        BuildShell();
        RefreshMonitorList();
        ApplyLoadedSettingsToControls();
        _ = RefreshMediaDevicesAsync();
        ShowPage("home");

        recordingTimer.Tick += (_, _) => UpdateTimerDisplay();

        FormClosing += (_, _) =>
        {
            recordingTimer.Stop();
            recordingTimer.Dispose();
            StopWebcamPreview();
            StopCursorOverlay();
            StopWebcamOverlay();
            if (recorder is { HasExited: false }) StopRecording();
            SaveSettings();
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
            string icoPath = Path.Combine(AppContext.BaseDirectory, "assets", "app.ico");
            if (File.Exists(icoPath))
            {
                Icon = new Icon(icoPath);
                return;
            }

            string exePath = Application.ExecutablePath;
            if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
            {
                var assocIcon = Icon.ExtractAssociatedIcon(exePath);
                if (assocIcon != null)
                {
                    Icon = assocIcon;
                    return;
                }
            }

            using var bmp = AppIcons.RenderAppLogoBitmap(64);
            runtimeIconHandle = bmp.GetHicon();
            Icon = Icon.FromHandle(runtimeIconHandle);
        }
        catch { /* Fallback to default icon if unavailable */ }
    }

    private void InitializePersistentControls()
    {
        // Monitor & FPS dropdowns
        monitorBox.Font = new Font("Segoe UI", 9.5F);
        monitorBox.SelectedIndexChanged += (_, _) =>
        {
            UpdateMonitorInfoLabel();
            PushOptionsToLivePreview();
            SaveSettings();
        };

        fpsBox.Font = new Font("Segoe UI", 9.5F);
        fpsBox.Items.AddRange(new object[] { "15 FPS", "24 FPS", "30 FPS", "60 FPS" });
        fpsBox.SelectedItem = "30 FPS";
        fpsBox.SelectedIndexChanged += (_, _) =>
        {
            PushOptionsToLivePreview();
            SaveSettings();
        };

        // Audio Input controls
        audioSwitch.Checked = false;
        audioSwitch.CheckedChanged += (_, _) =>
        {
            UpdateMediaControlsState();
            PushOptionsToLivePreview();
            SaveSettings();
        };
        audioBox.Font = new Font("Segoe UI", 9.5F);
        audioBox.SelectedIndexChanged += (_, _) => SaveSettings();

        // Webcam Source & Draggable Overlay controls
        webcamSwitch.Checked = false;
        webcamSwitch.CheckedChanged += (_, _) =>
        {
            UpdateMediaControlsState();
            SyncWebcamPreviewState();
            SaveSettings();
        };
        webcamBox.Font = new Font("Segoe UI", 9.5F);
        webcamBox.SelectedIndexChanged += (_, _) =>
        {
            if (!isLoadingSettings) SyncWebcamPreviewState();
            SaveSettings();
        };

        webcamShapeBox.Font = new Font("Segoe UI", 9.5F);
        webcamShapeBox.Items.AddRange(new object[]
        {
            new WebcamShapeChoice("Tanpa Bingkai (Bebas)", WebcamShape.Frameless),
            new WebcamShapeChoice("Kotak (Rounded)", WebcamShape.Square),
            new WebcamShapeChoice("Bulat (Lingkaran)", WebcamShape.Circle)
        });
        webcamShapeBox.SelectedIndex = 0;
        webcamShapeBox.SelectedIndexChanged += (_, _) =>
        {
            UpdateWebcamLiveOptions();
            SaveSettings();
        };

        webcamPosBox.Font = new Font("Segoe UI", 9.5F);
        webcamPosBox.Items.AddRange(new object[]
        {
            new WebcamPositionChoice("Kanan Bawah", WebcamCorner.BottomRight),
            new WebcamPositionChoice("Kiri Bawah", WebcamCorner.BottomLeft),
            new WebcamPositionChoice("Kanan Atas", WebcamCorner.TopRight),
            new WebcamPositionChoice("Kiri Atas", WebcamCorner.TopLeft)
        });
        webcamPosBox.SelectedIndex = 0;
        webcamPosBox.SelectedIndexChanged += (_, _) =>
        {
            if (isLoadingSettings) return;
            savedWebcamLocation = null;
            if (webcamOverlay != null && monitorBox.SelectedItem is MonitorChoice m)
            {
                var corner = (webcamPosBox.SelectedItem as WebcamPositionChoice)?.Corner ?? WebcamCorner.BottomRight;
                webcamOverlay.Location = ComputeWebcamStartLocation(m.Bounds, webcamOverlay.Width, webcamOverlay.Height, corner);
                savedWebcamLocation = webcamOverlay.Location;
            }
            PushOptionsToLivePreview();
            SaveSettings();
        };

        webcamSizeBox.Font = new Font("Segoe UI", 9.5F);
        webcamSizeBox.Items.AddRange(new object[]
        {
            new WebcamSizeChoice("Kecil (200 px)", 200),
            new WebcamSizeChoice("Sedang (280 px)", 280),
            new WebcamSizeChoice("Besar (360 px)", 360)
        });
        webcamSizeBox.SelectedIndex = 1;
        webcamSizeBox.SelectedIndexChanged += (_, _) =>
        {
            PushOptionsToLivePreview();
            SaveSettings();
        };

        webcamBorderSwitch.Checked = false;
        webcamBorderSwitch.CheckedChanged += (_, _) =>
        {
            UpdateWebcamLiveOptions();
            SaveSettings();
        };

        // Green Screen (Chroma Key) controls
        greenScreenSwitch.Checked = false;
        greenScreenSwitch.CheckedChanged += (_, _) =>
        {
            UpdateMediaControlsState();
            UpdateWebcamLiveOptions();
            SaveSettings();
        };

        similaritySlider.Minimum = 5;
        similaritySlider.Maximum = 45;
        similaritySlider.Value = 18;
        similaritySlider.ValueChanged += (_, _) =>
        {
            similarityValue.Text = $"{similaritySlider.Value}%";
            UpdateWebcamLiveOptions();
            SaveSettings();
        };

        blendSlider.Minimum = 0;
        blendSlider.Maximum = 25;
        blendSlider.Value = 8;
        blendSlider.ValueChanged += (_, _) =>
        {
            blendValue.Text = $"{blendSlider.Value}%";
            UpdateWebcamLiveOptions();
            SaveSettings();
        };

        similarityValue.Text = $"{similaritySlider.Value}%";
        blendValue.Text = $"{blendSlider.Value}%";

        keyColorButton.Click += (_, _) => ChooseKeyColor();

        mediaStatusLabel.Text = "Mendeteksi mikrofon dan webcam via FFmpeg DirectShow...";
        mediaStatusLabel.ForeColor = Muted;
        mediaStatusLabel.Font = new Font("Segoe UI", 8.5F);

        // Output folder
        folderBox.Text = GetDefaultOutputFolder();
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
            SaveSettings();
        };

        opacitySlider.Minimum = 10;
        opacitySlider.Maximum = 100;
        opacitySlider.Value = 65;
        opacitySlider.ValueChanged += (_, _) =>
        {
            opacityValue.Text = $"{opacitySlider.Value}%";
            UpdateOverlaySettings();
            SaveSettings();
        };

        sizeSlider.Minimum = 30;
        sizeSlider.Maximum = 220;
        sizeSlider.Value = 90;
        sizeSlider.ValueChanged += (_, _) =>
        {
            sizeValue.Text = $"{sizeSlider.Value} px";
            UpdateOverlaySettings();
            SaveSettings();
        };

        opacityValue.Text = $"{opacitySlider.Value}%";
        sizeValue.Text = $"{sizeSlider.Value} px";

        colorButton.Click += (_, _) => ChooseHighlightColor();
        UpdateMediaControlsState();
    }

    private void BuildShell()
    {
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
        ConfigureNav(navScreen, "Pengaturan Layar", AppIconKind.Monitor, 170, "screen");
        ConfigureNav(navMedia, "Audio & Webcam", AppIconKind.Webcam, 218, "media");
        ConfigureNav(navMouse, "Pengaturan Mouse", AppIconKind.Mouse, 266, "mouse");
        ConfigureNav(navOutput, "Penyimpanan", AppIconKind.Folder, 314, "output");
        sidebar.Controls.AddRange(new Control[] { navHome, navScreen, navMedia, navMouse, navOutput });

        var sidebarBottom = new Panel { Dock = DockStyle.Bottom, Height = 68, BackColor = SidebarBg };
        var sideLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Line };
        sidebarBottom.Controls.Add(sideLine);
        AddLabel(sidebarBottom, "Paklek Recorder", 4, 16, 200, 18, 8.5F, true, MainText);
        AddLabel(sidebarBottom, "MP4 · H.264 · Tanpa Watermark", 4, 36, 210, 18, 8F, false, Green);
        sidebar.Controls.Add(sidebarBottom);

        var main = new Panel { Dock = DockStyle.Fill, BackColor = Bg };

        var topbar = new Panel { Dock = DockStyle.Top, Height = 88, BackColor = Bg, Padding = new Padding(32, 16, 32, 10) };
        pageTitle.Font = new Font("Segoe UI", 20, FontStyle.Bold);
        pageTitle.ForeColor = MainText;
        pageTitle.Location = new Point(32, 16);
        pageTitle.AutoSize = true;
        pageTitle.UseMnemonic = false;

        pageSubtitle.Font = new Font("Segoe UI", 9.2F);
        pageSubtitle.ForeColor = Muted;
        pageSubtitle.Location = new Point(33, 52);
        pageSubtitle.AutoSize = true;
        pageSubtitle.UseMnemonic = false;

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
        if (currentPage != page)
            StopWebcamPreview();

        currentPage = page;
        activeCursorPreview = null;
        content.SuspendLayout();
        content.Controls.Clear();

        foreach (var (btn, key) in new[]
        {
            (navHome, "home"),
            (navScreen, "screen"),
            (navMedia, "media"),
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
            case "media":
                pageTitle.Text = "Audio & Webcam";
                pageSubtitle.Text = "Atur mikrofon, Green Screen (hapus latar belakang), dan kamera mengambang tanpa bingkai.";
                BuildMediaPage();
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

        // Live Composite Recording Preview Card (Screen + Webcam Green Screen + Cursor Highlight)
        var previewCard = MakeCard(
            "Pratinjau Live Rekaman",
            "Menampilkan layar sumber, webcam Green Screen, dan sorotan mouse persis seperti hasil rekaman. Geser webcam langsung di sini.",
            8,
            378
        );

        var previewPanel = CreateAttachedLivePreview(previewCard, 24, 78, w - 48, 246);
        previewPanel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        var toggleBtn = new StudioButton
        {
            Text = "Hentikan Pratinjau",
            IconKind = AppIconKind.Video,
            FillColor = CardAlt,
            HoverColor = Color.FromArgb(40, 52, 74),
            ForeColor = MainText,
            Size = new Size(176, 36),
            Location = new Point(24, 332),
            Anchor = AnchorStyles.Top | AnchorStyles.Left
        };
        toggleBtn.Click += (_, _) => ToggleWebcamPreviewManually();
        activePreviewToggleBtn = toggleBtn;
        previewCard.Controls.Add(toggleBtn);

        var quickMedia = new StudioButton
        {
            Text = "Atur Audio & Cam",
            IconKind = AppIconKind.Webcam,
            FillColor = Blue,
            HoverColor = BlueHover,
            ForeColor = Color.White,
            Size = new Size(172, 36),
            Location = new Point(w - 196, 332),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        quickMedia.Click += (_, _) => ShowPage("media");
        previewCard.Controls.Add(quickMedia);

        var openFolderBtn = new StudioButton
        {
            Text = "Buka Folder",
            IconKind = AppIconKind.OpenFolder,
            FillColor = CardAlt,
            HoverColor = Color.FromArgb(40, 52, 74),
            ForeColor = MainText,
            Size = new Size(138, 36),
            Location = new Point(w - 346, 332),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        openFolderBtn.Click += (_, _) => OpenOutputFolder();
        previewCard.Controls.Add(openFolderBtn);

        content.Controls.Add(previewCard);

        var statsGrid = new TableLayoutPanel
        {
            Location = new Point(32, 400),
            Size = new Size(w, 114),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Bg,
            Margin = Padding.Empty
        };
        statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
        statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
        statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
        statsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));

        string fpsText = fpsBox.SelectedItem?.ToString() ?? "30 FPS";
        string audioText = audioSwitch.Checked ? (audioBox.SelectedItem?.ToString() ?? "Mikrofon Aktif") : "Nonaktif (Mute)";
        var shape = (webcamShapeBox.SelectedItem as WebcamShapeChoice)?.Shape ?? WebcamShape.Frameless;
        string shapeLabel = shape == WebcamShape.Circle ? "Bulat" : shape == WebcamShape.Square ? "Kotak" : "Tanpa Bingkai";
        string gsText = greenScreenSwitch.Checked ? " · Green Screen" : "";
        string webcamText = webcamSwitch.Checked ? $"{shapeLabel}{gsText}" : "Nonaktif";
        string mouseText = highlightSwitch.Checked ? $"Aktif · {opacitySlider.Value}%" : "Nonaktif";

        statsGrid.Controls.Add(BuildStatCard("SUMBER LAYAR", $"{monitorBox.SelectedItem} · {fpsText}", AppIconKind.Monitor, Blue, 0), 0, 0);
        statsGrid.Controls.Add(BuildStatCard("INPUT AUDIO", audioText, AppIconKind.Mic, Green, 8), 1, 0);
        statsGrid.Controls.Add(BuildStatCard("WEBCAM OVERLAY", webcamText, AppIconKind.Webcam, Amber, 8), 2, 0);
        statsGrid.Controls.Add(BuildStatCard("SOROTAN MOUSE", mouseText, AppIconKind.Mouse, Blue, 8), 3, 0);
        content.Controls.Add(statsGrid);

        SyncWebcamPreviewState();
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

        var iconBox = new Panel { Location = new Point(16, 18), Size = new Size(34, 34), BackColor = Color.Transparent };
        iconBox.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var bgBrush = new SolidBrush(Color.FromArgb(26, accent));
            using var path = RoundedCard.CreateRoundedPath(new Rectangle(0, 0, 33, 33), 8);
            e.Graphics.FillPath(bgBrush, path);
            AppIcons.DrawIcon(e.Graphics, icon, new Rectangle(8, 8, 18, 18), accent);
        };
        card.Controls.Add(iconBox);

        AddLabel(card, heading, 58, 24, 150, 18, 7.6F, true, Muted);
        var valLabel = AddLabel(card, value, 16, 68, 200, 26, 10.2F, true, MainText);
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

    private void BuildMediaPage()
    {
        var audioCard = MakeCard("Sumber Audio Input (Mikrofon)", "Rekam suara narasi dari mikrofon atau antarmuka audio Windows (DirectShow).", 8, 224);
        int innerW = audioCard.Width - 48;

        audioSwitch.Location = new Point(24, 82);
        audioSwitch.Size = new Size(340, 32);
        audioSwitch.Text = "Rekam Audio Input (AAC 192 kbps)";
        audioCard.Controls.Add(audioSwitch);

        var refreshBtn = new StudioButton
        {
            Text = "Muat Ulang Perangkat",
            IconKind = AppIconKind.Refresh,
            FillColor = CardAlt,
            HoverColor = Color.FromArgb(40, 52, 74),
            ForeColor = MainText,
            Size = new Size(188, 34),
            Location = new Point(audioCard.Width - 212, 80),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        refreshBtn.Click += async (_, _) => await RefreshMediaDevicesAsync();
        audioCard.Controls.Add(refreshBtn);

        AddLabel(audioCard, "Perangkat Mikrofon / Audio", 24, 124, 260, 20, 9F, true, MainText);
        audioBox.Location = new Point(24, 150);
        audioBox.Size = new Size(innerW, 40);
        audioBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        audioCard.Controls.Add(audioBox);

        mediaStatusLabel.Location = new Point(24, 194);
        mediaStatusLabel.Size = new Size(innerW, 20);
        mediaStatusLabel.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        audioCard.Controls.Add(mediaStatusLabel);

        // Webcam Source + Green Screen Chroma Key + Live Preview Card
        var camCard = MakeCard("Sumber Webcam, Bentuk & Green Screen", "Hapus latar belakang hijau agar hanya orangnya yang tampil di atas layar utama.", 248, 500);
        int previewAreaW = 264;
        int leftW = Math.Max(420, innerW - previewAreaW - 24);

        webcamSwitch.Location = new Point(24, 82);
        webcamSwitch.Size = new Size(Math.Max(280, leftW - 224), 32);
        webcamSwitch.Text = "Aktifkan Overlay Webcam";
        webcamSwitch.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        camCard.Controls.Add(webcamSwitch);

        webcamBorderSwitch.Location = new Point(24 + leftW - 220, 82);
        webcamBorderSwitch.Size = new Size(220, 32);
        webcamBorderSwitch.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        webcamBorderSwitch.Text = "Tampilkan Bingkai Tepi";
        camCard.Controls.Add(webcamBorderSwitch);

        AddLabel(camCard, "Perangkat Kamera / Webcam", 24, 126, 260, 20, 9F, true, MainText);
        webcamBox.Location = new Point(24, 152);
        webcamBox.Size = new Size(leftW, 40);
        webcamBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        camCard.Controls.Add(webcamBox);

        int colW = Math.Max(130, (leftW - 28) / 3);
        AddLabel(camCard, "Bentuk Area", 24, 204, colW, 20, 8.8F, true, Muted);
        webcamShapeBox.Location = new Point(24, 226);
        webcamShapeBox.Size = new Size(colW, 38);
        webcamShapeBox.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        camCard.Controls.Add(webcamShapeBox);

        AddLabel(camCard, "Posisi Awal", 24 + colW + 14, 204, colW, 20, 8.8F, true, Muted);
        webcamPosBox.Location = new Point(24 + colW + 14, 226);
        webcamPosBox.Size = new Size(colW, 38);
        webcamPosBox.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        camCard.Controls.Add(webcamPosBox);

        AddLabel(camCard, "Ukuran Tampilan", 24 + (colW + 14) * 2, 204, leftW - (colW + 14) * 2, 20, 8.8F, true, Muted);
        webcamSizeBox.Location = new Point(24 + (colW + 14) * 2, 226);
        webcamSizeBox.Size = new Size(leftW - (colW + 14) * 2, 38);
        webcamSizeBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        camCard.Controls.Add(webcamSizeBox);

        // Green Screen Section
        var gsSep = new Panel
        {
            Location = new Point(24, 282),
            Size = new Size(leftW, 1),
            BackColor = Line,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };
        camCard.Controls.Add(gsSep);

        greenScreenSwitch.Location = new Point(24, 298);
        greenScreenSwitch.Size = new Size(Math.Max(260, leftW - 156), 32);
        greenScreenSwitch.Text = "Hapus Background (Green Screen)";
        greenScreenSwitch.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        camCard.Controls.Add(greenScreenSwitch);

        keyColorButton.Text = "Warna Key";
        keyColorButton.IconKind = AppIconKind.Palette;
        keyColorButton.FillColor = keyColor;
        keyColorButton.HoverColor = keyColor;
        keyColorButton.ForeColor = keyColor.GetBrightness() > 0.55 ? Color.Black : Color.White;
        keyColorButton.Size = new Size(144, 36);
        keyColorButton.Location = new Point(24 + leftW - 144, 296);
        keyColorButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        camCard.Controls.Add(keyColorButton);

        int halfW = Math.Max(180, (leftW - 22) / 2);
        AddLabel(camCard, "Sensitivitas Warna (Similarity)", 24, 348, halfW - 56, 20, 8.8F, true, MainText);
        similarityValue.Location = new Point(24 + halfW - 56, 348);
        similarityValue.Size = new Size(56, 20);
        similarityValue.TextAlign = ContentAlignment.MiddleRight;
        similarityValue.Font = new Font("Consolas", 9F, FontStyle.Bold);
        similarityValue.ForeColor = Green;
        camCard.Controls.Add(similarityValue);

        similaritySlider.Location = new Point(24, 374);
        similaritySlider.Size = new Size(halfW, 28);
        similaritySlider.AccentColor = Green;
        camCard.Controls.Add(similaritySlider);

        AddLabel(camCard, "Kehalusan Tepi (Edge Blend)", 24 + halfW + 22, 348, halfW - 56, 20, 8.8F, true, MainText);
        blendValue.Location = new Point(24 + leftW - 56, 348);
        blendValue.Size = new Size(56, 20);
        blendValue.TextAlign = ContentAlignment.MiddleRight;
        blendValue.Font = new Font("Consolas", 9F, FontStyle.Bold);
        blendValue.ForeColor = Green;
        blendValue.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        camCard.Controls.Add(blendValue);

        blendSlider.Location = new Point(24 + halfW + 22, 374);
        blendSlider.Size = new Size(leftW - halfW - 22, 28);
        blendSlider.AccentColor = Green;
        blendSlider.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        camCard.Controls.Add(blendSlider);

        AddLabel(camCard, "Pilih 'Tanpa Bingkai' + matikan 'Tampilkan Bingkai Tepi' + aktifkan Green Screen agar hanya orangnya yang tampil.", 24, 424, leftW, 42, 8.5F, false, Muted);

        // Right Column: Embedded Live Composite Preview (Screen + Webcam Green Screen + Cursor Highlight)
        int previewX = 24 + leftW + 24;
        var previewLabel = AddLabel(camCard, "Pratinjau Live (Layar + Webcam)", previewX, 82, previewAreaW, 20, 8.8F, true, Muted);
        previewLabel.Anchor = AnchorStyles.Top | AnchorStyles.Right;

        var previewPanel = CreateAttachedLivePreview(camCard, previewX, 108, previewAreaW, 204);
        previewPanel.Anchor = AnchorStyles.Top | AnchorStyles.Right;

        var previewToggleBtn = new StudioButton
        {
            Text = "Hentikan Pratinjau",
            IconKind = AppIconKind.Webcam,
            FillColor = CardAlt,
            HoverColor = Color.FromArgb(40, 52, 74),
            ForeColor = MainText,
            Location = new Point(previewX, 326),
            Size = new Size(previewAreaW, 38),
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        previewToggleBtn.Click += (_, _) => ToggleWebcamPreviewManually();
        activePreviewToggleBtn = previewToggleBtn;
        camCard.Controls.Add(previewToggleBtn);

        var previewHint = AddLabel(camCard, "Geser webcam langsung di kotak pratinjau untuk mengatur posisinya di atas layar utama sebelum merekam.", previewX, 374, previewAreaW, 56, 8F, false, Muted);
        previewHint.Anchor = AnchorStyles.Top | AnchorStyles.Right;

        UpdateMediaControlsState();
        content.Controls.Add(audioCard);
        content.Controls.Add(camCard);

        SyncWebcamPreviewState();
    }

    private void BuildMousePage()
    {
        var card = MakeCard("Sorotan Kursor & Efek Klik", "Lingkaran visual mengikuti pointer saat merekam agar penonton mudah mengikuti aksi Anda.", 8, 460);
        int innerW = card.Width - 48;

        highlightSwitch.Location = new Point(24, 88);
        highlightSwitch.Size = new Size(340, 32);
        highlightSwitch.Text = "Aktifkan Mouse Cursor Highlight";
        card.Controls.Add(highlightSwitch);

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

        var configCard = MakeCard(
            "Penyimpanan Pengaturan Otomatis",
            "Semua pilihan monitor, FPS, audio, webcam, green screen, posisi overlay, dan mouse tersimpan otomatis.",
            266,
            156
        );
        var pathInfo = AddLabel(configCard, $"File konfigurasi: {SettingsFilePath}", 24, 82, configCard.Width - 220, 22, 8.6F, false, Green);
        pathInfo.AutoEllipsis = true;
        pathInfo.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        var resetBtn = new StudioButton
        {
            Text = "Reset Default",
            IconKind = AppIconKind.Refresh,
            FillColor = CardAlt,
            HoverColor = Color.FromArgb(40, 52, 74),
            ForeColor = MainText,
            Location = new Point(24, 108),
            Size = new Size(162, 36)
        };
        resetBtn.Click += (_, _) => ResetSettingsToDefault();
        configCard.Controls.Add(resetBtn);

        content.Controls.Add(card);
        content.Controls.Add(configCard);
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
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        parent.Controls.Add(l);
        return l;
    }

    private void RefreshMonitorList()
    {
        bool prevLoading = isLoadingSettings;
        isLoadingSettings = true;
        monitorBox.Items.Clear();
        monitorBox.Items.Add(new MonitorChoice("Semua layar (Virtual Desktop)", SystemInformation.VirtualScreen, "__VIRTUAL__"));
        foreach (var screen in Screen.AllScreens)
        {
            string primary = screen.Primary ? " — Layar Utama" : "";
            monitorBox.Items.Add(new MonitorChoice(
                $"{screen.DeviceName}{primary}  |  {screen.Bounds.Width} × {screen.Bounds.Height}",
                screen.Bounds,
                screen.DeviceName));
        }

        int targetIndex = 0;
        if (!string.IsNullOrWhiteSpace(settings.MonitorDeviceName))
        {
            for (int i = 0; i < monitorBox.Items.Count; i++)
            {
                if (monitorBox.Items[i] is MonitorChoice mc &&
                    string.Equals(mc.DeviceId, settings.MonitorDeviceName, StringComparison.OrdinalIgnoreCase))
                {
                    targetIndex = i;
                    break;
                }
            }
        }
        monitorBox.SelectedIndex = targetIndex;
        isLoadingSettings = prevLoading;
        UpdateMonitorInfoLabel();
    }

    private async Task RefreshMediaDevicesAsync()
    {
        string ffmpeg = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        if (!File.Exists(ffmpeg))
        {
            bool prev = isLoadingSettings;
            isLoadingSettings = true;
            audioBox.Items.Clear();
            webcamBox.Items.Clear();
            audioBox.Items.Add("Tidak ada perangkat (ffmpeg.exe belum ditemukan)");
            webcamBox.Items.Add("Tidak ada kamera (ffmpeg.exe belum ditemukan)");
            audioBox.SelectedIndex = 0;
            webcamBox.SelectedIndex = 0;
            isLoadingSettings = prev;
            mediaStatusLabel.Text = "Letakkan ffmpeg.exe di folder aplikasi untuk mendeteksi mikrofon & webcam.";
            mediaStatusLabel.ForeColor = Amber;
            return;
        }

        mediaStatusLabel.Text = "Memindai perangkat audio dan webcam DirectShow...";
        mediaStatusLabel.ForeColor = Muted;

        var (audioDevices, videoDevices) = await Task.Run(() => QueryDirectShowDevices(ffmpeg));
        if (IsDisposed) return;

        bool prevLoading = isLoadingSettings;
        isLoadingSettings = true;

        audioBox.Items.Clear();
        if (audioDevices.Count == 0)
            audioBox.Items.Add("Tidak ada mikrofon terdeteksi");
        else
            foreach (var d in audioDevices) audioBox.Items.Add(d);
        audioBox.SelectedIndex = FindComboIndexByText(audioBox, settings.AudioDeviceName);

        webcamBox.Items.Clear();
        if (videoDevices.Count == 0)
            webcamBox.Items.Add("Tidak ada webcam terdeteksi");
        else
            foreach (var d in videoDevices) webcamBox.Items.Add(d);
        webcamBox.SelectedIndex = FindComboIndexByText(webcamBox, settings.WebcamDeviceName);

        isLoadingSettings = prevLoading;

        mediaStatusLabel.Text = $"Terdeteksi {audioDevices.Count} input audio dan {videoDevices.Count} sumber webcam.";
        mediaStatusLabel.ForeColor = Green;
        UpdateMediaControlsState();
        if (currentPage == "media") SyncWebcamPreviewState();
    }

    private static int FindComboIndexByText(ComboBox combo, string? target)
    {
        if (combo.Items.Count == 0) return -1;
        if (!string.IsNullOrWhiteSpace(target))
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (string.Equals(combo.Items[i]?.ToString(), target, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
        }
        return 0;
    }

    private static (List<string> Audio, List<string> Video) QueryDirectShowDevices(string ffmpegPath)
    {
        var audio = new List<string>();
        var video = new List<string>();

        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = ffmpegPath,
                    Arguments = "-hide_banner -list_devices true -f dshow -i dummy",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                }
            };
            proc.Start();
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit(4000);

            string mode = "";
            foreach (string rawLine in stderr.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (rawLine.Contains("DirectShow video devices", StringComparison.OrdinalIgnoreCase)) { mode = "video"; continue; }
                if (rawLine.Contains("DirectShow audio devices", StringComparison.OrdinalIgnoreCase)) { mode = "audio"; continue; }
                if (rawLine.Contains("Alternative name", StringComparison.OrdinalIgnoreCase)) continue;

                var match = Regex.Match(rawLine, @"""([^""]+)""(?:\s*\((video|audio)\))?", RegexOptions.IgnoreCase);
                if (!match.Success) continue;

                string devName = match.Groups[1].Value;
                string kind = match.Groups[2].Success ? match.Groups[2].Value.ToLowerInvariant() : mode;

                if (kind == "audio" && !audio.Contains(devName)) audio.Add(devName);
                else if (kind == "video" && !video.Contains(devName)) video.Add(devName);
            }
        }
        catch { /* Ignore enumeration errors */ }

        return (audio, video);
    }

    private void UpdateMediaControlsState()
    {
        bool hasAudio = audioBox.Items.Count > 0 && !(audioBox.SelectedItem?.ToString()?.StartsWith("Tidak ada") ?? true);
        bool hasCam = webcamBox.Items.Count > 0 && !(webcamBox.SelectedItem?.ToString()?.StartsWith("Tidak ada") ?? true);

        audioBox.Enabled = audioSwitch.Checked && hasAudio;
        bool camOn = webcamSwitch.Checked && hasCam;
        webcamBox.Enabled = webcamShapeBox.Enabled = webcamPosBox.Enabled = webcamSizeBox.Enabled = camOn;
        webcamBorderSwitch.Enabled = greenScreenSwitch.Enabled = camOn;

        bool gsOn = camOn && greenScreenSwitch.Checked;
        keyColorButton.Enabled = similaritySlider.Enabled = blendSlider.Enabled = gsOn;
    }

    private LiveCompositePreviewPanel CreateAttachedLivePreview(Control parent, int x, int y, int width, int height)
    {
        var panel = new LiveCompositePreviewPanel
        {
            Location = new Point(x, y),
            Size = new Size(width, height)
        };
        panel.WebcamLocationChanged += (screenPos, finished) =>
        {
            savedWebcamLocation = screenPos;
            if (finished) SaveSettings();
        };
        activeLivePreview = panel;
        parent.Controls.Add(panel);
        return panel;
    }

    private void PushOptionsToLivePreview()
    {
        if (activeLivePreview == null) return;
        Rectangle bounds = (monitorBox.SelectedItem as MonitorChoice)?.Bounds ?? SystemInformation.VirtualScreen;
        var shape = (webcamShapeBox.SelectedItem as WebcamShapeChoice)?.Shape ?? WebcamShape.Frameless;
        var corner = (webcamPosBox.SelectedItem as WebcamPositionChoice)?.Corner ?? WebcamCorner.BottomRight;
        int camSize = (webcamSizeBox.SelectedItem as WebcamSizeChoice)?.Width ?? 280;
        Point camPos = savedWebcamLocation ?? ComputeWebcamStartLocation(bounds, camSize, camSize, corner);
        string fpsText = fpsBox.SelectedItem?.ToString() ?? "30 FPS";

        activeLivePreview.SetSceneOptions(
            bounds,
            fpsText,
            audioSwitch.Checked,
            webcamSwitch.Checked,
            camPos,
            camSize,
            shape,
            webcamBorderSwitch.Checked,
            greenScreenSwitch.Checked,
            keyColor,
            similaritySlider.Value / 100f,
            blendSlider.Value / 100f,
            highlightSwitch.Checked,
            highlightColor,
            opacitySlider.Value / 100f,
            sizeSlider.Value
        );
    }

    private void UpdateWebcamLiveOptions()
    {
        var shape = (webcamShapeBox.SelectedItem as WebcamShapeChoice)?.Shape ?? WebcamShape.Frameless;
        float sim = similaritySlider.Value / 100f;
        float blend = blendSlider.Value / 100f;

        webcamOverlay?.SetVisualOptions(shape, webcamBorderSwitch.Checked, greenScreenSwitch.Checked, keyColor, sim, blend);
        PushOptionsToLivePreview();
    }

    private void SyncWebcamPreviewState()
    {
        if (activeLivePreview == null) return;
        PushOptionsToLivePreview();

        bool isRecordingNow = recorder is { HasExited: false };
        bool showOnPage = currentPage is "home" or "media";
        string? camDev = webcamBox.SelectedItem?.ToString();
        bool hasCam = !string.IsNullOrWhiteSpace(camDev) && !camDev.StartsWith("Tidak ada");
        string ffmpeg = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        bool canCamStream = webcamSwitch.Checked && hasCam && File.Exists(ffmpeg) && camDev != null;

        if (showOnPage && !isRecordingNow)
        {
            activeLivePreview.StartScreenPreview();
            if (canCamStream && camDev != null)
                activeLivePreview.StartCameraStream(ffmpeg, camDev);
            else
                activeLivePreview.StopCameraStream();

            if (activePreviewToggleBtn != null)
            {
                activePreviewToggleBtn.Text = "Jeda Pratinjau";
                activePreviewToggleBtn.Enabled = true;
            }
        }
        else
        {
            string msg = isRecordingNow
                ? "Sedang merekam...\nLayar & overlay aktif."
                : "Pratinjau dijeda.";
            activeLivePreview.StopAll(msg);
            if (activePreviewToggleBtn != null)
            {
                activePreviewToggleBtn.Text = isRecordingNow ? "Sedang Merekam..." : "Mulai Pratinjau";
                activePreviewToggleBtn.Enabled = !isRecordingNow;
            }
        }
    }

    private void ToggleWebcamPreviewManually()
    {
        if (activeLivePreview == null) return;
        if (activeLivePreview.IsScreenPreviewActive)
        {
            activeLivePreview.StopAll("Pratinjau dijeda.\nKlik Mulai untuk mengecek tampilan live.");
            if (activePreviewToggleBtn != null) activePreviewToggleBtn.Text = "Mulai Pratinjau";
        }
        else
        {
            SyncWebcamPreviewState();
        }
    }

    private void StopWebcamPreview()
    {
        if (activeLivePreview != null)
        {
            try { activeLivePreview.StopAll("Pratinjau dihentikan."); } catch { }
            activeLivePreview = null;
        }
        activePreviewToggleBtn = null;
    }

    private void ChooseKeyColor()
    {
        using var dialog = new ColorDialog { Color = keyColor, FullOpen = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            keyColor = dialog.Color;
            keyColorButton.FillColor = keyColor;
            keyColorButton.HoverColor = keyColor;
            keyColorButton.ForeColor = keyColor.GetBrightness() > 0.55 ? Color.Black : Color.White;
            UpdateWebcamLiveOptions();
            SaveSettings();
        }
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
        PushOptionsToLivePreview();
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
            SaveSettings();
        }
    }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Pilih folder hasil rekaman" };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            folderBox.Text = dialog.SelectedPath;
            SaveSettings();
        }
    }

    private static string GetDefaultOutputFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Paklek Recordings");

    private static RecorderSettings LoadSettingsFromDisk()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                string json = File.ReadAllText(SettingsFilePath);
                var loaded = JsonSerializer.Deserialize<RecorderSettings>(json);
                if (loaded != null) return loaded;
            }
        }
        catch { /* Fallback cleanly to defaults if JSON is corrupted */ }
        return new RecorderSettings();
    }

    private void ApplyLoadedSettingsToControls()
    {
        isLoadingSettings = true;
        try
        {
            // Screen & FPS
            if (!string.IsNullOrWhiteSpace(settings.Fps) && fpsBox.Items.Contains(settings.Fps))
                fpsBox.SelectedItem = settings.Fps;

            // Audio & Webcam switches
            audioSwitch.Checked = settings.AudioEnabled;
            webcamSwitch.Checked = settings.WebcamEnabled;

            // Webcam shape
            if (Enum.TryParse<WebcamShape>(settings.WebcamShape, true, out var parsedShape))
            {
                for (int i = 0; i < webcamShapeBox.Items.Count; i++)
                {
                    if (webcamShapeBox.Items[i] is WebcamShapeChoice sc && sc.Shape == parsedShape)
                    {
                        webcamShapeBox.SelectedIndex = i;
                        break;
                    }
                }
            }

            // Webcam corner
            if (Enum.TryParse<WebcamCorner>(settings.WebcamCorner, true, out var parsedCorner))
            {
                for (int i = 0; i < webcamPosBox.Items.Count; i++)
                {
                    if (webcamPosBox.Items[i] is WebcamPositionChoice pc && pc.Corner == parsedCorner)
                    {
                        webcamPosBox.SelectedIndex = i;
                        break;
                    }
                }
            }

            // Webcam size
            for (int i = 0; i < webcamSizeBox.Items.Count; i++)
            {
                if (webcamSizeBox.Items[i] is WebcamSizeChoice sz && sz.Width == settings.WebcamSize)
                {
                    webcamSizeBox.SelectedIndex = i;
                    break;
                }
            }

            webcamBorderSwitch.Checked = settings.WebcamBorder;

            // Saved floating overlay position (only apply if still inside virtual screen)
            if (settings.WebcamPosX.HasValue && settings.WebcamPosY.HasValue)
            {
                var pt = new Point(settings.WebcamPosX.Value, settings.WebcamPosY.Value);
                if (SystemInformation.VirtualScreen.Contains(pt))
                    savedWebcamLocation = pt;
            }

            // Green screen
            greenScreenSwitch.Checked = settings.GreenScreenEnabled;
            keyColor = Color.FromArgb(settings.KeyColorArgb);
            keyColorButton.FillColor = keyColor;
            keyColorButton.HoverColor = keyColor;
            keyColorButton.ForeColor = keyColor.GetBrightness() > 0.55 ? Color.Black : Color.White;
            similaritySlider.Value = Math.Clamp(settings.Similarity, similaritySlider.Minimum, similaritySlider.Maximum);
            blendSlider.Value = Math.Clamp(settings.Blend, blendSlider.Minimum, blendSlider.Maximum);
            similarityValue.Text = $"{similaritySlider.Value}%";
            blendValue.Text = $"{blendSlider.Value}%";

            // Output folder
            folderBox.Text = string.IsNullOrWhiteSpace(settings.OutputFolder)
                ? GetDefaultOutputFolder()
                : settings.OutputFolder;

            // Mouse highlight
            highlightSwitch.Checked = settings.HighlightEnabled;
            opacitySlider.Value = Math.Clamp(settings.HighlightOpacity, opacitySlider.Minimum, opacitySlider.Maximum);
            sizeSlider.Value = Math.Clamp(settings.HighlightSize, sizeSlider.Minimum, sizeSlider.Maximum);
            opacityValue.Text = $"{opacitySlider.Value}%";
            sizeValue.Text = $"{sizeSlider.Value} px";
            highlightColor = Color.FromArgb(settings.HighlightColorArgb);
            colorButton.FillColor = highlightColor;
            colorButton.HoverColor = highlightColor;
            colorButton.ForeColor = highlightColor.GetBrightness() > 0.55 ? Color.Black : Color.White;

            UpdateMediaControlsState();
            UpdateHighlightControls();
            UpdateOverlaySettings();
        }
        finally
        {
            isLoadingSettings = false;
        }
    }

    private void SaveSettings()
    {
        if (isLoadingSettings) return;
        try
        {
            if (monitorBox.SelectedItem is MonitorChoice mc)
                settings.MonitorDeviceName = mc.DeviceId;
            settings.Fps = fpsBox.SelectedItem?.ToString() ?? "30 FPS";

            settings.AudioEnabled = audioSwitch.Checked;
            string? audioText = audioBox.SelectedItem?.ToString();
            if (!string.IsNullOrWhiteSpace(audioText) && !audioText.StartsWith("Tidak ada"))
                settings.AudioDeviceName = audioText;

            settings.WebcamEnabled = webcamSwitch.Checked;
            string? camText = webcamBox.SelectedItem?.ToString();
            if (!string.IsNullOrWhiteSpace(camText) && !camText.StartsWith("Tidak ada"))
                settings.WebcamDeviceName = camText;

            settings.WebcamShape = ((webcamShapeBox.SelectedItem as WebcamShapeChoice)?.Shape ?? WebcamShape.Frameless).ToString();
            settings.WebcamCorner = ((webcamPosBox.SelectedItem as WebcamPositionChoice)?.Corner ?? WebcamCorner.BottomRight).ToString();
            settings.WebcamSize = (webcamSizeBox.SelectedItem as WebcamSizeChoice)?.Width ?? 280;
            settings.WebcamBorder = webcamBorderSwitch.Checked;
            settings.WebcamPosX = savedWebcamLocation?.X;
            settings.WebcamPosY = savedWebcamLocation?.Y;

            settings.GreenScreenEnabled = greenScreenSwitch.Checked;
            settings.KeyColorArgb = keyColor.ToArgb();
            settings.Similarity = similaritySlider.Value;
            settings.Blend = blendSlider.Value;

            settings.HighlightEnabled = highlightSwitch.Checked;
            settings.HighlightOpacity = opacitySlider.Value;
            settings.HighlightSize = sizeSlider.Value;
            settings.HighlightColorArgb = highlightColor.ToArgb();

            settings.OutputFolder = string.IsNullOrWhiteSpace(folderBox.Text) ? GetDefaultOutputFolder() : folderBox.Text;

            string? dir = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SettingsFilePath, json);
        }
        catch { /* Do not interrupt user interaction if disk write fails */ }
    }

    private void ResetSettingsToDefault()
    {
        settings = new RecorderSettings();
        savedWebcamLocation = null;
        if (monitorBox.Items.Count > 0) monitorBox.SelectedIndex = 0;
        ApplyLoadedSettingsToControls();
        SaveSettings();
        MessageBox.Show(this, "Semua pengaturan telah dikembalikan ke standar awal dan disimpan.",
            "Pengaturan Direset", MessageBoxButtons.OK, MessageBoxIcon.Information);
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

    private static Point ComputeWebcamStartLocation(Rectangle bounds, int camW, int camH, WebcamCorner corner)
    {
        const int margin = 28;
        return corner switch
        {
            WebcamCorner.TopLeft => new Point(bounds.X + margin, bounds.Y + margin),
            WebcamCorner.TopRight => new Point(bounds.Right - camW - margin, bounds.Y + margin),
            WebcamCorner.BottomLeft => new Point(bounds.X + margin, bounds.Bottom - camH - margin),
            _ => new Point(bounds.Right - camW - margin, bounds.Bottom - camH - margin),
        };
    }

    private string BuildFfmpegArguments(MonitorChoice selected, int fps, string outPath)
    {
        Rectangle b = selected.Bounds;
        var inputs = new List<string>
        {
            $"-f gdigrab -framerate {fps} -offset_x {b.X} -offset_y {b.Y} -video_size {b.Width}x{b.Height} -i desktop"
        };

        string? audioDev = audioSwitch.Checked ? audioBox.SelectedItem?.ToString() : null;
        bool useAudio = !string.IsNullOrWhiteSpace(audioDev) && !audioDev.StartsWith("Tidak ada");

        if (useAudio)
        {
            inputs.Add($"-f dshow -i audio=\"{audioDev}\"");
        }

        var args = new List<string>
        {
            "-hide_banner -y",
            string.Join(" ", inputs),
            "-map 0:v",
            useAudio ? "-map 1:a -c:a aac -b:a 192k" : "-an",
            $"-c:v libx264 -preset ultrafast -crf 23 -pix_fmt yuv420p -movflags +faststart \"{outPath}\""
        };

        return string.Join(" ", args);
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
            // Release preview screen timer + webcam stream first so DirectShow frees the camera for WebcamOverlay
            if (activeLivePreview != null)
            {
                activeLivePreview.StopAll("Sedang merekam...\nLayar & overlay aktif.");
                if (activePreviewToggleBtn != null)
                {
                    activePreviewToggleBtn.Text = "Sedang Merekam...";
                    activePreviewToggleBtn.Enabled = false;
                }
            }

            string? camDev = webcamSwitch.Checked ? webcamBox.SelectedItem?.ToString() : null;
            bool useCam = !string.IsNullOrWhiteSpace(camDev) && !camDev.StartsWith("Tidak ada");
            if (useCam && camDev != null)
            {
                int camSize = (webcamSizeBox.SelectedItem as WebcamSizeChoice)?.Width ?? 280;
                WebcamShape camShape = (webcamShapeBox.SelectedItem as WebcamShapeChoice)?.Shape ?? WebcamShape.Frameless;
                WebcamCorner corner = (webcamPosBox.SelectedItem as WebcamPositionChoice)?.Corner ?? WebcamCorner.BottomRight;
                Point startPos = savedWebcamLocation ?? ComputeWebcamStartLocation(selected.Bounds, camSize, camSize, corner);

                webcamOverlay = new WebcamOverlay(
                    ffmpeg,
                    camDev,
                    camSize,
                    camShape,
                    webcamBorderSwitch.Checked,
                    greenScreenSwitch.Checked,
                    keyColor,
                    similaritySlider.Value / 100f,
                    blendSlider.Value / 100f,
                    startPos
                );
                webcamOverlay.LocationChanged += (_, _) =>
                {
                    if (webcamOverlay != null) savedWebcamLocation = webcamOverlay.Location;
                };
                webcamOverlay.ResizeEnd += (_, _) =>
                {
                    if (webcamOverlay != null) savedWebcamLocation = webcamOverlay.Location;
                    SaveSettings();
                };
                webcamOverlay.Show();
            }

            Directory.CreateDirectory(folderBox.Text);
            outputFile = Path.Combine(folderBox.Text, $"Paklek_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
            int fps = int.Parse((fpsBox.SelectedItem?.ToString() ?? "30 FPS").Split(' ')[0]);
            string args = BuildFfmpegArguments(selected, fps, outputFile);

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
            StopWebcamOverlay();
            MessageBox.Show(this, ex.Message, "Gagal memulai rekaman", MessageBoxButtons.OK, MessageBoxIcon.Error);
            ResetAfterStop();
        }
    }

    private void SetSettingsEnabled(bool enabled)
    {
        monitorBox.Enabled = fpsBox.Enabled = folderBox.Enabled = enabled;
        audioSwitch.Enabled = webcamSwitch.Enabled = highlightSwitch.Enabled = enabled;

        if (enabled)
        {
            UpdateMediaControlsState();
            UpdateHighlightControls();
        }
        else
        {
            audioBox.Enabled = webcamBox.Enabled = webcamPosBox.Enabled = webcamSizeBox.Enabled = false;
            // Allow tuning shape, border, and green screen live while recording!
            bool liveCam = webcamOverlay != null;
            webcamShapeBox.Enabled = webcamBorderSwitch.Enabled = greenScreenSwitch.Enabled = liveCam;
            keyColorButton.Enabled = similaritySlider.Enabled = blendSlider.Enabled = liveCam && greenScreenSwitch.Checked;
            opacitySlider.Enabled = sizeSlider.Enabled = colorButton.Enabled = false;
        }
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
            StopWebcamOverlay();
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
        StopWebcamOverlay();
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

    private void StopWebcamOverlay()
    {
        if (webcamOverlay is null) return;
        try
        {
            savedWebcamLocation = webcamOverlay.Location;
            SaveSettings();
            webcamOverlay.Close();
            webcamOverlay.Dispose();
        }
        catch { }
        webcamOverlay = null;
    }

    private void ResetAfterStop()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action(ResetAfterStop)); return; }

        recordingTimer.Stop();
        recordingStopwatch.Reset();
        UpdateTimerDisplay();

        StopCursorOverlay();
        StopWebcamOverlay();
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

        if (currentPage is "home" or "media")
            SyncWebcamPreviewState();
    }

    private sealed class MonitorChoice
    {
        public string Label { get; }
        public Rectangle Bounds { get; }
        public string DeviceId { get; }
        public MonitorChoice(string label, Rectangle bounds, string deviceId)
        {
            Label = label;
            Bounds = bounds;
            DeviceId = deviceId;
        }
        public override string ToString() => Label;
    }

    private sealed class WebcamPositionChoice
    {
        public string Label { get; }
        public WebcamCorner Corner { get; }
        public WebcamPositionChoice(string label, WebcamCorner corner) { Label = label; Corner = corner; }
        public override string ToString() => Label;
    }

    private sealed class WebcamShapeChoice
    {
        public string Label { get; }
        public WebcamShape Shape { get; }
        public WebcamShapeChoice(string label, WebcamShape shape) { Label = label; Shape = shape; }
        public override string ToString() => Label;
    }

    private sealed class WebcamSizeChoice
    {
        public string Label { get; }
        public int Width { get; }
        public WebcamSizeChoice(string label, int width) { Label = label; Width = width; }
        public override string ToString() => Label;
    }
}

internal sealed class RecorderSettings
{
    public string MonitorDeviceName { get; set; } = "__VIRTUAL__";
    public string Fps { get; set; } = "30 FPS";
    public bool AudioEnabled { get; set; }
    public string AudioDeviceName { get; set; } = "";
    public bool WebcamEnabled { get; set; }
    public string WebcamDeviceName { get; set; } = "";
    public string WebcamShape { get; set; } = "Frameless";
    public string WebcamCorner { get; set; } = "BottomRight";
    public int WebcamSize { get; set; } = 280;
    public bool WebcamBorder { get; set; }
    public int? WebcamPosX { get; set; }
    public int? WebcamPosY { get; set; }
    public bool GreenScreenEnabled { get; set; }
    public int KeyColorArgb { get; set; } = Color.FromArgb(0, 177, 64).ToArgb();
    public int Similarity { get; set; } = 18;
    public int Blend { get; set; } = 8;
    public bool HighlightEnabled { get; set; } = true;
    public int HighlightOpacity { get; set; } = 65;
    public int HighlightSize { get; set; } = 90;
    public int HighlightColorArgb { get; set; } = Color.FromArgb(255, 205, 55).ToArgb();
    public string OutputFolder { get; set; } = "";
}

internal enum WebcamShape
{
    Frameless,
    Square,
    Circle
}

internal enum WebcamCorner
{
    BottomRight,
    BottomLeft,
    TopRight,
    TopLeft
}

internal sealed class WebcamOverlay : Form
{
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref WinPoint pptDst, ref WinSize psize,
        IntPtr hdcSrc, ref WinPoint pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll", ExactSpelling = true)] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)] private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll", ExactSpelling = true)] private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
    [DllImport("gdi32.dll", ExactSpelling = true, SetLastError = true)] private static extern bool DeleteObject(IntPtr hObject);

    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int HTCAPTION = 0x2;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int ULW_ALPHA = 0x02;
    private const byte AC_SRC_OVER = 0x00;
    private const byte AC_SRC_ALPHA = 0x01;

    [StructLayout(LayoutKind.Sequential)]
    private struct WinPoint { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinSize { public int Width; public int Height; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    private readonly string ffmpegPath;
    private readonly string deviceName;
    private readonly int boxSize;
    private readonly object frameLock = new();
    private readonly CancellationTokenSource cts = new();

    private WebcamShape currentShape;
    private bool showBorder;
    private bool greenScreen;
    private Color keyColor;
    private float similarity;
    private float blend;

    private byte[]? latestBgrFrame;
    private Process? camProcess;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED;
            return cp;
        }
    }

    public WebcamOverlay(
        string ffmpeg,
        string webcamName,
        int size,
        WebcamShape shape,
        bool border,
        bool chromaEnabled,
        Color chromaColor,
        float sim,
        float smooth,
        Point startLocation)
    {
        ffmpegPath = ffmpeg;
        deviceName = webcamName;
        boxSize = size;
        currentShape = shape;
        showBorder = border;
        greenScreen = chromaEnabled;
        keyColor = chromaColor;
        similarity = Math.Clamp(sim, 0.02f, 0.6f);
        blend = Math.Clamp(smooth, 0f, 0.4f);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(size, size);
        Location = startLocation;
        Cursor = Cursors.SizeAll;

        MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
            }
        };

        StartCameraStream();
    }

    public void SetVisualOptions(WebcamShape shape, bool border, bool chromaEnabled, Color chromaColor, float sim, float smooth)
    {
        currentShape = shape;
        showBorder = border;
        greenScreen = chromaEnabled;
        keyColor = chromaColor;
        similarity = Math.Clamp(sim, 0.02f, 0.6f);
        blend = Math.Clamp(smooth, 0f, 0.4f);
        if (!IsDisposed && IsHandleCreated)
            BeginInvoke(new Action(RenderLayeredFrame));
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        RenderLayeredFrame();
    }

    private void StartCameraStream()
    {
        _ = Task.Run(() =>
        {
            try
            {
                string vf = $"hflip,scale={boxSize}:{boxSize}:force_original_aspect_ratio=increase,crop={boxSize}:{boxSize}";
                camProcess = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = ffmpegPath,
                        Arguments = $"-hide_banner -loglevel error -f dshow -video_size 640x480 -framerate 30 -i video=\"{deviceName}\" -vf \"{vf}\" -f rawvideo -pix_fmt bgr24 pipe:1",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    }
                };
                camProcess.Start();

                var stream = camProcess.StandardOutput.BaseStream;
                int frameBytes = boxSize * boxSize * 3;
                byte[] buffer = new byte[frameBytes];

                while (!cts.IsCancellationRequested && !camProcess.HasExited)
                {
                    int read = 0;
                    while (read < frameBytes)
                    {
                        int n = stream.Read(buffer, read, frameBytes - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    if (read < frameBytes) break;

                    var copy = new byte[frameBytes];
                    Buffer.BlockCopy(buffer, 0, copy, 0, frameBytes);
                    lock (frameLock)
                    {
                        latestBgrFrame = copy;
                    }

                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke(new Action(RenderLayeredFrame));
                }
            }
            catch { /* Gracefully handle webcam disconnect */ }
        }, cts.Token);
    }

    private void RenderLayeredFrame()
    {
        if (IsDisposed || !IsHandleCreated) return;

        byte[]? bgr;
        lock (frameLock)
        {
            bgr = latestBgrFrame;
        }

        using var bmp = new Bitmap(boxSize, boxSize, PixelFormat.Format32bppPArgb);
        if (bgr != null)
        {
            FillProcessedArgbBitmap(bmp, bgr);
        }
        else
        {
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var bg = new SolidBrush(Color.FromArgb(215, 22, 30, 44));
            using var path = RoundedCard.CreateRoundedPath(new RectangleF(4, 4, boxSize - 8, boxSize - 8), 16f);
            g.FillPath(bg, path);
            TextRenderer.DrawText(g, "Memuat Kamera...", new Font("Segoe UI", 8.5F, FontStyle.Bold),
                new Rectangle(0, 0, boxSize, boxSize), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        if (showBorder && currentShape != WebcamShape.Frameless)
        {
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var borderPen = new Pen(Color.FromArgb(59, 130, 246), 3.5f);
            if (currentShape == WebcamShape.Circle)
            {
                g.DrawEllipse(borderPen, 2, 2, boxSize - 4, boxSize - 4);
            }
            else
            {
                using var rounded = RoundedCard.CreateRoundedPath(new RectangleF(2, 2, boxSize - 4, boxSize - 4), 16f);
                g.DrawPath(borderPen, rounded);
            }
        }

        ApplyBitmapToLayeredWindow(bmp);
    }

    private void FillProcessedArgbBitmap(Bitmap dst, byte[] bgr)
    {
        WebcamFrameProcessor.FillProcessedArgbBitmap(
            dst,
            bgr,
            boxSize,
            currentShape,
            greenScreen,
            keyColor,
            similarity,
            blend
        );
    }

    private void ApplyBitmapToLayeredWindow(Bitmap bitmap)
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;

        try
        {
            hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
            oldBitmap = SelectObject(memDc, hBitmap);

            var size = new WinSize { Width = bitmap.Width, Height = bitmap.Height };
            var srcPoint = new WinPoint { X = 0, Y = 0 };
            var topPos = new WinPoint { X = Left, Y = Top };
            var blendFunc = new BLENDFUNCTION
            {
                BlendOp = AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = 255,
                AlphaFormat = AC_SRC_ALPHA
            };

            UpdateLayeredWindow(Handle, screenDc, ref topPos, ref size, memDc, ref srcPoint, 0, ref blendFunc, ULW_ALPHA);
        }
        finally
        {
            if (oldBitmap != IntPtr.Zero) SelectObject(memDc, oldBitmap);
            if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
            DeleteDC(memDc);
            _ = ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        cts.Cancel();
        try
        {
            if (camProcess is { HasExited: false }) camProcess.Kill(true);
            camProcess?.Dispose();
        }
        catch { }

        lock (frameLock)
        {
            latestBgrFrame = null;
        }
        cts.Dispose();
        base.OnFormClosing(e);
    }
}

internal enum AppIconKind
{
    None,
    Home,
    Monitor,
    Mic,
    Webcam,
    Refresh,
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

        float pad = rect.Width * 0.22f;
        var frameRect = new RectangleF(rect.X + pad, rect.Y + pad * 1.05f, rect.Width - pad * 2, rect.Height - pad * 2.1f);
        using var framePath = RoundedCard.CreateRoundedPath(frameRect, rect.Width * 0.1f);
        using var framePen = new Pen(Color.White, Math.Max(1.8f, rect.Width * 0.065f));
        g.DrawPath(framePen, framePath);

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

            case AppIconKind.Mic:
                using (var capsule = RoundedCard.CreateRoundedPath(new RectangleF(x + w * 0.36f, y + h * 0.12f, w * 0.28f, h * 0.46f), 4.5f))
                    g.DrawPath(pen, capsule);
                g.DrawArc(pen, x + w * 0.24f, y + h * 0.32f, w * 0.52f, h * 0.38f, 0, 180);
                g.DrawLine(pen, x + w * 0.50f, y + h * 0.70f, x + w * 0.50f, y + h * 0.86f);
                g.DrawLine(pen, x + w * 0.34f, y + h * 0.86f, x + w * 0.66f, y + h * 0.86f);
                break;

            case AppIconKind.Webcam:
                g.DrawEllipse(pen, x + w * 0.18f, y + h * 0.14f, w * 0.64f, h * 0.58f);
                g.FillEllipse(brush, x + w * 0.40f, y + h * 0.33f, w * 0.20f, h * 0.20f);
                g.DrawLine(pen, x + w * 0.50f, y + h * 0.72f, x + w * 0.50f, y + h * 0.86f);
                g.DrawLine(pen, x + w * 0.28f, y + h * 0.86f, x + w * 0.72f, y + h * 0.86f);
                break;

            case AppIconKind.Refresh:
                g.DrawArc(pen, x + w * 0.16f, y + h * 0.16f, w * 0.68f, h * 0.68f, 30, 290);
                g.DrawLine(pen, x + w * 0.72f, y + h * 0.18f, x + w * 0.84f, y + h * 0.32f);
                g.DrawLine(pen, x + w * 0.66f, y + h * 0.34f, x + w * 0.84f, y + h * 0.32f);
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
    private Color fillColor = Color.FromArgb(22, 30, 44);
    public Color FillColor
    {
        get => fillColor;
        set
        {
            fillColor = value;
            if (value != Color.Transparent && value.A == 255) BackColor = value;
            Invalidate();
        }
    }
    public Color BorderColor { get; set; } = Color.FromArgb(39, 51, 72);
    public int CornerRadius { get; set; } = 12;

    public RoundedCard()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        UpdateStyles();
        DoubleBuffered = true;
        BackColor = fillColor;
    }

    protected Color ResolveOuterBg()
    {
        Control? p = Parent;
        while (p != null)
        {
            if (p is RoundedCard rc) return rc.FillColor;
            if (p.BackColor != Color.Transparent && p.BackColor.A == 255) return p.BackColor;
            p = p.Parent;
        }
        return Color.FromArgb(11, 15, 23);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // Background and rounded corners are drawn together in OnPaint
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 2 || Height <= 2 || e.ClipRectangle.IsEmpty) return;

        try
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using var outerBrush = new SolidBrush(ResolveOuterBg());
            g.FillRectangle(outerBrush, ClientRectangle);

            var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using var path = CreateRoundedPath(rect, CornerRadius);
            using var fill = new SolidBrush(FillColor);
            using var pen = new Pen(BorderColor, 1f);
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
        }
        catch (ArgumentException)
        {
            // Ignore transient invalid HDC state from WinForms PaintTransparentBackground
        }
    }

    public static GraphicsPath CreateRoundedPath(RectangleF rect, float radius)
    {
        float w = Math.Max(1f, rect.Width);
        float h = Math.Max(1f, rect.Height);
        float d = Math.Max(1f, Math.Min(Math.Max(0f, radius) * 2f, Math.Min(w, h)));
        var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.X + w - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.X + w - d, rect.Y + h - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Y + h - d, d, d, 90, 90);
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
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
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
        if (Width <= 2 || Height <= 2) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color parentBg = Parent is RoundedCard rc ? rc.FillColor : (Parent?.BackColor ?? Color.FromArgb(22, 30, 44));
        if (parentBg == Color.Transparent) parentBg = Color.FromArgb(22, 30, 44);
        using (var bgBrush = new SolidBrush(parentBg))
            e.Graphics.FillRectangle(bgBrush, ClientRectangle);

        Color baseBg = !Enabled ? Color.FromArgb(24, 32, 46) : hovered ? HoverColor : FillColor;
        Color fg = !Enabled ? Color.FromArgb(92, 106, 128) : ForeColor;

        var rect = pressed && Enabled ? new RectangleF(1, 1, Width - 3, Height - 3) : new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = RoundedCard.CreateRoundedPath(rect, 9);
        using var fill = new SolidBrush(baseBg);
        e.Graphics.FillPath(fill, path);

        if (IconKind != AppIconKind.None)
        {
            Size textSize = TextRenderer.MeasureText(Text, Font, new Size(Width, Height), TextFormatFlags.NoPrefix);
            int totalW = 16 + 8 + textSize.Width;
            int startX = Math.Max(12, (Width - totalW) / 2);
            AppIcons.DrawIcon(e.Graphics, IconKind, new Rectangle(startX, (Height - 16) / 2, 16, 16), fg);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(startX + 24, 0, textSize.Width + 4, Height), fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        }
        else
        {
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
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
        if (Width <= 2 || Height <= 2) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color parentBg = Parent?.BackColor ?? Color.FromArgb(11, 15, 23);
        if (parentBg == Color.Transparent) parentBg = Color.FromArgb(11, 15, 23);
        using (var bgBrush = new SolidBrush(parentBg))
            e.Graphics.FillRectangle(bgBrush, ClientRectangle);

        using var path = RoundedCard.CreateRoundedPath(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8);
        using var fill = new SolidBrush(Color.FromArgb(22, 30, 44));
        using var border = new Pen(Color.FromArgb(44, 58, 82), 1);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(border, path);

        using var dotBrush = new SolidBrush(AccentColor);
        e.Graphics.FillEllipse(dotBrush, 14, (Height - 8) / 2f, 8, 8);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(28, 0, Width - 34, Height), AccentColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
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
        BackColor = Color.FromArgb(22, 30, 44);
    }

    protected override void OnClick(EventArgs e)
    {
        if (Enabled) Checked = !Checked;
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 2 || Height <= 2) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color parentBg = Parent is RoundedCard rc ? rc.FillColor : (Parent?.BackColor ?? Color.FromArgb(22, 30, 44));
        if (parentBg == Color.Transparent) parentBg = Color.FromArgb(22, 30, 44);
        using (var bgBrush = new SolidBrush(parentBg))
            e.Graphics.FillRectangle(bgBrush, ClientRectangle);

        Color trackColor = !Enabled ? Color.FromArgb(32, 42, 60) : check ? Color.FromArgb(59, 130, 246) : Color.FromArgb(52, 66, 90);
        using var trackPath = RoundedCard.CreateRoundedPath(new RectangleF(0, (Height - 24) / 2f, 44, 24), 12);
        using var trackBrush = new SolidBrush(trackColor);
        e.Graphics.FillPath(trackBrush, trackPath);

        float thumbX = check ? 23 : 3;
        using var thumbBrush = new SolidBrush(Color.White);
        e.Graphics.FillEllipse(thumbBrush, thumbX, (Height - 18) / 2f, 18, 18);

        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(56, 0, Width - 56, Height),
            Enabled ? ForeColor : Color.FromArgb(110, 124, 145),
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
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
        BackColor = Color.FromArgb(22, 30, 44);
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
        if (Width <= 2 || Height <= 2) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Color parentBg = Parent is RoundedCard rc ? rc.FillColor : (Parent?.BackColor ?? Color.FromArgb(22, 30, 44));
        if (parentBg == Color.Transparent) parentBg = Color.FromArgb(22, 30, 44);
        using (var bgBrush = new SolidBrush(parentBg))
            e.Graphics.FillRectangle(bgBrush, ClientRectangle);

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
        bool inEditBox = (e.State & DrawItemState.ComboBoxEdit) == DrawItemState.ComboBoxEdit;
        bool selected = !inEditBox && (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        Color bg = selected ? Color.FromArgb(59, 130, 246) : Color.FromArgb(29, 39, 57);
        using var brush = new SolidBrush(bg);
        e.Graphics.FillRectangle(brush, e.Bounds);
        string text = Items[e.Index]?.ToString() ?? "";
        TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(e.Bounds.X + 10, e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height),
            Enabled ? Color.FromArgb(238, 243, 250) : Color.FromArgb(110, 124, 145),
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

internal static class WebcamFrameProcessor
{
    public static void FillProcessedArgbBitmap(
        Bitmap dst,
        byte[] bgr,
        int boxSize,
        WebcamShape currentShape,
        bool greenScreen,
        Color keyColor,
        float similarity,
        float blend)
    {
        var bmpData = dst.LockBits(new Rectangle(0, 0, boxSize, boxSize), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        int rowBytes = boxSize * 4;
        byte[] outRow = new byte[rowBytes];

        float keyCb = 128f - 0.168736f * keyColor.R - 0.331264f * keyColor.G + 0.5f * keyColor.B;
        float keyCr = 128f + 0.5f * keyColor.R - 0.418688f * keyColor.G - 0.081312f * keyColor.B;
        float simDist = similarity * 255f;
        float blendDist = Math.Max(1f, blend * 255f);
        bool isGreenishKey = keyColor.G >= keyColor.R && keyColor.G >= keyColor.B;

        float half = boxSize / 2f;
        float maxRadius = half - 1.5f;
        float cornerR = 18f;

        for (int y = 0; y < boxSize; y++)
        {
            int srcRowOffset = y * boxSize * 3;
            for (int x = 0; x < boxSize; x++)
            {
                float shapeAlpha = 1f;
                if (currentShape == WebcamShape.Circle)
                {
                    float dx = x + 0.5f - half;
                    float dy = y + 0.5f - half;
                    float d = MathF.Sqrt(dx * dx + dy * dy);
                    if (d > maxRadius + 1f) shapeAlpha = 0f;
                    else if (d > maxRadius - 1f) shapeAlpha = Math.Clamp(maxRadius + 1f - d, 0f, 1f);
                }
                else if (currentShape == WebcamShape.Square)
                {
                    float rx = Math.Abs(x + 0.5f - half) - (half - cornerR);
                    float ry = Math.Abs(y + 0.5f - half) - (half - cornerR);
                    if (rx > 0 && ry > 0)
                    {
                        float d = MathF.Sqrt(rx * rx + ry * ry);
                        if (d > cornerR) shapeAlpha = 0f;
                        else if (d > cornerR - 1.5f) shapeAlpha = Math.Clamp((cornerR - d) / 1.5f, 0f, 1f);
                    }
                }

                int sIdx = srcRowOffset + x * 3;
                byte b = bgr[sIdx];
                byte g = bgr[sIdx + 1];
                byte r = bgr[sIdx + 2];

                float chromaAlpha = 1f;
                if (greenScreen && shapeAlpha > 0f)
                {
                    float cb = 128f - 0.168736f * r - 0.331264f * g + 0.5f * b;
                    float cr = 128f + 0.5f * r - 0.418688f * g - 0.081312f * b;
                    float dist = MathF.Sqrt((cb - keyCb) * (cb - keyCb) + (cr - keyCr) * (cr - keyCr));

                    if (dist <= simDist)
                    {
                        chromaAlpha = 0f;
                    }
                    else if (dist < simDist + blendDist)
                    {
                        chromaAlpha = (dist - simDist) / blendDist;
                        if (isGreenishKey && g > Math.Max(r, b))
                        {
                            byte maxRb = Math.Max(r, b);
                            g = (byte)(maxRb + (g - maxRb) * chromaAlpha);
                        }
                    }
                }

                float a = shapeAlpha * chromaAlpha;
                int dIdx = x * 4;
                outRow[dIdx] = (byte)(b * a);
                outRow[dIdx + 1] = (byte)(g * a);
                outRow[dIdx + 2] = (byte)(r * a);
                outRow[dIdx + 3] = (byte)(255f * a);
            }

            Marshal.Copy(outRow, 0, bmpData.Scan0 + y * bmpData.Stride, rowBytes);
        }

        dst.UnlockBits(bmpData);
    }
}

internal sealed class LiveCompositePreviewPanel : RoundedCard
{
    private const int CamFrameSize = 240;
    private static readonly Font StatusFont = new("Segoe UI", 9.2F, FontStyle.Bold);
    private static readonly Font HudFont = new("Segoe UI", 7.2F, FontStyle.Bold);
    private readonly object frameLock = new();
    private readonly System.Windows.Forms.Timer screenTimer = new() { Interval = 110 };

    private CancellationTokenSource? cts;
    private Process? camProcess;
    private byte[]? latestBgrFrame;
    private Bitmap? latestScreenBmp;
    private string? activeDevice;
    private string statusMessage = "Memuat pratinjau live...";
    private bool isScreenActive;

    // Scene state mirrored from MainForm settings
    private Rectangle monitorBounds = SystemInformation.VirtualScreen;
    private string fpsLabel = "30 FPS";
    private bool audioEnabled;
    private bool webcamEnabled;
    private Point webcamScreenPos;
    private int webcamSizePx = 280;
    private WebcamShape currentShape = WebcamShape.Frameless;
    private bool showBorder;
    private bool greenScreen;
    private Color keyColor = Color.FromArgb(0, 177, 64);
    private float similarity = 0.18f;
    private float blend = 0.08f;
    private bool highlightEnabled = true;
    private Color highlightColor = Color.FromArgb(255, 205, 55);
    private float highlightOpacity = 0.65f;
    private int highlightSizePx = 90;

    // Dragging webcam inside the composite preview
    private Rectangle lastScreenRect = Rectangle.Empty;
    private Rectangle lastWebcamRect = Rectangle.Empty;
    private bool draggingWebcam;
    private Point dragOffset;

    public bool IsScreenPreviewActive => isScreenActive;
    public event Action<Point, bool>? WebcamLocationChanged;

    public LiveCompositePreviewPanel()
    {
        FillColor = Color.FromArgb(14, 19, 28);
        BorderColor = Color.FromArgb(39, 51, 72);
        CornerRadius = 12;
        DoubleBuffered = true;
        screenTimer.Tick += (_, _) => CaptureScreenFrame();
    }

    public void SetSceneOptions(
        Rectangle bounds,
        string fps,
        bool audioOn,
        bool camOn,
        Point camPos,
        int camSize,
        WebcamShape shape,
        bool border,
        bool chromaEnabled,
        Color chromaColor,
        float sim,
        float smooth,
        bool cursorOn,
        Color cursorColor,
        float cursorAlpha,
        int cursorSize)
    {
        monitorBounds = bounds.Width > 0 && bounds.Height > 0 ? bounds : SystemInformation.VirtualScreen;
        fpsLabel = fps;
        audioEnabled = audioOn;
        webcamEnabled = camOn;
        webcamScreenPos = camPos;
        webcamSizePx = camSize;
        currentShape = shape;
        showBorder = border;
        greenScreen = chromaEnabled;
        keyColor = chromaColor;
        similarity = Math.Clamp(sim, 0.02f, 0.6f);
        blend = Math.Clamp(smooth, 0f, 0.4f);
        highlightEnabled = cursorOn;
        highlightColor = cursorColor;
        highlightOpacity = Math.Clamp(cursorAlpha, 0.1f, 1f);
        highlightSizePx = cursorSize;
        Invalidate();
    }

    public void StartScreenPreview()
    {
        isScreenActive = true;
        CaptureScreenFrame();
        if (!screenTimer.Enabled) screenTimer.Start();
        Invalidate();
    }

    private void CaptureScreenFrame()
    {
        if (!isScreenActive || IsDisposed || Width < 20 || Height < 20) return;
        try
        {
            Rectangle b = monitorBounds;
            if (b.Width <= 0 || b.Height <= 0) return;

            int targetW = Math.Clamp(b.Width, 320, 720);
            int targetH = Math.Max(180, (int)Math.Round(targetW * (b.Height / (double)b.Width)));

            using var raw = new Bitmap(b.Width, b.Height, PixelFormat.Format24bppRgb);
            using (var gr = Graphics.FromImage(raw))
            {
                gr.CopyFromScreen(b.X, b.Y, 0, 0, b.Size, CopyPixelOperation.SourceCopy);
            }

            var scaled = new Bitmap(targetW, targetH, PixelFormat.Format24bppRgb);
            using (var gs = Graphics.FromImage(scaled))
            {
                gs.InterpolationMode = InterpolationMode.Bilinear;
                gs.DrawImage(raw, 0, 0, targetW, targetH);
            }

            Bitmap? old;
            lock (frameLock)
            {
                old = latestScreenBmp;
                latestScreenBmp = scaled;
            }
            old?.Dispose();
            Invalidate();
        }
        catch { /* Keep last frame if screen capture is temporarily blocked */ }
    }

    public void StartCameraStream(string ffmpegPath, string deviceName)
    {
        bool alreadyRunning = camProcess is { HasExited: false } && cts is { IsCancellationRequested: false };
        if (alreadyRunning && string.Equals(activeDevice, deviceName, StringComparison.OrdinalIgnoreCase))
            return;

        StopCameraStream();
        activeDevice = deviceName;
        var localCts = new CancellationTokenSource();
        cts = localCts;

        _ = Task.Run(() =>
        {
            try
            {
                string vf = $"hflip,scale={CamFrameSize}:{CamFrameSize}:force_original_aspect_ratio=increase,crop={CamFrameSize}:{CamFrameSize}";
                var proc = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = ffmpegPath,
                        Arguments = $"-hide_banner -loglevel error -f dshow -video_size 640x480 -framerate 30 -i video=\"{deviceName}\" -vf \"{vf}\" -f rawvideo -pix_fmt bgr24 pipe:1",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    }
                };
                proc.Start();
                camProcess = proc;

                var stream = proc.StandardOutput.BaseStream;
                int frameBytes = CamFrameSize * CamFrameSize * 3;
                byte[] buffer = new byte[frameBytes];

                while (!localCts.IsCancellationRequested && !proc.HasExited)
                {
                    int read = 0;
                    while (read < frameBytes)
                    {
                        int n = stream.Read(buffer, read, frameBytes - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    if (read < frameBytes) break;

                    var copy = new byte[frameBytes];
                    Buffer.BlockCopy(buffer, 0, copy, 0, frameBytes);
                    lock (frameLock)
                    {
                        latestBgrFrame = copy;
                    }

                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke(new Action(Invalidate));
                }
            }
            catch { /* Gracefully ignore camera busy/disconnect */ }
        }, localCts.Token);
    }

    public void StopCameraStream()
    {
        activeDevice = null;
        var oldCts = cts;
        cts = null;
        try { oldCts?.Cancel(); } catch { }

        var oldProc = camProcess;
        camProcess = null;
        if (oldProc != null)
        {
            try
            {
                if (!oldProc.HasExited)
                {
                    oldProc.Kill(true);
                    oldProc.WaitForExit(1200);
                }
                oldProc.Dispose();
            }
            catch { }
        }
        try { oldCts?.Dispose(); } catch { }

        lock (frameLock)
        {
            latestBgrFrame = null;
        }
        if (!IsDisposed) Invalidate();
    }

    public void StopAll(string message)
    {
        isScreenActive = false;
        statusMessage = message;
        screenTimer.Stop();
        StopCameraStream();

        Bitmap? old;
        lock (frameLock)
        {
            old = latestScreenBmp;
            latestScreenBmp = null;
        }
        old?.Dispose();
        if (!IsDisposed) Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && isScreenActive && webcamEnabled && lastWebcamRect.Contains(e.Location))
        {
            draggingWebcam = true;
            dragOffset = new Point(e.X - lastWebcamRect.X, e.Y - lastWebcamRect.Y);
            Cursor = Cursors.SizeAll;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (draggingWebcam && lastScreenRect.Width > 0 && lastScreenRect.Height > 0)
        {
            int maxX = Math.Max(lastScreenRect.X, lastScreenRect.Right - lastWebcamRect.Width);
            int maxY = Math.Max(lastScreenRect.Y, lastScreenRect.Bottom - lastWebcamRect.Height);
            int newX = Math.Clamp(e.X - dragOffset.X, lastScreenRect.X, maxX);
            int newY = Math.Clamp(e.Y - dragOffset.Y, lastScreenRect.Y, maxY);

            double nx = (newX - lastScreenRect.X) / (double)lastScreenRect.Width;
            double ny = (newY - lastScreenRect.Y) / (double)lastScreenRect.Height;
            webcamScreenPos = new Point(
                monitorBounds.X + (int)Math.Round(nx * monitorBounds.Width),
                monitorBounds.Y + (int)Math.Round(ny * monitorBounds.Height)
            );
            WebcamLocationChanged?.Invoke(webcamScreenPos, false);
            Invalidate();
        }
        else if (isScreenActive && webcamEnabled && lastWebcamRect.Contains(e.Location))
        {
            Cursor = Cursors.SizeAll;
        }
        else
        {
            Cursor = Cursors.Default;
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (draggingWebcam)
        {
            draggingWebcam = false;
            WebcamLocationChanged?.Invoke(webcamScreenPos, true);
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 4 || Height <= 4 || e.ClipRectangle.IsEmpty) return;

        base.OnPaint(e);
        GraphicsState? state = null;
        try
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            using var clipPath = CreateRoundedPath(new RectangleF(1, 1, Width - 2, Height - 2), CornerRadius);
            state = e.Graphics.Save();
            e.Graphics.SetClip(clipPath);
            using (var canvasBg = new SolidBrush(Color.FromArgb(10, 14, 22)))
                e.Graphics.FillRectangle(canvasBg, ClientRectangle);

            if (!isScreenActive)
            {
                TextRenderer.DrawText(e.Graphics, statusMessage, StatusFont,
                    new Rectangle(16, 16, Width - 32, Height - 32), Color.FromArgb(142, 158, 181),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                return;
            }

        // Fit selected monitor aspect ratio cleanly inside preview panel
        double aspect = monitorBounds.Height > 0 ? monitorBounds.Width / (double)monitorBounds.Height : 16.0 / 9.0;
        int availW = Math.Max(40, Width - 16);
        int availH = Math.Max(40, Height - 16);
        int drawW = availW;
        int drawH = (int)Math.Round(drawW / aspect);
        if (drawH > availH)
        {
            drawH = availH;
            drawW = (int)Math.Round(drawH * aspect);
        }
        int sx = (Width - drawW) / 2;
        int sy = (Height - drawH) / 2;
        lastScreenRect = new Rectangle(sx, sy, drawW, drawH);

        Bitmap? screenCopy;
        byte[]? bgrCopy;
        lock (frameLock)
        {
            screenCopy = latestScreenBmp;
            bgrCopy = latestBgrFrame;
        }

        // 1. Real captured monitor background
        if (screenCopy != null)
        {
            e.Graphics.DrawImage(screenCopy, lastScreenRect);
        }
        else
        {
            using var screenBg = new SolidBrush(Color.FromArgb(18, 25, 38));
            e.Graphics.FillRectangle(screenBg, lastScreenRect);
        }

        // 2. Live Mouse Cursor Highlight ring at scaled cursor position
        if (highlightEnabled)
        {
            Point cur = Cursor.Position;
            if (monitorBounds.Contains(cur))
            {
                double cx = (cur.X - monitorBounds.X) / (double)Math.Max(1, monitorBounds.Width);
                double cy = (cur.Y - monitorBounds.Y) / (double)Math.Max(1, monitorBounds.Height);
                float px = sx + (float)(cx * drawW);
                float py = sy + (float)(cy * drawH);
                float diam = Math.Max(12f, highlightSizePx * (drawW / (float)Math.Max(1, monitorBounds.Width)));
                using var fill = new SolidBrush(Color.FromArgb((int)(56 * highlightOpacity), highlightColor));
                using var pen = new Pen(Color.FromArgb((int)(255 * highlightOpacity), highlightColor), 1.8f);
                e.Graphics.FillEllipse(fill, px - diam / 2f, py - diam / 2f, diam, diam);
                e.Graphics.DrawEllipse(pen, px - diam / 2f, py - diam / 2f, diam, diam);
            }
        }

        // 3. Live Webcam Overlay (with active Shape, Border & Green Screen Chroma Key)
        if (webcamEnabled)
        {
            float scaleX = drawW / (float)Math.Max(1, monitorBounds.Width);
            int camDrawSize = Math.Clamp((int)Math.Round(webcamSizePx * scaleX), 42, Math.Min(drawW, drawH));
            double rx = (webcamScreenPos.X - monitorBounds.X) / (double)Math.Max(1, monitorBounds.Width);
            double ry = (webcamScreenPos.Y - monitorBounds.Y) / (double)Math.Max(1, monitorBounds.Height);
            int camX = Math.Clamp(sx + (int)Math.Round(rx * drawW), sx, Math.Max(sx, sx + drawW - camDrawSize));
            int camY = Math.Clamp(sy + (int)Math.Round(ry * drawH), sy, Math.Max(sy, sy + drawH - camDrawSize));
            lastWebcamRect = new Rectangle(camX, camY, camDrawSize, camDrawSize);

            if (bgrCopy != null)
            {
                using var bmp = new Bitmap(CamFrameSize, CamFrameSize, PixelFormat.Format32bppPArgb);
                WebcamFrameProcessor.FillProcessedArgbBitmap(
                    bmp, bgrCopy, CamFrameSize, currentShape, greenScreen, keyColor, similarity, blend);
                e.Graphics.DrawImage(bmp, lastWebcamRect);
            }
            else
            {
                using var phBrush = new SolidBrush(Color.FromArgb(165, 22, 30, 44));
                if (currentShape == WebcamShape.Circle)
                    e.Graphics.FillEllipse(phBrush, lastWebcamRect);
                else
                {
                    using var phPath = CreateRoundedPath(lastWebcamRect, 10f);
                    e.Graphics.FillPath(phBrush, phPath);
                }
                TextRenderer.DrawText(e.Graphics, "CAM", HudFont,
                    lastWebcamRect, Color.FromArgb(200, 215, 235),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            if (showBorder && currentShape != WebcamShape.Frameless)
            {
                using var borderPen = new Pen(Color.FromArgb(59, 130, 246), 2.2f);
                if (currentShape == WebcamShape.Circle)
                    e.Graphics.DrawEllipse(borderPen, lastWebcamRect);
                else
                {
                    using var rounded = CreateRoundedPath(lastWebcamRect, 10f);
                    e.Graphics.DrawPath(borderPen, rounded);
                }
            }
        }
        else
        {
            lastWebcamRect = Rectangle.Empty;
        }

        // 4. Minimal HUD badge summarizing active capture settings
        string gsTag = webcamEnabled && greenScreen ? " · GS" : "";
        string audioTag = audioEnabled ? " · MIC" : " · MUTE";
        string hud = $"LIVE {monitorBounds.Width}×{monitorBounds.Height} · {fpsLabel}{audioTag}{gsTag}";
        Size hudSize = TextRenderer.MeasureText(hud, HudFont, new Size(drawW, 24), TextFormatFlags.NoPrefix);
        var hudRect = new Rectangle(sx + 8, sy + 8, hudSize.Width + 20, 22);
        using (var hudBg = new SolidBrush(Color.FromArgb(190, 11, 15, 23)))
        using (var hudPath = CreateRoundedPath(hudRect, 6f))
            e.Graphics.FillPath(hudBg, hudPath);
        using (var dot = new SolidBrush(Color.FromArgb(16, 185, 129)))
            e.Graphics.FillEllipse(dot, hudRect.X + 7, hudRect.Y + 7, 7, 7);
        TextRenderer.DrawText(e.Graphics, hud, HudFont,
            new Rectangle(hudRect.X + 16, hudRect.Y, hudRect.Width - 18, hudRect.Height),
            Color.FromArgb(238, 243, 250), TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
        }
        catch (ArgumentException)
        {
            // Ignore transient invalid HDC state during WinForms repaint
        }
        finally
        {
            if (state != null)
            {
                try { e.Graphics.Restore(state); } catch (ArgumentException) { }
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopAll("");
            screenTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal sealed class CursorPreviewPanel : RoundedCard
{
    private static readonly Font HintFont = new("Segoe UI", 8F);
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
        if (Width <= 4 || Height <= 4 || e.ClipRectangle.IsEmpty) return;
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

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

        var arrow = new[] {
            cursorPos,
            new Point(cursorPos.X, cursorPos.Y + 14),
            new Point(cursorPos.X + 4, cursorPos.Y + 11),
            new Point(cursorPos.X + 9, cursorPos.Y + 10)
        };
        using var arrowBrush = new SolidBrush(Color.White);
        e.Graphics.FillPolygon(arrowBrush, arrow);

        TextRenderer.DrawText(e.Graphics, "Arahkan & klik di sini", HintFont,
            new Rectangle(0, Height - 26, Width, 20), Color.FromArgb(142, 158, 181),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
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
