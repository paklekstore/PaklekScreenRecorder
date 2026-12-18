using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PaklekScreenRecorder;

public sealed class MainForm : Form
{
    [DllImport("ntdll.dll")]
    private static extern int NtSuspendProcess(IntPtr processHandle);
    [DllImport("ntdll.dll")]
    private static extern int NtResumeProcess(IntPtr processHandle);

    private readonly ComboBox fpsBox = new();
    private readonly TextBox folderBox = new();
    private readonly Button browseButton = new();
    private readonly Button recordButton = new();
    private readonly Button pauseButton = new();
    private readonly Button stopButton = new();
    private readonly Label statusLabel = new();
    private readonly Label noteLabel = new();
    private Process? recorder;
    private bool paused;
    private string outputFile = "";

    public MainForm()
    {
        Text = "Paklek Screen Recorder";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(720, 470);
        Size = new Size(820, 520);
        BackColor = Color.FromArgb(19, 23, 31);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10F);

        var title = new Label {
            Text = "PAKLEK SCREEN RECORDER",
            Font = new Font("Segoe UI", 19F, FontStyle.Bold),
            ForeColor = Color.White,
            AutoSize = true,
            Location = new Point(30, 25)
        };
        var subtitle = new Label {
            Text = "Portable Windows Screen Recorder  •  MP4 / H.264",
            ForeColor = Color.FromArgb(165, 178, 196),
            AutoSize = true,
            Location = new Point(33, 66)
        };

        var settings = new GroupBox {
            Text = "Pengaturan rekaman",
            ForeColor = Color.White,
            Location = new Point(30, 115),
            Size = new Size(740, 155),
            Padding = new Padding(15)
        };

        var fpsLabel = new Label { Text = "Frame rate (FPS)", AutoSize = true, Location = new Point(18, 35) };
        fpsBox.DropDownStyle = ComboBoxStyle.DropDownList;
        fpsBox.Items.AddRange(new object[] { "15", "24", "30", "60" });
        fpsBox.SelectedItem = "30";
        fpsBox.Location = new Point(165, 30);
        fpsBox.Width = 100;
        fpsBox.BackColor = Color.FromArgb(37, 45, 58);
        fpsBox.ForeColor = Color.White;

        var folderLabel = new Label { Text = "Folder penyimpanan", AutoSize = true, Location = new Point(18, 83) };
        folderBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Paklek Recordings");
        folderBox.Location = new Point(165, 78);
        folderBox.Width = 420;
        folderBox.ReadOnly = true;
        folderBox.BackColor = Color.FromArgb(37, 45, 58);
        folderBox.ForeColor = Color.White;
        browseButton.Text = "Pilih...";
        browseButton.Location = new Point(600, 76);
        browseButton.Size = new Size(100, 32);
        browseButton.Click += (_, _) => ChooseFolder();

        settings.Controls.AddRange(new Control[] { fpsLabel, fpsBox, folderLabel, folderBox, browseButton });

        recordButton.Text = "●  MULAI REKAM";
        recordButton.Location = new Point(30, 300);
        recordButton.Size = new Size(220, 58);
        recordButton.BackColor = Color.FromArgb(194, 48, 61);
        recordButton.ForeColor = Color.White;
        recordButton.FlatStyle = FlatStyle.Flat;
        recordButton.FlatAppearance.BorderSize = 0;
        recordButton.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
        recordButton.Click += (_, _) => StartRecording();

        pauseButton.Text = "JEDA";
        pauseButton.Location = new Point(270, 300);
        pauseButton.Size = new Size(130, 58);
        pauseButton.Enabled = false;
        pauseButton.Click += (_, _) => TogglePause();

        stopButton.Text = "STOP";
        stopButton.Location = new Point(420, 300);
        stopButton.Size = new Size(130, 58);
        stopButton.Enabled = false;
        stopButton.Click += (_, _) => StopRecording();

        statusLabel.Text = "Status: Siap";
        statusLabel.Location = new Point(32, 385);
        statusLabel.AutoSize = true;
        statusLabel.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        statusLabel.ForeColor = Color.FromArgb(93, 207, 145);

        noteLabel.Text = "Versi awal merekam seluruh desktop tanpa watermark. Simpan pekerjaan sebelum merekam.";
        noteLabel.Location = new Point(32, 425);
        noteLabel.AutoSize = true;
        noteLabel.ForeColor = Color.FromArgb(165, 178, 196);
        noteLabel.Font = new Font("Segoe UI", 9F);

        Controls.AddRange(new Control[] { title, subtitle, settings, recordButton, pauseButton, stopButton, statusLabel, noteLabel });
        FormClosing += (_, _) => { if (recorder is { HasExited: false }) StopRecording(); };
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

        try
        {
            Directory.CreateDirectory(folderBox.Text);
            outputFile = Path.Combine(folderBox.Text, $"Paklek_{DateTime.Now:yyyyMMdd_HHmmss}.mp4");
            int fps = int.Parse(fpsBox.SelectedItem?.ToString() ?? "30");
            string args = $"-hide_banner -y -f gdigrab -framerate {fps} -i desktop -an -c:v libx264 -preset ultrafast -crf 23 -pix_fmt yuv420p -movflags +faststart \"{outputFile}\"";

            recorder = new Process {
                StartInfo = new ProcessStartInfo {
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
            recorder.Exited += (_, _) => BeginInvoke(new Action(ResetControls));
            recorder.Start();
            recorder.BeginErrorReadLine();

            fpsBox.Enabled = browseButton.Enabled = recordButton.Enabled = false;
            pauseButton.Enabled = stopButton.Enabled = true;
            statusLabel.Text = "Status: MEREKAM";
            statusLabel.ForeColor = Color.FromArgb(255, 92, 102);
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
                pauseButton.Text = "LANJUTKAN";
                statusLabel.Text = "Status: DIJEDA";
                statusLabel.ForeColor = Color.Gold;
            }
            else
            {
                NtResumeProcess(recorder.Handle);
                paused = false;
                pauseButton.Text = "JEDA";
                statusLabel.Text = "Status: MEREKAM";
                statusLabel.ForeColor = Color.FromArgb(255, 92, 102);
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
            statusLabel.Text = "Status: Selesai — " + Path.GetFileName(outputFile);
            statusLabel.ForeColor = Color.FromArgb(93, 207, 145);
        }
    }

    private void ResetControls()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new Action(ResetControls)); return; }
        fpsBox.Enabled = browseButton.Enabled = recordButton.Enabled = true;
        pauseButton.Enabled = stopButton.Enabled = false;
        pauseButton.Text = "JEDA";
        paused = false;
        if (statusLabel.Text == "Status: MEREKAM" || statusLabel.Text == "Status: DIJEDA")
        {
            statusLabel.Text = "Status: Siap";
            statusLabel.ForeColor = Color.FromArgb(93, 207, 145);
        }
    }
}
