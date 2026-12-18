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

    private readonly CheckBox highlightCheck = new();
    private readonly TrackBar opacityTrack = new();
    private readonly TrackBar sizeTrack = new();
    private readonly Label opacityValue = new();
    private readonly Label sizeValue = new();
    private readonly Button colorButton = new();

    private Process? recorder;
    private CursorOverlay? cursorOverlay;
    private bool paused;
    private string outputFile = "";
    private Color highlightColor = Color.FromArgb(255, 210, 40);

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
        MinimumSize = new Size(940, 850);
        Size = new Size(1120, 900);
        BackColor = Bg;
        ForeColor = TextMain;
        Font = new Font("Segoe UI", 10F);
        DoubleBuffered = true;

        BuildInterface();
        RefreshMonitorList();

        FormClosing += (_, _) =>
        {
            StopCursorOverlay();
            if (recorder is { HasExited: false }) StopRecording();
        };
    }

    private void BuildInterface()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 104, BackColor = Bg };
        header.Controls.Add(new Label {
            Text = "PAKLEK", Font = new Font("Segoe UI", 11F, FontStyle.Bold),
            ForeColor = Accent, AutoSize = true, Location = new Point(32, 17)
        });
        header.Controls.Add(new Label {
            Text = "Screen Recorder", Font = new Font("Segoe UI", 23F, FontStyle.Bold),
            ForeColor = TextMain, AutoSize = true, Location = new Point(30, 36)
        });
        header.Controls.Add(new Label {
            Text = "Capture your screen. Keep every moment.",
            Font = new Font("Segoe UI", 9.5F), ForeColor = TextMuted,
            AutoSize = true, Location = new Point(32, 75)
        });

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(30, 5, 30, 18), BackColor = Bg };
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = Bg };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 118));

        var settingsCard = MakeCard();
        settingsCard.Dock = DockStyle.Fill;
        settingsCard.Margin = new Padding(0, 0, 12, 14);
        settingsCard.AutoScroll = true;

        var infoCard = MakeCard();
        infoCard.Dock = DockStyle.Fill;
        infoCard.Margin = new Padding(12, 0, 0, 14);

        BuildSettingsCard(settingsCard);
        BuildInfoCard(infoCard);

        var controlsCard = MakeCard();
        controlsCard.Dock = DockStyle.Fill;
        controlsCard.Margin = new Padding(0);
        BuildControlsCard(controlsCard);

        grid.Controls.Add(settingsCard, 0, 0);
        grid.Controls.Add(infoCard, 1, 0);
        grid.Controls.Add(controlsCard, 0, 1);
        grid.SetColumnSpan(controlsCard, 2);
        body.Controls.Add(grid);

        Controls.Add(body);
        Controls.Add(header);
    }

    private Panel MakeCard() => new() { BackColor = Panel, Padding = new Padding(22) };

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
        AddText(card, "Pilih layar dan kualitas hasil rekaman.", 22, 48, 440, 22, 9, false, TextMuted);

        AddText(card, "Screen / Monitor", 22, 84, 220, 24, 10, true);
        monitorBox.DropDownStyle = ComboBoxStyle.DropDownList;
        monitorBox.Location = new Point(22, 111);
        monitorBox.Size = new Size(495, 36);
        monitorBox.Font = new Font("Segoe UI", 9.5F);
        monitorBox.BackColor = Panel2;
        monitorBox.ForeColor = TextMain;
        monitorBox.FlatStyle = FlatStyle.Flat;
        monitorBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        card.Controls.Add(monitorBox);

        AddText(card, "Frame rate", 22, 160, 150, 24, 10, true);
        fpsBox.DropDownStyle = ComboBoxStyle.DropDownList;
        fpsBox.Items.AddRange(new object[] { "15 FPS", "24 FPS", "30 FPS", "60 FPS" });
        fpsBox.SelectedItem = "30 FPS";
        fpsBox.Location = new Point(22, 188);
        fpsBox.Size = new Size(180, 34);
        fpsBox.Font = new Font("Segoe UI", 10F);
        fpsBox.BackColor = Panel2;
        fpsBox.ForeColor = TextMain;
        fpsBox.FlatStyle = FlatStyle.Flat;
        card.Controls.Add(fpsBox);

        AddText(card, "Save location", 22, 242, 200, 24, 10, true);
        folderBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Paklek Recordings");
        folderBox.Location = new Point(22, 271);
        folderBox.Size = new Size(390, 34);
        folderBox.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        folderBox.ReadOnly = true;
        folderBox.BorderStyle = BorderStyle.FixedSingle;
        folderBox.BackColor = Panel2;
        folderBox.ForeColor = TextMain;
        folderBox.Font = new Font("Segoe UI", 9F);
        browseButton.Text = "BROWSE";
        StyleButton(browseButton, Panel2, TextMain);
        browseButton.Location = new Point(422, 270);
        browseButton.Size = new Size(95, 36);
        browseButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        browseButton.Click += (_, _) => ChooseFolder();
        card.Controls.AddRange(new Control[] { folderBox, browseButton });

        var separator = new Panel { Location = new Point(22, 326), Size = new Size(495, 1), BackColor = Color.FromArgb(54, 64, 80), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        card.Controls.Add(separator);

        AddText(card, "MOUSE CURSOR HIGHLIGHT", 22, 342, 320, 25, 10, true, Accent);
        highlightCheck.Text = "Aktifkan sorotan kursor saat merekam";
        highlightCheck.Checked = true;
        highlightCheck.AutoSize = true;
        highlightCheck.Location = new Point(22, 373);
        highlightCheck.ForeColor = TextMain;
        highlightCheck.BackColor = Color.Transparent;
        highlightCheck.CheckedChanged += (_, _) => UpdateHighlightControls();
        card.Controls.Add(highlightCheck);

        AddText(card, "Opacity / Transparansi", 22, 411, 240, 22, 9, true);
        opacityValue.Text = "65%";
        opacityValue.Location = new Point(450, 411);
        opacityValue.Size = new Size(65, 22);
        opacityValue.TextAlign = ContentAlignment.MiddleRight;
        opacityValue.ForeColor = Green;
        card.Controls.Add(opacityValue);

        ConfigureTrackBar(opacityTrack, 10, 100, 65, 22, 438);
        opacityTrack.ValueChanged += (_, _) => {
            opacityValue.Text = $"{opacityTrack.Value}%";
            UpdateOverlaySettings();
        };
        card.Controls.Add(opacityTrack);

        AddText(card, "Size / Diameter lingkaran", 22, 474, 270, 22, 9, true);
        sizeValue.Text = "90 px";
        sizeValue.Location = new Point(450, 474);
        sizeValue.Size = new Size(65, 22);
        sizeValue.TextAlign = ContentAlignment.MiddleRight;
        sizeValue.ForeColor = Green;
        card.Controls.Add(sizeValue);

        ConfigureTrackBar(sizeTrack, 30, 220, 90, 22, 501);
        sizeTrack.ValueChanged += (_, _) => {
            sizeValue.Text = $"{sizeTrack.Value} px";
            UpdateOverlaySettings();
        };
        card.Controls.Add(sizeTrack);

        AddText(card, "Warna sorotan", 22, 538, 160, 25, 9, true);
        colorButton.Text = "   PILIH WARNA";
        StyleButton(colorButton, highlightColor, Color.FromArgb(25, 25, 25));
        colorButton.Location = new Point(22, 567);
        colorButton.Size = new Size(155, 36);
        colorButton.Click += (_, _) => ChooseHighlightColor();
        card.Controls.Add(colorButton);

        AddText(card, "Efek klik: lingkaran membesar sesaat saat tombol mouse ditekan.", 190, 572, 325, 42, 8.2F, false, TextMuted);

        var mode = new Panel { Location = new Point(22, 620), Size = new Size(495, 58), BackColor = Panel2, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        AddText(mode, "CAPTURE MODE", 13, 8, 250, 18, 8.5F, true, Green);
        AddText(mode, "Monitor selection  •  MP4 / H.264  •  No watermark", 13, 29, 460, 20, 8.2F, false, TextMuted);
        card.Controls.Add(mode);
    }

    private void ConfigureTrackBar(TrackBar track, int min, int max, int value, int x, int y)
    {
        track.Minimum = min;
        track.Maximum = max;
        track.Value = value;
        track.TickFrequency = Math.Max(1, (max - min) / 5);
        track.SmallChange = 5;
        track.LargeChange = 10;
        track.Location = new Point(x, y);
        track.Size = new Size(495 - x + 22, 42);
        track.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        track.BackColor = Panel;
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

        card.Controls.Add(new Panel { Location = new Point(22, 142), Height = 1, BackColor = Color.FromArgb(54, 64, 80), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right });
        AddText(card, "Last recording", 22, 165, 250, 22, 9, false, TextMuted);
        fileValue.Text = "Belum ada rekaman pada sesi ini.";
        fileValue.Location = new Point(22, 191);
        fileValue.Size = new Size(300, 65);
        fileValue.Font = new Font("Segoe UI", 9.5F);
        fileValue.ForeColor = TextMain;
        fileValue.AutoEllipsis = true;
        card.Controls.Add(fileValue);

        var tip = new Panel { Location = new Point(22, 285), Size = new Size(300, 120), BackColor = Panel2, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
        AddText(tip, "MOUSE HIGHLIGHT", 13, 10, 250, 20, 8.5F, true, Green);
        AddText(tip, "Lingkaran warna mengikuti kursor. Ketika tombol mouse diklik, efek lingkaran membesar sesaat agar penonton melihat titik klik.", 13, 35, 270, 75, 8.2F, false, TextMuted);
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
        monitorBox.Items.Add(new MonitorChoice("All screens (virtual desktop)", SystemInformation.VirtualScreen));
        foreach (var screen in Screen.AllScreens)
        {
            string primary = screen.Primary ? " — Primary" : "";
            monitorBox.Items.Add(new MonitorChoice(
                $"{screen.DeviceName}{primary}  |  {screen.Bounds.Width} × {screen.Bounds.Height}",
                screen.Bounds));
        }
        monitorBox.SelectedIndex = 0;
    }

    private void StyleButton(Button button, Color back, Color fore)
    {
        button.BackColor = back;
        button.ForeColor = fore;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.Cursor = Cursors.Hand;
        button.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
    }

    private void UpdateHighlightControls()
    {
        bool enabled = highlightCheck.Checked;
        opacityTrack.Enabled = sizeTrack.Enabled = colorButton.Enabled = enabled;
        UpdateOverlaySettings();
    }

    private void UpdateOverlaySettings()
    {
        if (cursorOverlay is null) return;
        cursorOverlay.SetOptions(highlightColor, opacityTrack.Value / 100f, sizeTrack.Value);
        cursorOverlay.Visible = highlightCheck.Checked && !paused;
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

            // gdigrab captures the selected monitor rectangle from the Windows virtual desktop.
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
            recorder.Exited += (_, _) => { if (!IsDisposed) BeginInvoke(new Action(ResetControls)); };
            recorder.Start();
            recorder.BeginErrorReadLine();

            if (highlightCheck.Checked)
            {
                cursorOverlay = new CursorOverlay(SystemInformation.VirtualScreen, highlightColor, opacityTrack.Value / 100f, sizeTrack.Value);
                cursorOverlay.Show();
            }

            monitorBox.Enabled = fpsBox.Enabled = browseButton.Enabled = recordButton.Enabled = false;
            highlightCheck.Enabled = colorButton.Enabled = opacityTrack.Enabled = sizeTrack.Enabled = false;
            pauseButton.Enabled = stopButton.Enabled = true;
            statusValue.Text = "●  RECORDING";
            statusValue.ForeColor = Red;
            fileValue.Text = $"{selected.Label}\r\n{Path.GetFileName(outputFile)}";
        }
        catch (Exception ex)
        {
            StopCursorOverlay();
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
                if (cursorOverlay != null) cursorOverlay.Visible = false;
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
                if (cursorOverlay != null) cursorOverlay.Visible = true;
                pauseButton.Text = "Ⅱ  PAUSE";
                statusValue.Text = "●  RECORDING";
                statusValue.ForeColor = Red;
            }
        }
        catch (Exception ex) { MessageBox.Show(this, "Tidak dapat menjeda proses: " + ex.Message); }
    }

    private void StopRecording()
    {
        if (recorder is null || recorder.HasExited) { StopCursorOverlay(); ResetControls(); return; }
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
        ResetControls();
        if (File.Exists(outputFile))
        {
            statusValue.Text = "✓  COMPLETED";
            statusValue.ForeColor = Green;
            fileValue.Text = Path.GetFileName(outputFile);
        }
    }

    private void StopCursorOverlay()
    {
        if (cursorOverlay is null) return;
        try { cursorOverlay.Close(); cursorOverlay.Dispose(); } catch { }
        cursorOverlay = null;
    }

    private void ResetControls()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action(ResetControls)); return; }
        StopCursorOverlay();
        monitorBox.Enabled = fpsBox.Enabled = browseButton.Enabled = recordButton.Enabled = true;
        highlightCheck.Enabled = true;
        pauseButton.Enabled = stopButton.Enabled = false;
        pauseButton.Text = "Ⅱ  PAUSE";
        paused = false;
        UpdateHighlightControls();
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
        public MonitorChoice(string label, Rectangle bounds) { Label = label; Bounds = bounds; }
        public override string ToString() => Label;
    }
}

