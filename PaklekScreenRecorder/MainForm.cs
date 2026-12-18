using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PaklekScreenRecorder;

public sealed class MainForm : Form
{
    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr processHandle);
    [DllImport("ntdll.dll")]
    private static extern int NtResumeProcess(IntPtr processHandle);

    private readonly ComboBox monitorBox = new();
    private readonly ComboBox fpsBox = new();
    private readonly TextBox folderBox = new();
    private readonly Button browseButton = new();
    private readonly Button recordButton = new();
    private readonly Button pauseButton = new();
    private readonly Button stopButton = new();
    private readonly Label statusValue = new();
    private readonly Label fileValue = new();
    private readonly Label monitorInfo = new();

    private Process? recorder;
    private bool paused;
    private string outputFile = "";

    private static readonly Color Bg = Color.FromArgb(15, 19, 27);
    private static readonly Color Panel = Color.FromArgb(25, 31, 42);
    private static readonly Color Panel2 = Color.FromArgb(32, 40, 53);
    private static readonly Color TextMain = Color.FromArgb(241, 245, 249);
    private static readonly Color TextMuted = Color.FromArgb(151, 164, 182);
    private static readonly Color Accent = Color.FromArgb(64, 130, 255);
    private static readonly Color Red = Color.FromArgb(226, 65, 78);
    private static readonly Color Green = Color.FromArgb(51, 190, 128);

    public MainForm()
    {
        Text = "Paklek Screen Recorder";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(900, 680);
        Size = new Size(1120, 780);
        BackColor = Bg;
        ForeColor = TextMain;
        Font = new Font("Segoe UI", 10F);
        FormBorderStyle = FormBorderStyle.Sizable;
        DoubleBuffered = true;

        BuildInterface();
        RefreshMonitorList();

        FormClosing += (_, _) =>
        {
            if (recorder is { HasExited: false }) StopRecording();
        };
    }

    private void BuildInterface()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 104, BackColor = Bg, Padding = new Padding(30, 20, 30, 10) };
        var brand = new Label {
            Text = "PAKLEK",
            Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = Accent, AutoSize = true, Location = new Point(32, 17)
        };
        var title = new Label {
            Text = "Screen Recorder",
            Font = new Font("Segoe UI", 23F, FontStyle.Bold),
            ForeColor = TextMain, AutoSize = true, Location = new Point(30, 36)
        };
        var subtitle = new Label {
            Text = "Capture your screen. Keep every moment.",
            Font = new Font("Segoe UI", 9.5F),
            ForeColor = TextMuted, AutoSize = true, Location = new Point(32, 75)
        };
        header.Controls.AddRange(new Control[] { brand, title, subtitle });

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(30, 5, 30, 18), BackColor = Bg };
        var grid = new TableLayoutPanel {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2,
            BackColor = Bg, Padding = Padding.Empty
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 118));

        var settingsCard = MakeCard();
        settingsCard.Dock = DockStyle.Fill;
        settingsCard.Margin = new Padding(0, 0, 12, 14);

        var infoCard = MakeCard();
        infoCard.Dock = DockStyle.Fill;
        infoCard.Margin = new Padding(12, 0, 0, 14);

        BuildSettingsCard(settingsCard);
        BuildInfoCard(infoCard);

        var controlsCard = MakeCard();
        controlsCard.Dock = DockStyle.Fill;
        controlsCard.Margin = new Padding(0);
        controlsCard.Padding = new Padding(18, 15, 18, 12);
        BuildControlsCard(controlsCard);

        grid.Controls.Add(settingsCard, 0, 0);
        grid.Controls.Add(infoCard, 1, 0);
        grid.Controls.Add(controlsCard, 0, 1);
        grid.SetColumnSpan(controlsCard, 2);
        body.Controls.Add(grid);

        Controls.Add(body);
        Controls.Add(header);
    }

    private Panel MakeCard() => new()
    {
        BackColor = Panel,
        Padding = new Padding(22),
        BorderStyle = BorderStyle.None
    };

    private Label AddText(Control parent, string text, int x, int y, int width, int height,
        float size = 10, bool bold = false, Color? color = null)
    {
        var label = new Label {
            Text = text, Location = new Point(x, y), Size = new Size(width, height),
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = color ?? TextMain, BackColor = Color.Transparent
        };
        parent.Controls.Add(label);
        return label;
    }

    private void BuildSettingsCard(Panel card)
    {
        AddText(card, "RECORDING SETTINGS", 22, 20, 300, 25, 10, true, Accent);
        AddText(card, "Pilih layar dan kualitas hasil rekaman.", 22, 48, 420, 22, 9, false, TextMuted);

        AddText(card, "Screen / Monitor", 22, 84, 220, 24, 10, true);
        monitorBox.DropDownStyle = ComboBoxStyle.DropDownList;
        monitorBox.Location = new Point(22, 111);
        monitorBox.Size = new Size(495, 36);
        monitorBox.Font = new Font("Segoe UI", 9.5F);
        monitorBox.BackColor = Panel2;
        monitorBox.ForeColor = TextMain;
        monitorBox.FlatStyle = FlatStyle.Flat;
        monitorBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        monitorBox.SelectedIndexChanged += (_, _) => UpdateMonitorInfo();
        card.Controls.Add(monitorBox);

        monitorInfo.Text = "Pilih All screens atau salah satu monitor.";
        monitorInfo.Location = new Point(22, 151);
        monitorInfo.Size = new Size(495, 20);
        monitorInfo.Font = new Font("Segoe UI", 8.5F);
        monitorInfo.ForeColor = TextMuted;
        card.Controls.Add(monitorInfo);

        AddText(card, "Frame rate", 22, 188, 150, 24, 10, true);
        AddText(card, "15 / 24 / 30 / 60 FPS", 22, 211, 300, 18, 8.5F, false, TextMuted);
        fpsBox.DropDownStyle = ComboBoxStyle.DropDownList;
        fpsBox.Items.AddRange(new object[] { "15 FPS", "24 FPS", "30 FPS", "60 FPS" });
        fpsBox.SelectedItem = "30 FPS";
        fpsBox.Location = new Point(22, 235);
        fpsBox.Size = new Size(180, 34);
        fpsBox.Font = new Font("Segoe UI", 10F);
        fpsBox.BackColor = Panel2;
        fpsBox.ForeColor = TextMain;
        fpsBox.FlatStyle = FlatStyle.Flat;
        card.Controls.Add(fpsBox);

        AddText(card, "Save location", 22, 290, 200, 24, 10, true);
        AddText(card, "Folder untuk menyimpan video MP4.", 22, 314, 400, 20, 8.5F, false, TextMuted);
        folderBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Paklek Recordings");
        folderBox.Location = new Point(22, 342);
        folderBox.Size = new Size(390, 34);
        folderBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        folderBox.ReadOnly = true;
        folderBox.BorderStyle = BorderStyle.FixedSingle;
        folderBox.BackColor = Panel2;
        folderBox.ForeColor = TextMain;
        folderBox.Font = new Font("Segoe UI", 9F);
        browseButton.Text = "BROWSE";
        StyleButton(browseButton, Panel2, TextMain);
        browseButton.Location = new Point(422, 341);
        browseButton.Size = new Size(95, 36);
        browseButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        browseButton.Click += (_, _) => ChooseFolder();
        card.Controls.AddRange(new Control[] { folderBox, browseButton });

        var mode = new Panel { Location = new Point(22, 397), Size = new Size(495, 65), BackColor = Panel2, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        AddText(mode, "▣   CAPTURE MODE", 14, 10, 250, 20, 9, true, Green);
        AddText(mode, "Monitor selection  •  MP4 / H.264  •  No watermark", 14, 33, 460, 20, 8.5F, false, TextMuted);
        card.Controls.Add(mode);
    }

    private void BuildInfoCard(Panel card)
    {
        AddText(card, "SESSION OVERVIEW", 22, 20, 300, 25, 10, true, Accent);
        AddText(card, "Recording status", 22, 68, 250, 22, 9, false, TextMuted);
        statusValue.Text = "●  READY";
        statusValue.Location = new Point(22, 94);
        statusValue.Size = new Size(300, 30);
        statusValue.Font = new Font("Segoe UI", 15F, FontStyle.Bold);
        statusValue.ForeColor = Green;
        card.Controls.Add(statusValue);

        var line = new Panel { Location = new Point(22, 142), Height = 1, BackColor = Color.FromArgb(54, 64, 80), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        card.Controls.Add(line);

        AddText(card, "Last recording", 22, 165, 250, 22, 9, false, TextMuted);
        fileValue.Text = "Belum ada rekaman pada sesi ini.";
        fileValue.Location = new Point(22, 191);
        fileValue.Size = new Size(300, 52);
        fileValue.Font = new Font("Segoe UI", 9.5F);
        fileValue.ForeColor = TextMain;
        fileValue.AutoEllipsis = true;
        card.Controls.Add(fileValue);

        var tip = new Panel { Location = new Point(22, 265), Size = new Size(300, 90), BackColor = Panel2, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        AddText(tip, "QUICK TIP", 13, 10, 250, 20, 8.5F, true, Green);
        AddText(tip, "Pilih monitor yang ingin direkam. Jika memakai beberapa layar, pastikan pilihan monitor sudah benar.", 13, 34, 270, 48, 8.2F, false, TextMuted);
        card.Controls.Add(tip);
    }

    private void BuildControlsCard(Panel card)
    {
        AddText(card, "RECORDING CONTROL", 18, 12, 240, 20, 8.5F, true, TextMuted);

        recordButton.Text = "●   START RECORDING";
        StyleButton(recordButton, Red, Color.White);
        recordButton.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
        recordButton.Location = new Point(18, 42);
        recordButton.Size = new Size(245, 52);
        recordButton.Click += (_, _) => StartRecording();

        pauseButton.Text = "Ⅱ   PAUSE";
        StyleButton(pauseButton, Panel2, TextMain);
        pauseButton.Location = new Point(278, 42);
        pauseButton.Size = new Size(145, 52);
        pauseButton.Enabled = false;
        pauseButton.Click += (_, _) => TogglePause();

        stopButton.Text = "■   STOP";
        StyleButton(stopButton, Panel2, TextMuted);
        stopButton.Location = new Point(438, 42);
        stopButton.Size = new Size(130, 52);
        stopButton.Enabled = false;
        stopButton.Click += (_, _) => StopRecording();

        card.Controls.AddRange(new Control[] { recordButton, pauseButton, stopButton });
    }

    private void RefreshMonitorList()
    {
        monitorBox.Items.Clear();
        monitorBox.Items.Add(new MonitorChoice(
            "All screens (virtual desktop)",
            SystemInformation.VirtualScreen,
            true));

        foreach (var screen in Screen.AllScreens)
        {
            string primary = screen.Primary ? " — Primary" : "";
            string label = $"{screen.DeviceName}{primary}  |  {screen.Bounds.Width} × {screen.Bounds.Height}";
            monitorBox.Items.Add(new MonitorChoice(label, screen.Bounds, false));
        }

        monitorBox.SelectedIndex = 0;
        UpdateMonitorInfo();
    }

    private void UpdateMonitorInfo()
    {
        if (monitorBox.SelectedItem is MonitorChoice choice)
        {
            var b = choice.Bounds;
            monitorInfo.Text = $"{b.Width} × {b.Height} px   •   Position: {b.X}, {b.Y}";
        }
    }

    private void StyleButton(Button button, Color back, Color fore)
    {
        button.BackColor = back;
        button.ForeColor = fore;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = ControlPaint.Light(back, 0.12F);
        button.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(back, 0.12F);
        button.Cursor = Cursors.Hand;
        button.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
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

        if (monitorBox.SelectedItem is not MonitorChoice selected)
        {
            MessageBox.Show(this, "Silakan pilih monitor yang akan direkam.", "Monitor belum dipilih", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            Directory.CreateDirectory(folderBox.Text);
            outputFile = Path.Combine(folderBox.Text, $"Paklek_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
            int fps = int.Parse((fpsBox.SelectedItem?.ToString() ?? "30 FPS").Split(' ')[0]);
            Rectangle bounds = selected.Bounds;

            // gdigrab captures the selected rectangle from the Windows virtual desktop.
            string args = $"-hide_banner -y -f gdigrab -framerate {fps} -offset_x {bounds.X} -offset_y {bounds.Y} -video_size {bounds.Width}x{bounds.Height} -i desktop -an -c:v libx264 -preset ultrafast -crf 23 -pix_fmt yuv420p -movflags +faststart \"{outputFile}\"";

            recorder = new Process {
                StartInfo = new ProcessStartInfo {
                    FileName = ffmpeg, Arguments = args, WorkingDirectory = AppContext.BaseDirectory,
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardInput = true, RedirectStandardError = true
                },
                EnableRaisingEvents = true
            };
            recorder.ErrorDataReceived += (_, _) => { };
            recorder.Exited += (_, _) => { if (!IsDisposed) BeginInvoke(new Action(ResetControls)); };
            recorder.Start();
            recorder.BeginErrorReadLine();

            monitorBox.Enabled = fpsBox.Enabled = browseButton.Enabled = recordButton.Enabled = false;
            pauseButton.Enabled = stopButton.Enabled = true;
            statusValue.Text = "●  RECORDING";
            statusValue.ForeColor = Red;
            fileValue.Text = $"{selected.Label}\r\n{Path.GetFileName(outputFile)}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Gagal memulai rekaman", MessageBoxButtons.OK, MessageBoxIcon.Error);
            ResetControls();
        }
    }

    private void TogglePause()
    {
        if (recorder is null || recorder.HasExited) return;
        try
        {
            if (!paused)
            {
                NtSuspendProcess(recorder.Handle);
                paused = true;
                pauseButton.Text = "▶  RESUME";
                statusValue.Text = "Ⅱ  PAUSED";
                statusValue.ForeColor = Color.Gold;
            }
            else
            {
                NtResumeProcess(recorder.Handle);
                paused = false;
                pauseButton.Text = "Ⅱ  PAUSE";
                statusValue.Text = "●  RECORDING";
                statusValue.ForeColor = Red;
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Tidak dapat menjeda proses: " + ex.Message);
        }
    }

    private void StopRecording()
    {
        if (recorder is null || recorder.HasExited) { ResetControls(); return; }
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
        ResetControls();
        if (File.Exists(outputFile))
        {
            statusValue.Text = "✓  COMPLETED";
            statusValue.ForeColor = Green;
            fileValue.Text = Path.GetFileName(outputFile);
        }
    }

    private void ResetControls()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action(ResetControls)); return; }
        monitorBox.Enabled = fpsBox.Enabled = browseButton.Enabled = recordButton.Enabled = true;
        pauseButton.Enabled = stopButton.Enabled = false;
        pauseButton.Text = "Ⅱ  PAUSE";
        paused = false;
        if (statusValue.Text.Contains("RECORDING") || statusValue.Text.Contains("PAUSED"))
        {
            statusValue.Text = "●  READY";
            statusValue.ForeColor = Green;
        }
    }

    private sealed class MonitorChoice
    {
        public string Label { get; }
        public Rectangle Bounds { get; }
        public bool IsAllScreens { get; }

        public MonitorChoice(string label, Rectangle bounds, bool isAllScreens)
        {
            Label = label;
            Bounds = bounds;
            IsAllScreens = isAllScreens;
        }

        public override string ToString() => Label;
    }
}
