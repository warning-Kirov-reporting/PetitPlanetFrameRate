using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace PetitPlanetFrameRate;

internal sealed class FrameRateWindow : Form
{
    private static readonly Color Background = Color.FromArgb(244, 247, 252);
    private static readonly Color Ink = Color.FromArgb(21, 35, 57);
    private static readonly Color Muted = Color.FromArgb(70, 87, 112);
    private static readonly Color Accent = Color.FromArgb(32, 105, 232);
    private static readonly Color Track = Color.FromArgb(214, 226, 244);
    private static readonly Color SliderBackground = Color.FromArgb(230, 237, 247);
    private static readonly int[] Targets = [75, 90, 120, FrameLimitSession.Unlimited];
    private readonly FrameLimitSession session = new();
    private readonly PeriodicTimer poll = new(TimeSpan.FromMilliseconds(1500));
    private readonly RateRing ring = new();
    private readonly EnableSwitch enable = new();
    private readonly PresetButton[] presets = new PresetButton[Targets.Length];
    private readonly Label status = new() { Text = "解帧已关闭。", TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill, ForeColor = Muted };
    private readonly Button chooseGame = new() { Text = "选择游戏…", Dock = DockStyle.Fill };
    private readonly Button resetGame = new() { Text = "自动检测", Dock = DockStyle.Fill };
    private readonly Label gameSelection = new() { AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Muted };
    private readonly ToolTip gamePathHint = new();
    private readonly IContainer trayComponents = new Container();
    private string? selectedGamePath;
    private int selected = 90;
    private bool busy;
    private bool pending;
    private bool closing;

    internal FrameRateWindow()
    {
        Text = "星布谷地帧率解锁";
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        ClientSize = new Size(464, 512);
        BackColor = Background;
        Font = new Font("Microsoft YaHei UI", 10f);
        var appIcon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        if (appIcon is not null)
        {
            Icon = appIcon;
            Disposed += (_, _) => appIcon.Dispose();
        }

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(27, 21, 27, 15) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (int height in new[] { 61, 259, 66, 40 }) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(grid);
        grid.Controls.Add(CreateHeader(), 0, 0);

        ring.Anchor = AnchorStyles.None;
        ring.Size = new Size(253, 253);
        ring.Margin = Padding.Empty;
        ring.TargetCommitted += async target => await SelectTarget(target);
        grid.Controls.Add(ring, 0, 1);
        grid.Controls.Add(CreatePresetRow(), 0, 2);
        grid.Controls.Add(CreateGameRow(), 0, 3);
        status.AccessibleName = "应用状态";
        grid.Controls.Add(status, 0, 4);
        RefreshGameSelection();
        RefreshControls();
        ConfigureTray();
    }