internal sealed class CursorOverlay : Form
{
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);
    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;

    private readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    private readonly Rectangle virtualBounds;
    private Point lastPoint = Point.Empty;
    private bool leftWasDown;
    private bool rightWasDown;
    private DateTime clickTime = DateTime.MinValue;
    private Color ringColor;
    private float opacity;
    private int diameter;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT: click-through
            cp.ExStyle |= 0x00080000; // WS_EX_LAYERED
            cp.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            return cp;
        }
    }

    public CursorOverlay(Rectangle bounds, Color color, float alpha, int size)
    {
        virtualBounds = bounds;
        ringColor = color;
        opacity = Math.Clamp(alpha, 0.1f, 1f);
        diameter = size;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;
        TopMost = true;
        Opacity = opacity;
        DoubleBuffered = true;

        timer.Tick += (_, _) => UpdateCursor();
        timer.Start();
    }

    public void SetOptions(Color color, float alpha, int size)
    {
        ringColor = color;
        opacity = Math.Clamp(alpha, 0.1f, 1f);
        diameter = size;
        Opacity = opacity;
        Invalidate();
    }

    private void UpdateCursor()
    {
        Point p = Cursor.Position;
        bool leftDown = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
        bool rightDown = (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0;

        if ((leftDown && !leftWasDown) || (rightDown && !rightWasDown))
            clickTime = DateTime.UtcNow;

        leftWasDown = leftDown;
        rightWasDown = rightDown;

        if (p != lastPoint)
        {
            lastPoint = p;
            Invalidate();
        }
        else if ((DateTime.UtcNow - clickTime).TotalMilliseconds < 500)
        {
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Point p = Cursor.Position;
        int x = p.X - virtualBounds.X;
        int y = p.Y - virtualBounds.Y;

        float pulseAge = (float)(DateTime.UtcNow - clickTime).TotalMilliseconds;
        float pulse = pulseAge >= 0 && pulseAge < 500 ? 1f - pulseAge / 500f : 0f;
        float radius = diameter / 2f + pulse * diameter * 0.45f;
        int d = Math.Max(4, (int)(radius * 2));
        var rect = new RectangleF(x - radius, y - radius, d, d);

        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var fill = new SolidBrush(Color.FromArgb(48, ringColor));
        using var pen = new Pen(ringColor, Math.Max(2f, diameter / 30f));
        e.Graphics.FillEllipse(fill, rect);
        e.Graphics.DrawEllipse(pen, rect);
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