    private void ConfigureTray()
    {
        var menu = new ContextMenuStrip(trayComponents);
        var tray = new NotifyIcon(trayComponents) { Icon = Icon ?? SystemIcons.Application, Text = Text, ContextMenuStrip = menu };

        void ShowWindow()
        {
            if (closing) return;
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            tray.Visible = false;
        }

        menu.Items.Add("打开窗口", null, (_, _) => ShowWindow());
        menu.Items.Add("退出", null, (_, _) => Close());
        tray.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) ShowWindow();
        };
        Resize += (_, _) =>
        {
            if (WindowState != FormWindowState.Minimized || tray.Visible || !Visible || closing) return;
            tray.Visible = true;
            Hide();
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) trayComponents.Dispose();
        base.Dispose(disposing);
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        while (await poll.WaitForNextTickAsync())
            await PollGame();
    }

    private Panel CreateHeader()
    {
        var header = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        using var wordmarkStream = typeof(FrameRateWindow).Assembly.GetManifestResourceStream("PetitPlanetWordmark.png")!;
        using var wordmarkSource = Image.FromStream(wordmarkStream);
        var wordmarkImage = new Bitmap(wordmarkSource);
        var wordmark = new PictureBox
        {
            Image = wordmarkImage, SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(171, 61), Location = Point.Empty,
            AccessibleName = "星布谷地字标", AccessibleRole = AccessibleRole.Graphic
        };
        wordmark.Disposed += (_, _) => wordmarkImage.Dispose();
        header.Controls.Add(wordmark);
        var enableGroup = new TableLayoutPanel { Dock = DockStyle.Right, Width = 156, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        enableGroup.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        enableGroup.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
        enableGroup.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var enableLabel = new Label
        {
            Text = "启用解帧", ForeColor = Ink, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight, Padding = new Padding(0, 0, 10, 0),
            Margin = Padding.Empty, Cursor = Cursors.Hand
        };
        enableLabel.Click += (_, _) =>
        {
            if (enable.Enabled) enable.Checked = !enable.Checked;
        };
        enable.Dock = DockStyle.Fill;
        enable.Margin = Padding.Empty;
        enable.AccessibleName = "启用解帧";
        enable.CheckedChanged += async (_, _) =>
        {
            pending = true;
            status.Text = enable.Checked ? "已开启，正在检测游戏。" : "解帧已关闭。";
            RefreshGameSelection();
            await UpdateLimit();
        };
        enableGroup.Controls.Add(enableLabel, 0, 0);
        enableGroup.Controls.Add(enable, 1, 0);
        header.Controls.Add(enableGroup);
        return header;
    }

    private TableLayoutPanel CreatePresetRow()
    {
        var segmented = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = Targets.Length, RowCount = 1,
            Margin = new Padding(0, 10, 0, 5), Padding = new Padding(4), BackColor = SliderBackground };
        segmented.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (int index = 0; index < Targets.Length; index++)
        {
            int value = Targets[index];
            segmented.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            var button = new PresetButton { Text = value == FrameLimitSession.Unlimited ? "无上限" : $"{value} 帧", Dock = DockStyle.Fill, Margin = new Padding(2) };
            button.Click += async (_, _) => await SelectTarget(value);
            presets[index] = button;
            segmented.Controls.Add(button, index, 0);
        }
        return segmented;
    }

    private TableLayoutPanel CreateGameRow()
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 99));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 109));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.Controls.Add(gameSelection, 0, 0);
        row.Controls.Add(resetGame, 1, 0);
        row.Controls.Add(chooseGame, 2, 0);
        resetGame.Click += (_, _) => SetGamePath(null);
        chooseGame.Click += (_, _) => SelectGameExecutable();
        return row;
    }

    private void SelectGameExecutable()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择星布谷地游戏本体",
            Filter = "星布谷地游戏本体 (PetitPlanet.exe)|PetitPlanet.exe",
            FileName = "PetitPlanet.exe",
            InitialDirectory = Path.GetDirectoryName(selectedGamePath ?? session.DetectedGamePath) ?? string.Empty
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (!FrameLimitSession.IsGameExecutable(dialog.FileName))
        {
            MessageBox.Show(this, "请在游戏安装目录中选择 PetitPlanet.exe。", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        SetGamePath(dialog.FileName);
    }

    private void SetGamePath(string? path)
    {
        if (string.Equals(selectedGamePath, path, StringComparison.OrdinalIgnoreCase)) return;
        selectedGamePath = path;
        if (enable.Checked)
        {
            enable.Enabled = false;
            enable.Checked = false;
        }
        RefreshGameSelection();
    }

    private void RefreshGameSelection()
    {
        string? path = selectedGamePath ?? session.DetectedGamePath;
        gameSelection.Text = path is null ? "游戏本体：自动检测" : $"{(selectedGamePath is null ? "已检测" : "已选择")} · {Path.GetFileName(path)}";
        gameSelection.AccessibleName = path ?? gameSelection.Text;
        gamePathHint.SetToolTip(gameSelection, path ?? string.Empty);
        resetGame.Enabled = selectedGamePath is not null;
    }

    private async Task PollGame()
    {
        if (busy || closing || !enable.Checked || (!pending && session.Applied is null)) return;
        pending = true;
        await UpdateLimit();
    }

    private async Task SelectTarget(int target)
    {
        selected = target;
        RefreshControls();
        if (!enable.Checked) return;
        pending = true;
        await UpdateLimit();
    }

    private async Task UpdateLimit()
    {
        if (busy || !pending || closing) return;
        busy = true;
        int target = selected;
        bool enabled = enable.Checked;
        string? gamePath = selectedGamePath;
        pending = false;
        bool waiting = false;
        try
        {
            var result = await Task.Run(() => enabled ? session.Apply(target, gamePath) :
                (Message: session.Restore(), Waiting: false));
            if (!pending && !closing)
            {
                status.Text = result.Message;
                if (!enabled) enable.Enabled = true;
                RefreshGameSelection();
                waiting = result.Waiting;
            }
        }
        finally
        {
            busy = false;
        }
        if (closing) Close();
        else if (pending) await UpdateLimit();
        else pending = waiting;
    }

    private void RefreshControls()
    {
        for (int index = 0; index < presets.Length; index++)
        {
            presets[index].Selected = Targets[index] == selected;
            presets[index].Invalidate();
        }
        ring.SetTarget(selected, animate: true);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel) return;
        if (busy)
        {
            closing = true;
            e.Cancel = true;
            return;
        }
        poll.Dispose();
        gamePathHint.Dispose();
        session.Restore();
        session.Dispose();
    }

    private sealed class RateRing : Control
    {
        private const float StartAngle = 120;
        private const float Sweep = 300;
        private const int MaximumStep = FrameLimitSession.Maximum - FrameLimitSession.Minimum + 1;
        private readonly System.Windows.Forms.Timer animation = new() { Interval = 15 };
        private readonly Stopwatch clock = new();
        private float angle = TargetAngle(90);
        private float from;
        private float to;
        private int value = 90;
        private bool dragging;
        private float pointerAngle;
        private float dragAngle;

        internal event Action<int>? TargetCommitted;

        private RectangleF Orbit => new(Width * 0.067f, Height * 0.067f, Width * 0.866f, Height * 0.866f);
        private static int Step(int target) => target == FrameLimitSession.Unlimited ? MaximumStep : target - FrameLimitSession.Minimum;
        private static float TargetAngle(int target) => Step(target) * Sweep / MaximumStep;

        internal RateRing()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.Slider;
            AccessibleDescription = "沿圆环拖动，或按方向键调节帧率。Home 为 60 帧，End 为无上限。";
            animation.Tick += (_, _) =>
            {
                float t = Math.Clamp((float)clock.Elapsed.TotalMilliseconds / 340f, 0f, 1f);
                angle = from + (to - from) * (1f - MathF.Pow(1f - t, 3f));
                if (t >= 1f) animation.Stop();
                Invalidate();
            };
            SetTarget(90, animate: false);
        }

        internal void SetTarget(int target, bool animate)
        {
            value = target;
            Text = $"目标帧率 · {(target == FrameLimitSession.Unlimited ? "无上限" : $"{target} 帧")}";
            AccessibleName = Text;
            from = angle;
            to = TargetAngle(target);
            if (animate && angle != to && SystemInformation.IsMenuAnimationEnabled)
            {
                clock.Restart();
                animation.Start();
            }
            else
            {
                animation.Stop();
                angle = to;
            }
            Invalidate();
        }

        private bool IsOnTrack(Point point)
        {
            float dx = point.X - Width / 2f;
            float dy = point.Y - Height / 2f;
            return MathF.Abs(MathF.Sqrt(dx * dx + dy * dy) - Orbit.Width / 2) <= Width * 0.075f;
        }

        private float PointerAngle(Point point) => (MathF.Atan2(point.Y - Height / 2f, point.X - Width / 2f) * 180 / MathF.PI - StartAngle + 720) % 360;

        private void PreviewAngle()
        {
            int step = (int)MathF.Round(dragAngle * MaximumStep / Sweep);
            SetTarget(step == MaximumStep ? FrameLimitSession.Unlimited : step + FrameLimitSession.Minimum, animate: false);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !IsOnTrack(e.Location)) return;
            Focus();
            dragging = true;
            Capture = true;
            pointerAngle = PointerAngle(e.Location);
            dragAngle = pointerAngle > (Sweep + 360) / 2 ? 0 : Math.Min(pointerAngle, Sweep);
            PreviewAngle();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = dragging || IsOnTrack(e.Location) ? Cursors.Hand : Cursors.Default;
            if (!dragging) return;
            if (Math.Abs(e.X - Width / 2) + Math.Abs(e.Y - Height / 2) < Width / 7) return;
            float next = PointerAngle(e.Location);
            float delta = (next - pointerAngle + 540) % 360 - 180;
            dragAngle = Math.Clamp(dragAngle + delta, 0, Sweep);
            pointerAngle = next;
            PreviewAngle();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left && dragging) Capture = false;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!dragging || Capture) return;
            dragging = false;
            TargetCommitted?.Invoke(value);
        }

        protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End || base.IsInputKey(keyData);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int step = e.KeyCode switch
            {
                Keys.Left or Keys.Down => Math.Max(0, Step(value) - 1),
                Keys.Right or Keys.Up => Math.Min(MaximumStep, Step(value) + 1),
                Keys.Home => 0,
                Keys.End => MaximumStep,
                _ => Step(value)
            };
            if (step == Step(value)) return;
            e.Handled = true;
            TargetCommitted?.Invoke(step == MaximumStep ? FrameLimitSession.Unlimited : step + FrameLimitSession.Minimum);
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Background);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var orbit = Orbit;
            var core = RectangleF.Inflate(orbit, -Width * 0.066f, -Width * 0.066f);
            using var glass = new LinearGradientBrush(core, Color.White, Color.FromArgb(230, 239, 252), LinearGradientMode.Vertical);
            g.FillEllipse(glass, core);
            using var inner = new Pen(Color.FromArgb(222, 233, 249));
            g.DrawEllipse(inner, core);
            float stroke = Width * 0.042f;
            using var track = new Pen(Track, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(track, orbit, StartAngle, Sweep);
            using var accent = new LinearGradientBrush(orbit, Color.FromArgb(36, 156, 234), Accent, LinearGradientMode.ForwardDiagonal);
            using var arc = new Pen(accent, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            if (angle > 0) g.DrawArc(arc, orbit, StartAngle, angle);
            float radians = (StartAngle + angle) * MathF.PI / 180;
            float x = Width / 2f + orbit.Width / 2 * MathF.Cos(radians);
            float y = Height / 2f + orbit.Height / 2 * MathF.Sin(radians);
            float thumb = Width * 0.044f;
            var grip = new RectangleF(x - thumb, y - thumb, thumb * 2, thumb * 2);
            using var gripEdge = new Pen(Accent, Width * 0.012f);
            g.FillEllipse(Brushes.White, grip);
            g.DrawEllipse(gripEdge, grip);

            using var display = new Font("Segoe UI Variable Display", Width * 0.263f, FontStyle.Regular, GraphicsUnit.Pixel);
            using var label = new Font("Microsoft YaHei UI", Width * 0.052f, FontStyle.Regular, GraphicsUnit.Pixel);
            using var actionFont = new Font("Microsoft YaHei UI", Width * 0.057f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var ink = new SolidBrush(Ink);
            using var muted = new SolidBrush(Muted);
            g.DrawString("目标帧率", label, muted, new RectangleF(0, Height * 0.25f, Width, Height * 0.09f), center);
            g.DrawString(value == FrameLimitSession.Unlimited ? "∞" : value.ToString(), display, ink, new RectangleF(0, Height * 0.323f, Width, Height * 0.30f), center);
            g.DrawString("拖动圆环调节", actionFont, muted, new RectangleF(0, Height * 0.65f, Width, Height * 0.09f), center);
            g.DrawString("60", label, muted, new RectangleF(Width * 0.19f, Height * 0.91f, Width * 0.19f, Height * 0.08f), center);
            g.DrawString("∞", label, muted, new RectangleF(Width * 0.62f, Height * 0.91f, Width * 0.19f, Height * 0.08f), center);
            if (Focused && ShowFocusCues)
            {
                using var focus = new Pen(Ink) { DashStyle = DashStyle.Dot };
                g.DrawEllipse(focus, RectangleF.Inflate(orbit, 9, 9));
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) animation.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class EnableSwitch : CheckBox
    {
        internal EnableSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Background);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = DeviceDpi / 96f;
            float width = 44 * scale;
            float height = 25 * scale;
            var track = new RectangleF((Width - width) / 2, (Height - height) / 2, width, height);
            using var path = new GraphicsPath();
            path.AddRoundedRectangle(track, new SizeF(height / 2, height / 2));
            using var fill = new SolidBrush(Checked ? Accent : Color.FromArgb(124, 140, 163));
            g.FillPath(fill, path);
            float inset = 3 * scale;
            float knob = height - inset * 2;
            g.FillEllipse(Brushes.White, Checked ? track.Right - inset - knob : track.Left + inset, track.Top + inset, knob, knob);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -2, -3));
        }
    }

    private sealed class PresetButton : Button
    {
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        internal bool Selected { get; set; }

        internal PresetButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Background);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Selected)
            {
                using var shape = new GraphicsPath();
                shape.AddRoundedRectangle(new RectangleF(1, 1, Width - 2, Height - 2), new SizeF(9, 9));
                using var fill = new SolidBrush(Color.White);
                using var edge = new Pen(Color.FromArgb(213, 226, 245));
                g.FillPath(fill, shape);
                g.DrawPath(edge, shape);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Enabled ? Selected ? Accent : Ink : Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -5, -5));
        }
    }
}
