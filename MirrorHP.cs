using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

class App { public string Name, Pkg; public bool Sys; }

static class Ui
{
    public static Color Violet = Color.FromArgb(139, 92, 246);
    public static readonly Color Bg = Color.FromArgb(13, 15, 26), Side = Color.FromArgb(21, 24, 40), Field = Color.FromArgb(35, 39, 62),
        Muted = Color.FromArgb(145, 152, 184), Blue = Color.FromArgb(59, 130, 246),
        Red = Color.FromArgb(190, 52, 80);
    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var d = radius * 2; var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    public static Color Light(Color c, int n) { return Color.FromArgb(Math.Min(255, c.R + n), Math.Min(255, c.G + n), Math.Min(255, c.B + n)); }
}

// Tombol membulat dengan gradasi.
class RButton : Button
{
    public Color A, B; bool hover;
    public RButton(Color a, Color b)
    {
        A = a; B = b; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Parent.BackColor); g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0, 0, Width - 1, Height - 1);
        using (var path = Ui.Round(r, Height / 3.2f))
        using (var brush = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), Ui.Light(A, hover ? 25 : 0), Ui.Light(B, hover ? 25 : 0), 0f))
            g.FillPath(brush, path);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

// Kartu pengaturan bersudut bulat.
class Card : Panel
{
    public Card()
    {
        BackColor = Ui.Bg; Dock = DockStyle.Fill; Margin = new Padding(5);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Ui.Bg); g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = Ui.Round(new RectangleF(0, 0, Width - 1, Height - 1), 14 * g.DpiX / 96))
        using (var b = new SolidBrush(Ui.Side)) g.FillPath(b, p);
    }
}

// Daftar app: scroll halus, bisa digeser, ada animasi muncul dan sorot.
class AppGrid : Control
{
    static readonly Color[] Colors = { Color.FromArgb(244, 63, 94), Color.FromArgb(249, 115, 22), Color.FromArgb(16, 185, 129), Color.FromArgb(6, 182, 212), Color.FromArgb(59, 130, 246), Color.FromArgb(99, 102, 241), Color.FromArgb(168, 85, 247), Color.FromArgb(236, 72, 153) };
    public event Action<App> Picked, Configure;
    public Func<App, string> Badge;
    public Dictionary<string, Image> Icons = new Dictionary<string, Image>();
    public HashSet<string> Favorites = new HashSet<string>();
    List<App> items = new List<App>();
    float[] glow = new float[0];
    float offset, target, velocity, appear = 1, k = 1, startOffset;
    int hover = -1, pressed = -1, startY, lastY;
    bool down, dragging;
    readonly Timer timer = new Timer { Interval = 15 };

    public AppGrid()
    {
        BackColor = Ui.Bg;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        using (var g = CreateGraphics()) k = g.DpiX / 96f;
        timer.Tick += (s, e) => Step();
    }
    public void SetApps(List<App> list)
    {
        items = list; glow = new float[list.Count]; hover = pressed = -1;
        offset = target = velocity = 0; appear = 0;
        timer.Start(); Invalidate();
    }

    int CellW { get { return (int)(116 * k); } }
    int CellH { get { return (int)(122 * k); } }
    int Columns { get { return Math.Max(1, (Width - (int)(28 * k)) / CellW); } }
    int Left0 { get { return Math.Max(0, (Width - Columns * CellW) / 2); } }
    float Max { get { return Math.Max(0, (items.Count + Columns - 1) / Columns * CellH + 12 * k - Height); } }
    float Clamp(float v) { return Math.Max(0, Math.Min(Max, v)); }

    void Step()
    {
        var busy = dragging;
        if (!dragging)
        {
            // Lewat batas? Pantulkan balik pelan-pelan.
            var limit = Clamp(target);
            target += (limit - target) * 0.22f;
            if (Math.Abs(limit - target) < 0.5f) target = limit; else busy = true;
            offset += (target - offset) * 0.18f;
            if (Math.Abs(target - offset) < 0.5f) offset = target; else busy = true;
        }
        if (appear < 1) { appear = Math.Min(1, appear + 0.05f); busy = true; }
        for (var i = 0; i < glow.Length; i++)
        {
            var goal = i == hover ? 1f : 0f;
            if (Math.Abs(goal - glow[i]) < 0.02f) glow[i] = goal; else { glow[i] += (goal - glow[i]) * 0.25f; busy = true; }
        }
        Invalidate();
        if (!busy) timer.Stop();
    }

    int Hit(Point p)
    {
        var x = p.X - Left0;
        if (x < 0 || x >= Columns * CellW) return -1;
        var row = (int)Math.Floor((p.Y + offset) / CellH);
        var i = row * Columns + x / CellW;
        return row >= 0 && i < items.Count ? i : -1;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        target = Math.Max(-60 * k, Math.Min(Max + 60 * k, target - e.Delta * 1.1f * k));
        timer.Start();
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        Focus(); down = true; dragging = false; velocity = 0;
        startY = lastY = e.Y; target = startOffset = offset; pressed = Hit(e.Location); Invalidate();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (down)
        {
            if (!dragging && Math.Abs(e.Y - startY) > 6 * k) { dragging = true; pressed = -1; hover = -1; }
            if (dragging)
            {
                var v = startOffset - (e.Y - startY);
                var limit = Clamp(v);
                offset = target = limit + (v - limit) * 0.35f;
                velocity = velocity * 0.4f + (lastY - e.Y) * 0.6f;
                lastY = e.Y;
            }
        }
        else { var i = Hit(e.Location); hover = i; Cursor = i < 0 ? Cursors.Default : Cursors.Hand; }
        timer.Start();
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right && !down)
        {
            var n = Hit(e.Location);
            if (n >= 0 && Configure != null) Configure(items[n]);
            return;
        }
        if (!down || e.Button != MouseButtons.Left) return;
        var pick = !dragging && pressed >= 0 && pressed == Hit(e.Location) ? items[pressed] : null;
        if (dragging) target = offset + velocity * 9;
        down = dragging = false; pressed = -1; timer.Start(); Invalidate();
        if (pick != null && Picked != null) Picked(pick);
    }
    protected override void OnMouseLeave(EventArgs e) { hover = -1; timer.Start(); base.OnMouseLeave(e); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); offset = target = Clamp(target); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(BackColor); g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAlias;
        var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        var ease = 1 - (float)Math.Pow(1 - appear, 3);
        for (var i = 0; i < items.Count; i++)
        {
            float x = Left0 + i % Columns * CellW, y = i / Columns * CellH - offset + (1 - ease) * 40 * k;
            if (y + CellH < 0 || y > Height) continue;
            var app = items[i]; var h = glow[i];
            if (h > 0)
                using (var p = Ui.Round(new RectangleF(x + 3 * k, y + 2 * k, CellW - 6 * k, CellH - 4 * k), 16 * k))
                using (var b = new SolidBrush(Color.FromArgb((int)(255 * h), Ui.Field))) g.FillPath(b, p);
            var size = (58 + 6 * h - (i == pressed ? 6 : 0)) * k;
            var box = new RectangleF(x + (CellW - size) / 2, y + 41 * k - size / 2 - 3 * h * k, size, size);
            var color = Colors[app.Pkg.Sum(c => (int)c) % Colors.Length];
            Image icon;
            if (Icons.TryGetValue(app.Pkg, out icon)) g.DrawImage(icon, box);
            else
            {
                using (var p = Ui.Round(box, size * 0.3f))
                using (var b = new LinearGradientBrush(new RectangleF(box.X - 1, box.Y - 1, box.Width + 2, box.Height + 2), Ui.Light(color, 40), color, 60f))
                    g.FillPath(b, p);
                using (var f = new Font("Segoe UI", size * 0.45f, FontStyle.Bold, GraphicsUnit.Pixel))
                    g.DrawString(app.Name.Substring(0, 1).ToUpper(), f, Brushes.White, box, center);
            }
            if (Favorites.Contains(app.Pkg))
                using (var f = new Font("Segoe UI", 17 * k, FontStyle.Bold, GraphicsUnit.Pixel))
                    g.DrawString("\u2605", f, Brushes.Gold, box.X - 11 * k, box.Y - 9 * k);
            TextRenderer.DrawText(g, app.Name, Font, new Rectangle((int)(x + 6 * k), (int)(y + 77 * k), CellW - (int)(12 * k), (int)(40 * k)), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            // Titik ungu: app ini punya resolusi sendiri.
            if (Badge != null && Badge(app) != null)
                using (var b = new SolidBrush(Ui.Violet)) { g.FillEllipse(Brushes.White, box.Right - 11 * k, box.Y - 5 * k, 16 * k, 16 * k); g.FillEllipse(b, box.Right - 9 * k, box.Y - 3 * k, 12 * k, 12 * k); }
        }
        if (Max > 0)
        {
            var length = Math.Max(30 * k, Height * Height / (Height + Max));
            var top = Clamp(offset) / Max * (Height - length);
            using (var p = Ui.Round(new RectangleF(Width - 8 * k, top, 5 * k, length), 2.5f * k))
            using (var b = new SolidBrush(Color.FromArgb(120, Ui.Violet))) g.FillPath(b, p);
        }
    }
}

// Kotak info kecil yang selalu di atas, bisa digeser, gak nyuri fokus dari game.
class InfoBox : Form
{
    readonly Label text = new Label { AutoSize = true, Location = new Point(12, 12), ForeColor = Color.White };
    readonly Label more = new Label { AutoSize = true, Location = new Point(190, 12), ForeColor = Color.White };
    Point grab;
    public InfoBox(Font font)
    {
        FormBorderStyle = FormBorderStyle.None; TopMost = true; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        BackColor = Ui.Side; Opacity = 0.9; Font = font; AutoScaleMode = AutoScaleMode.None;
        var area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Right - 480, area.Top + 40);
        var close = new Label { Text = "\u00D7", AutoSize = true, ForeColor = Ui.Muted, Cursor = Cursors.Hand };
        close.Click += (s, e) => Close();
        Controls.Add(text); Controls.Add(more); Controls.Add(close);
        foreach (Control c in new Control[] { this, text, more })
        {
            c.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) grab = new Point(Cursor.Position.X - Left, Cursor.Position.Y - Top); };
            c.MouseMove += (s, e) => { if (e.Button == MouseButtons.Left) Location = new Point(Cursor.Position.X - grab.X, Cursor.Position.Y - grab.Y); };
        }
        EventHandler arrange = (s, e) =>
        {
            more.Left = text.Right + 24;
            ClientSize = new Size((more.Text == "" ? text.Right : more.Right) + 30, Math.Max(text.Bottom, more.Bottom) + 10);
            close.Location = new Point(ClientSize.Width - close.Width - 4, 4);
        };
        text.SizeChanged += arrange; more.SizeChanged += arrange;
        Show("Nunggu data HP...");
    }
    public void Show(string value, string second = "") { text.Text = value; more.Text = second; }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; } // NOACTIVATE, TOOLWINDOW
    }
}

class MainForm : Form
{
    ComboBox br, fps, ms, res, kb, mouse, audio;
    Process audioProc;
    TextBox dpi, search, log;
    CheckBox off, sys, own, keys;
    ComboBox look; // 0 DeX mengambang, 1 DeX full, 2 bawaan HP
    bool floating;
    string deskToken;
    // jendela scrcpy -> { perangkat, id layar }
    Dictionary<int, string[]> windows = new Dictionary<int, string[]>();
    bool dexStarted;
    Process bridge;
    AppGrid grid;
    Label status, clock;
    string scrcpy, adb, display, loadedFor;
    Process desktop;
    List<Process> procs = new List<Process>();
    List<App> apps = new List<App>();
    bool polling;
    Dictionary<string, string> custom = new Dictionary<string, string>(); // paket -> "LEBARxTINGGI/DPI"

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Title bar gelap (Windows 10/11); versi lama cukup diabaikan.
        if (Environment.OSVersion.Platform == PlatformID.Win32NT) { int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4); }
    }

    [STAThread]
    static void Main()
    {
        if (Environment.OSVersion.Platform == PlatformID.Win32NT) SetProcessDPIAware();
        Application.EnableVisualStyles();
        // Kalau udah jalan (lagi ngumpet di tray), munculin yang itu aja.
        ReplaceOldVersions();
        bool first;
        var show = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "MirrorHP-show", out first);
        if (!first) { show.Set(); return; }
        var form = new MainForm();
        System.Threading.ThreadPool.RegisterWaitForSingleObject(show, (s, t) => { try { form.BeginInvoke((Action)form.Reveal); } catch (InvalidOperationException) { } }, null, -1, false);
        Application.Run(form);
    }

    // Versi lama yang masih ngumpet di tray ditutup, biar versi ini yang jalan.
    static void ReplaceOldVersions()
    {
        var me = Process.GetCurrentProcess();
        var mine = File.ReadAllBytes(System.Reflection.Assembly.GetExecutingAssembly().Location);
        var replaced = false;
        foreach (var other in Process.GetProcesses())
        {
            try
            {
                if (other.Id == me.Id || other.SessionId != me.SessionId || !other.ProcessName.StartsWith("MirrorHP", StringComparison.OrdinalIgnoreCase)) continue;
                if (File.ReadAllBytes(other.MainModule.FileName).SequenceEqual(mine)) continue; // versi sama: cukup dimunculin
                other.Kill(); other.WaitForExit(5000);
                replaced = true;
            }
            catch (Exception) { } // proses udah mati atau gak boleh diakses
        }
        if (!replaced) return;
        // Jendela HP peninggalan versi lama ikut ditutup.
        var ours = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MirrorHP") + Path.DirectorySeparatorChar;
        foreach (var p in Process.GetProcessesByName("scrcpy"))
            try { if (p.MainModule.FileName.StartsWith(ours, StringComparison.OrdinalIgnoreCase)) p.Kill(); }
            catch (Exception) { }
    }

    MainForm()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Mirror HP v31";
        ClientSize = new Size(1100, 680);
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1040, 560);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Ui.Bg; ForeColor = Color.White; Font = new Font("Segoe UI", 9.5f);

        // Header: judul di kiri, tombol aksi di kanan.
        var header = new Panel { Dock = DockStyle.Top, Height = 62 };
        var brand = new Label { Dock = DockStyle.Left, Width = 220, Text = "Mirror HP v31", Font = new Font("Segoe UI", 18, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(16, 0, 0, 0) };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 760, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, 12, 14, 0) };
        foreach (var b in new[] {
            Btn("Stop semua", Ui.Red, Ui.Red, 120, 38, StopAll),
            Btn("Keyboard + mouse ke HP", Ui.Field, Ui.Field, 210, 38, () => Start("input", null)),
            Btn("Mirroring", Ui.Field, Ui.Field, 130, 38, () => Start("mirror", null)),
            Btn("\u25B6  Mulai Desktop", Ui.Violet, Ui.Blue, 180, 38, () => Start("display", null)) })
        { b.Margin = new Padding(8, 0, 0, 0); actions.Controls.Add(b); }
        header.Controls.Add(brand); header.Controls.Add(actions);

        // Pengaturan: tiga kartu sejajar.
        var cards = new TableLayoutPanel { Dock = DockStyle.Top, Height = 156, ColumnCount = 3, RowCount = 1, Padding = new Padding(11, 0, 11, 0) };
        for (var i = 0; i < 3; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        cards.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var video = NewCard(cards, "VIDEO");
        br = Combo(video, "Bitrate (Mbps)", 14, 34, 140, "8", "2", "4", "8", "16", "32");
        fps = Combo(video, "FPS", 170, 34, 140, "60", "30", "60", "90", "120");
        ms = Combo(video, "Resolusi mirroring", 14, 86, 140, "1920", "0", "1024", "1280", "1920", "2560");
        off = Check("Matiin layar HP"); Put(video, off, 170, 86);
        keys = Check("0 = back, 9 = home"); keys.Checked = true; Put(video, keys, 170, 112);
        var screen = NewCard(cards, "LAYAR BARU");
        res = Combo(screen, "Resolusi", 14, 34, 140, "1920x1080", "1280x720", "1364x768", "1920x1080", "2560x1440", "1080x1920");
        Put(screen, FieldCaption("DPI"), 170, 34);
        dpi = new TextBox { Text = "200", Width = 140, BackColor = Ui.Field, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
        Put(screen, dpi, 170, 54);
        own = Check("Jendela sendiri"); Put(screen, own, 14, 107);
        look = Choice(screen, "Mode desktop", 170, 86, 140, "DeX mengambang", "DeX full layar", "Bawaan HP");
        var control = NewCard(cards, "KONTROL && SUARA");
        kb = Choice(control, "Keyboard", 14, 34, 140, "Biasa", "Fisik (kayak keyboard USB)", "Mati");
        mouse = Choice(control, "Mouse", 170, 34, 140, "Biasa", "Fisik (ada kursor di HP)", "Mati");
        audio = Choice(control, "Suara keluar di", 14, 86, 296, "Laptop", "HP", "Laptop + HP (Android 13+)");

        // Judul daftar app + pencarian.
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 52, WrapContents = false, Padding = new Padding(16, 9, 8, 0) };
        var title = new Label { Text = "Aplikasi", AutoSize = true, Font = new Font("Segoe UI", 13, FontStyle.Bold), Margin = new Padding(0, 4, 14, 0) };
        var find = Caption("Cari"); find.Margin = new Padding(3, 9, 6, 0);
        var box = new Panel { Size = new Size(320, 34), BackColor = Ui.Field, Margin = new Padding(0, 0, 10, 0) };
        search = new TextBox { Location = new Point(12, 8), Width = 296, BackColor = Ui.Field, ForeColor = Color.White, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 10.5f) };
        search.TextChanged += (s, e) => Draw();
        box.Controls.Add(search);
        var reload = Btn("Muat ulang", Ui.Field, Ui.Field, 110, 34, () => { loadedFor = null; Poll(); });
        reload.Margin = new Padding(0, 0, 14, 0);
        sys = Check("Tampilkan app bawaan"); sys.Margin = new Padding(0, 6, 0, 0); sys.CheckedChanged += (s, e) => Draw();
        top.Controls.Add(title); top.Controls.Add(find); top.Controls.Add(box); top.Controls.Add(reload); top.Controls.Add(sys);
        var song = Btn("\u266B  Putar lagu", Ui.Violet, Ui.Blue, 130, 34, PlaySong); song.Margin = new Padding(14, 0, 0, 0);
        top.Controls.Add(song);

        grid = new AppGrid { Dock = DockStyle.Fill };
        grid.Picked += Open;
        grid.Configure += Configure;
        grid.Badge = a => custom.ContainsKey(a.Pkg) ? custom[a.Pkg] : null;
        LoadCustom();
        LoadExtras();

        log = new TextBox { Dock = DockStyle.Bottom, Height = 110, Multiline = true, ReadOnly = true, Visible = false, ScrollBars = ScrollBars.Vertical, BackColor = Ui.Side, ForeColor = Ui.Muted, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 8.5f) };

        // Taskbar ala desktop.
        var bar = new Panel { Dock = DockStyle.Bottom, Height = 48, BackColor = Color.FromArgb(8, 9, 17) };
        var left = new Panel { Dock = DockStyle.Left, Width = 298, BackColor = bar.BackColor };
        var back = Btn("\u25C0  Kembali", Ui.Field, Ui.Field, 104, 32, Back); back.Width = 90; back.Location = new Point(10, 8); left.Controls.Add(back);
        var unlock = Btn("Buka kunci", Ui.Field, Ui.Field, 96, 32, Unlock); unlock.Location = new Point(106, 8); left.Controls.Add(unlock);
        var reboot = Btn("Restart HP", Ui.Field, Ui.Field, 86, 32, Reboot); reboot.Location = new Point(208, 8); left.Controls.Add(reboot);
        var right = new Panel { Dock = DockStyle.Right, Width = 230, BackColor = bar.BackColor };
        var toggle = Btn("Log", Ui.Field, Ui.Field, 60, 32, () => log.Visible = !log.Visible); toggle.Location = new Point(8, 8); right.Controls.Add(toggle);
        var floatButton = Btn("Info", Ui.Field, Ui.Field, 60, 32, ToggleInfo); floatButton.Location = new Point(76, 8); right.Controls.Add(floatButton);
        clock = new Label { Location = new Point(144, 8), Size = new Size(78, 32), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 11, FontStyle.Bold) };
        right.Controls.Add(clock);
        status = new Label { Dock = DockStyle.Fill, Text = "Menyiapkan...", ForeColor = Ui.Muted, TextAlign = ContentAlignment.MiddleCenter, AutoEllipsis = true };
        bar.Controls.Add(status); bar.Controls.Add(left); bar.Controls.Add(right);

        var tools = BuildTools();
        Controls.Add(grid); Controls.Add(top); Controls.Add(BuildMore()); Controls.Add(tools); Controls.Add(cards); Controls.Add(header); Controls.Add(log); Controls.Add(bar);
        ResumeLayout(false);
        LoadSettings();
        FormClosing += (s, e) => SaveSettings();
        if (File.Exists(Local("MirrorHP-accent.txt"))) SetAccent(File.ReadAllText(Local("MirrorHP-accent.txt")).Trim(), false);

        var timer = new Timer { Interval = 2000 };
        timer.Tick += (s, e) => Poll();
        var live = new Timer { Interval = 1000 };
        live.Tick += (s, e) => ReadInfo();
        live.Start();
        Shown += async (s, e) => {
            clock.Text = DateTime.Now.ToString("HH:mm");
            try { await Task.Run(() => Prepare()); timer.Start(); Poll(); }
            catch (Exception ex) { status.Text = "Gagal menyiapkan"; Error("Gagal menyiapkan scrcpy: " + ex.Message + "\nCek internet, lalu buka lagi."); }
        };
        FormClosing += (s, e) => {
            if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; HideToTray(); }
        };
        FormClosed += (s, e) => { tray.Visible = false; tray.Dispose(); };
        FormClosed += (s, e) => { if (hookHandle != IntPtr.Zero) UnhookWindowsHookEx(hookHandle); StopAll(); };
        HookKeys();
    }

    Label Caption(string t) { return new Label { Text = t, AutoSize = true, ForeColor = Ui.Muted }; }
    Label FieldCaption(string t) { var l = Caption(t); l.BackColor = Ui.Side; return l; }
    Card NewCard(TableLayoutPanel table, string name)
    {
        var card = new Card();
        Put(card, new Label { Text = name, AutoSize = true, BackColor = Ui.Side, ForeColor = Ui.Violet, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) }, 12, 9);
        table.Controls.Add(card);
        return card;
    }
    void Put(Control parent, Control c, int x, int y)
    {
        c.Location = new Point(x, y);
        if (c is CheckBox) c.BackColor = Ui.Side;
        parent.Controls.Add(c);
    }
    CheckBox Check(string t) { return new CheckBox { Text = t, AutoSize = true, Cursor = Cursors.Hand, Margin = new Padding(3, 6, 14, 3) }; }
    ComboBox Choice(Card p, string label, int x, int y, int width, params string[] items)
    {
        var c = Combo(p, label, x, y, width, "", items);
        c.DropDownStyle = ComboBoxStyle.DropDownList; c.SelectedIndex = 0;
        return c;
    }
    RButton Btn(string t, Color a, Color b, int width, int height, Action act)
    {
        var button = new RButton(a, b) { Text = t, Size = new Size(width, height), Margin = new Padding(0, 0, 0, 7), Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
        button.Click += (s, e) => { try { act(); } catch (Exception ex) { Error(ex.Message); } };
        return button;
    }
    ComboBox Combo(Card p, string label, int x, int y, int width, string value, params string[] items)
    {
        Put(p, FieldCaption(label), x, y);
        var c = new ComboBox { Width = width, DropDownWidth = Math.Max(width, 220), BackColor = Ui.Field, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        c.Items.AddRange(items); c.Text = value; Put(p, c, x, y + 20);
        return c;
    }
    void Error(string m) { MessageBox.Show(this, m, "Mirror HP", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    void Log(string line)
    {
        if (line == null || IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke((Action)(() => {
            log.AppendText(line + Environment.NewLine);
            var m = Regex.Match(line, @"New display:.*\(id=(\d+)\)");
            if (m.Success && desktop != null)
            {
                display = m.Groups[1].Value;
                if (dexStarted) LaunchDex(display);
            }
        })); } catch (InvalidOperationException) { }
    }

    // ---- scrcpy ----
    static string Find(string dir, string name)
    {
        return Directory.Exists(dir) ? Directory.GetFiles(dir, name, SearchOption.AllDirectories).FirstOrDefault() : null;
    }

    void Prepare()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MirrorHP");
        if (Find(dir, "scrcpy.exe") == null || Find(dir, "adb.exe") == null) Install(dir);
        scrcpy = Find(dir, "scrcpy.exe"); adb = Find(dir, "adb.exe");
    }

    void Install(string dir)
    {
        BeginInvoke((Action)(() => status.Text = "Download scrcpy (sekali aja)..."));
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        var web = new WebClient();
        web.Headers["User-Agent"] = "MirrorHP";
        var json = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(web.DownloadString("https://api.github.com/repos/Genymobile/scrcpy/releases/latest"));
        var asset = ((IEnumerable)json["assets"]).Cast<Dictionary<string, object>>()
            .First(a => ((string)a["name"]).StartsWith("scrcpy-win64") && ((string)a["name"]).EndsWith(".zip"));
        var zip = Path.GetTempFileName();
        var staging = dir + ".new";
        try
        {
            web.Headers["User-Agent"] = "MirrorHP";
            web.DownloadFile((string)asset["browser_download_url"], zip);
            object digest;
            if (asset.TryGetValue("digest", out digest) && digest != null)
                using (var f = File.OpenRead(zip))
                {
                    var got = "sha256:" + BitConverter.ToString(SHA256.Create().ComputeHash(f)).Replace("-", "").ToLower();
                    if (got != (string)digest) throw new Exception("checksum gak cocok, download rusak");
                }
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            ZipFile.ExtractToDirectory(zip, staging);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.Move(staging, dir);
        }
        finally { File.Delete(zip); }
    }

    ProcessStartInfo Info(string file, string args)
    {
        var i = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8, WorkingDirectory = Path.GetDirectoryName(file) };
        i.EnvironmentVariables["ADB"] = adb;
        return i;
    }

    string Run(string file, string args, int timeout = 40000)
    {
        using (var p = Process.Start(Info(file, args)))
        {
            var o = p.StandardOutput.ReadToEndAsync();
            var e = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeout)) { p.Kill(); throw new Exception("HP kelamaan jawab"); }
            return o.Result + e.Result;
        }
    }

    string Serial()
    {
        var m = Regex.Match(Run(adb, "devices"), @"^(\S+)\tdevice\r?$", RegexOptions.Multiline);
        return m.Success ? m.Groups[1].Value : null;
    }

    string NeedDevice()
    {
        if (adb == null) throw new Exception("Masih menyiapkan scrcpy.");
        var s = Serial();
        if (s == null) throw new Exception("HP belum kedeteksi. Cek kabel data, Debugging USB, dan pop-up 'Izinkan' di HP.");
        return s;
    }

    async void Poll()
    {
        clock.Text = DateTime.Now.ToString("HH:mm");
        if (polling || adb == null) return;
        polling = true;
        try
        {
            var dev = await Task.Run(() => Serial());
            if (dev == null) info = "";
            connected = dev;
            status.Text = dev == null ? "Colok HP + nyalain Debugging USB" : StatusLine();
            if (dev != null && dev != loadedFor)
            {
                loadedFor = dev;
                status.Text = "Memuat daftar app...";
                var output = await Task.Run(() => Run(scrcpy, "-s " + dev + " --list-apps"));
                apps = Regex.Matches(output, @"^[ \t]*([*-])[ \t]+(.+?)[ \t]+([A-Za-z0-9_]+(?:\.[A-Za-z0-9_]+)+)[ \t]*\r?$", RegexOptions.Multiline)
                    .Cast<Match>().Select(m => new App { Sys = m.Groups[1].Value == "*", Name = m.Groups[2].Value, Pkg = m.Groups[3].Value })
                    .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                Draw();
                if (apps.Count == 0) Log(output);
            }
        }
        catch (Exception ex) { status.Text = ex.Message; }
        finally { polling = false; }
    }

    void Draw()
    {
        var q = search.Text.ToLower();
        var known = new[] { "com.google.android.youtube", "com.android.chrome", "com.whatsapp" };
        grid.SetApps(apps.Where(a => a.Name.ToLower().Contains(q) && (q != "" || sys.Checked || !a.Sys || known.Contains(a.Pkg) || grid.Favorites.Contains(a.Pkg)))
            .OrderByDescending(a => grid.Favorites.Contains(a.Pkg)).ToList());
    }

    // ---- shortcut keyboard ----
    delegate IntPtr KeyHook(int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int type, KeyHook hook, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto)] static extern IntPtr GetModuleHandle(string name);
    KeyHook hookProc; // disimpan supaya gak dibuang garbage collector
    IntPtr hookHandle;
    HashSet<int> held = new HashSet<int>();

    void HookKeys()
    {
        if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
        hookProc = OnKey;
        hookHandle = SetWindowsHookEx(13, hookProc, GetModuleHandle(null), 0); // 13 = keyboard low level
        if (hookHandle == IntPtr.Zero) Log("Shortcut keyboard gagal dipasang");
    }

    IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0)
        {
            var key = Marshal.ReadInt32(data);
            var m = message.ToInt32();
            var press = m == 0x100 || m == 0x104;
            if (!press && held.Remove(key)) return (IntPtr)1;
            if (press && (key == '0' || key == '9') && keys.Checked
                && GetAsyncKeyState(0x10) >= 0 && GetAsyncKeyState(0x11) >= 0 && GetAsyncKeyState(0x12) >= 0)
            {
                int pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
                string[] target;
                lock (windows) windows.TryGetValue(pid, out target);
                if (target != null)
                {
                    if (held.Add(key)) Press(target[0], target[1], key == '0'); // tahan tombol = sekali aja
                    return (IntPtr)1; // jangan diterusin ke HP
                }
            }
        }
        // Ctrl+Shift + panah / plus / minus: atur jendela app di desktop.
        if (code >= 0 && (message.ToInt32() == 0x100 || message.ToInt32() == 0x104)
            && GetAsyncKeyState(0x10) < 0 && GetAsyncKeyState(0x11) < 0)
        {
            var key = Marshal.ReadInt32(data);
            var action = Array.IndexOf(new[] { 0x25, 0x27, 0x26, 0x28, 0xBB, 0xBD }, key); // kiri kanan atas bawah + -
            if (action >= 0)
            {
                int pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
                string[] target;
                lock (windows) windows.TryGetValue(pid, out target);
                if (target != null && target[1] != "0")
                {
                    if (held.Add(key)) ArrangeWindow(target[0], target[1], action);
                    return (IntPtr)1;
                }
            }
        }
        return CallNextHookEx(hookHandle, code, message, data);
    }

    void Press(string dev, string id, bool back)
    {
        var dexHome = !back && dexStarted && id == display && deskToken != null;
        var command = dexHome
            ? "-s " + dev + " shell am start --display " + id + " --windowingMode 1 -n com.mirrorhp.desk/.Home --es token " + deskToken + " --ei accent " + Accent()
            : "-s " + dev + " shell input -d " + id + " keyevent " + (back ? 4 : 3);
        Task.Run(() => { try { Run(adb, command); } catch (Exception ex) { Log(ex.Message); } });
    }

    // ---- atur ukuran jendela ----
    // 0 kiri, 1 kanan, 2 penuh, 3 kecil di tengah, 4 besarin, 5 kecilin
    void ArrangeWindow(string dev, string id, int action)
    {
        var screen = Regex.Match(res.Text.ToLower(), @"^\s*(\d+)x(\d+)\s*$");
        int density;
        if (!screen.Success) return;
        if (!int.TryParse(dpi.Text, out density)) density = 200;
        int w = int.Parse(screen.Groups[1].Value), h = int.Parse(screen.Groups[2].Value) - 52 * density / 160;
        if (!dev.StartsWith("-s ")) dev = "-s " + dev;
        Task.Run(() =>
        {
            try
            {
                var task = TopTask(Run(adb, dev + " shell am stack list"), id);
                if (task == null) { Log("Gak ketemu jendela app di desktop"); return; }
                int left = task[1], top = task[2], right = task[3], bottom = task[4];
                if (action == 0) { left = 0; top = 0; right = w / 2; bottom = h; }
                else if (action == 1) { left = w / 2; top = 0; right = w; bottom = h; }
                else if (action == 2) { left = 0; top = 0; right = w; bottom = h; }
                else
                {
                    int cx = (left + right) / 2, cy = (top + bottom) / 2, nw = right - left, nh = bottom - top;
                    if (action == 3) { nw = w / 2; nh = h * 6 / 10; cx = w / 2; cy = h / 2; }
                    else { var step = action == 4 ? 1 : -1; nw += step * w / 10; nh += step * h / 10; }
                    nw = Math.Max(w / 4, Math.Min(w, nw)); nh = Math.Max(h / 4, Math.Min(h, nh));
                    left = Math.Max(0, Math.Min(w - nw, cx - nw / 2)); top = Math.Max(0, Math.Min(h - nh, cy - nh / 2));
                    right = left + nw; bottom = top + nh;
                }
                Run(adb, dev + " shell am task resizeable " + task[0] + " 2");
                var result = Run(adb, dev + " shell am task resize " + task[0] + " " + left + " " + top + " " + right + " " + bottom).Trim();
                Log("Ukuran jendela: " + (right - left) + "x" + (bottom - top) + " " + result);
            }
            catch (Exception ex) { Log(ex.Message); }
        });
    }

    // Jendela app paling atas di layar itu: { taskId, kiri, atas, kanan, bawah }.
    static int[] TopTask(string list, string display)
    {
        var current = "";
        foreach (var line in list.Split(new[] { '\n' }))
        {
            var header = Regex.Match(line, @"displayId=(\d+)");
            if (header.Success) current = header.Groups[1].Value;
            var m = Regex.Match(line, @"taskId=(\d+): ([\w.]+)/\S*\s+bounds=\[(\d+),(\d+)\]\[(\d+),(\d+)\]");
            if (!m.Success || current != display || m.Groups[2].Value == "com.mirrorhp.desk" || line.Contains("visible=false")) continue;
            return new[] { 1, 3, 4, 5, 6 }.Select(i => int.Parse(m.Groups[i].Value)).ToArray();
        }
        return null;
    }

    // ---- putar lagu ----
    static readonly string[] Players = { "Spotify", "YouTube Music", "YouTube" };
    static readonly string[] PlayerPackages = { "com.spotify.music", "com.google.android.apps.youtube.music", "com.google.android.youtube" };
    int player = -1;

    void PlaySong()
    {
        var dev = "-s " + NeedDevice();
        var names = Players.ToList();
        var packages = PlayerPackages.ToList();
        var auvalys = apps.FirstOrDefault(a => a.Name.IndexOf("Auvalys", StringComparison.OrdinalIgnoreCase) >= 0);
        if (auvalys != null) { names.Add(auvalys.Name); packages.Add(auvalys.Pkg); }
        if (player < 0 || player >= names.Count) player = Math.Max(0, packages.FindIndex(p => apps.Any(a => a.Pkg == p)));
        using (var f = new Form { Text = "Putar lagu", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(340, 190), BackColor = Ui.Side, ForeColor = Color.White, Font = Font })
        {
            f.SuspendLayout();
            f.AutoScaleDimensions = new SizeF(96, 96); f.AutoScaleMode = AutoScaleMode.Dpi;
            var l1 = Caption("Judul lagu (boleh sama penyanyinya)"); l1.Location = new Point(14, 12);
            var box = new TextBox { Location = new Point(16, 36), Width = 308, BackColor = Ui.Field, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            var l2 = Caption("Putar pakai"); l2.Location = new Point(14, 70);
            var choice = new ComboBox { Location = new Point(16, 94), Width = 308, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Ui.Field, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            choice.Items.AddRange(names.ToArray()); choice.SelectedIndex = player;
            var ok = Btn("Putar", Ui.Violet, Ui.Blue, 308, 36, () => f.DialogResult = DialogResult.OK); ok.Location = new Point(16, 138);
            f.Controls.AddRange(new Control[] { l1, box, l2, choice, ok });
            f.AcceptButton = ok;
            f.ResumeLayout(false);
            if (f.ShowDialog(this) != DialogResult.OK || box.Text.Trim() == "") return;
            player = choice.SelectedIndex;
            Play(dev, box.Text.Trim(), packages[player]);
        }
    }

    async void Play(string dev, string song, string package)
    {
        try
        {
            // Tanda kutip dijinakin supaya judul gak kebaca sebagai perintah di HP.
            var safe = song.Replace("\"", "").Replace("\\", "").Replace("'", "'\\''");
            status.Text = "Nyari: " + song;
            var result = await Task.Run(() =>
            {
                Run(adb, dev + " shell input keyevent 224");
                return Run(adb, dev + " shell \"am start -a android.media.action.MEDIA_PLAY_FROM_SEARCH --es query '" + safe + "' -p " + package + "\"");
            });
            Log(result.Trim());
            if (!result.Contains("Error")) return;
            if (PlayerPackages.Contains(package)) throw new Exception("Gak bisa dibuka. Pastiin app-nya udah terinstall di HP.");
            // App lain belum tentu ngerti perintah cari: buka aja app-nya.
            await Task.Run(() => Run(adb, dev + " shell monkey -p " + package + " -c android.intent.category.LAUNCHER 1"));
            throw new Exception("App ini gak bisa nerima judul lagu dari laptop. App-nya udah dibuka, cari manual di situ.");
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    // ---- toolbar kedua ----
    Process recorder;
    string recordFile, dataFile;
    RButton recordButton, dataButton;

    static string NewFile(string name, string extension)
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MirrorHP");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, name + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "." + extension);
    }

    Control BuildMore()
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, WrapContents = false, Padding = new Padding(16, 1, 0, 0) };
        Func<string, int, Action, RButton> add = (text, width, act) =>
        {
            var b = Btn(text, Ui.Field, Ui.Field, width, 32, act);
            b.Margin = new Padding(0, 0, 6, 0); row.Controls.Add(b); return b;
        };
        Action<string> label = text => { var l = Caption(text); l.Margin = new Padding(6, 8, 6, 0); row.Controls.Add(l); };
        label("Musik");
        add("<<", 40, () => Key("input keyevent 88"));
        add("Play/Pause", 96, () => Key("input keyevent 85"));
        add(">>", 40, () => Key("input keyevent 87"));
        label("Rekam");
        recordButton = add("Rekam layar", 108, ToggleRecord);
        dataButton = add("Rekam data", 104, ToggleData);
        add("Folder", 66, () => Process.Start(Path.GetDirectoryName(NewFile("x", "tmp"))));
        label("App");
        add("Pemakan RAM", 116, ShowMemory);
        add("Bersihin RAM", 112, CleanMemory);
        add("Install APK", 100, InstallFile);
        return row;
    }

    void ToggleRecord()
    {
        if (recorder == null) { Start("record", null); return; }
        // Tutup lewat jendelanya biar file MP4-nya diselesaikan dengan benar.
        if (!recorder.CloseMainWindow()) throw new Exception("Tutup jendela MEREKAM lewat tombol X-nya.");
    }

    void ToggleData()
    {
        if (dataFile != null)
        {
            status.Text = "Data disimpan: " + dataFile;
            dataFile = null; dataButton.Text = "Rekam data"; return;
        }
        NeedDevice();
        var file = NewFile("data", "csv");
        File.WriteAllText(file, "Jam;FPS;Suhu CPU;Suhu GPU;Frekuensi;RAM" + Environment.NewLine, System.Text.Encoding.UTF8);
        dataFile = file; dataButton.Text = "Stop data";
    }

    async void CleanMemory()
    {
        try
        {
            var dev = "-s " + NeedDevice();
            var result = await Task.Run(() =>
            {
                var before = Ram(Run(adb, dev + " shell cat /proc/meminfo"));
                Run(adb, dev + " shell am kill-all"); // cuma proses di belakang, app yang lagi dipakai aman
                System.Threading.Thread.Sleep(1500);
                return "RAM " + before + "  ->  " + Ram(Run(adb, dev + " shell cat /proc/meminfo"));
            });
            MessageBox.Show(this, "App di belakang udah dibersihin.\n" + result, "Mirror HP");
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    // Baris "123,456K: nama.paket (pid ...)" dari dumpsys meminfo, terbesar duluan.
    static List<KeyValuePair<string, int>> TopMemory(string text)
    {
        var list = new List<KeyValuePair<string, int>>();
        var start = text.IndexOf("Total PSS by process");
        if (start < 0) start = text.IndexOf("Total RSS by process");
        if (start < 0) return list;
        foreach (var line in text.Substring(start).Split(new[] { '\n' }).Skip(1))
        {
            var m = Regex.Match(line, @"^\s*([\d,]+)K: ([\w.:]+) \(pid");
            if (!m.Success) break;
            list.Add(new KeyValuePair<string, int>(m.Groups[2].Value, int.Parse(m.Groups[1].Value.Replace(",", "")) / 1024));
            if (list.Count == 15) break;
        }
        return list;
    }

    async void ShowMemory()
    {
        try
        {
            var dev = "-s " + NeedDevice();
            status.Text = "Ngitung pemakaian RAM...";
            var top = await Task.Run(() => TopMemory(Run(adb, dev + " shell dumpsys meminfo")));
            if (top.Count == 0) throw new Exception("HP gak ngasih data pemakaian RAM.");
            using (var f = new Form { Text = "App paling makan RAM", MaximizeBox = false, MinimizeBox = false, FormBorderStyle = FormBorderStyle.FixedDialog, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(420, 390), BackColor = Ui.Side, ForeColor = Color.White, Font = Font })
            {
                f.SuspendLayout();
                f.AutoScaleDimensions = new SizeF(96, 96); f.AutoScaleMode = AutoScaleMode.Dpi;
                var box = new ListBox { Location = new Point(12, 12), Size = new Size(396, 320), BackColor = Ui.Field, ForeColor = Color.White, BorderStyle = BorderStyle.None };
                foreach (var item in top)
                {
                    var known = apps.FirstOrDefault(a => a.Pkg == item.Key);
                    box.Items.Add(item.Value + " MB   " + (known != null ? known.Name : item.Key));
                }
                var kill = Btn("Tutup paksa yang dipilih", Ui.Red, Ui.Red, 396, 36, () =>
                {
                    if (box.SelectedIndex < 0) return;
                    var package = top[box.SelectedIndex].Key;
                    // App bawaan/sistem jangan ditutup, HP bisa ngaco.
                    if (!apps.Any(a => a.Pkg == package && !a.Sys)) throw new Exception("Cuma app yang lu install sendiri yang bisa ditutup.");
                    Key("am force-stop " + package);
                    f.Close();
                });
                kill.Location = new Point(12, 342);
                f.Controls.Add(box); f.Controls.Add(kill);
                f.ResumeLayout(false);
                f.ShowDialog(this);
            }
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    async void InstallFile()
    {
        try
        {
            var dev = "-s " + NeedDevice();
            string path;
            using (var open = new OpenFileDialog { Filter = "File APK|*.apk" })
            {
                if (open.ShowDialog(this) != DialogResult.OK) return;
                path = open.FileName;
            }
            status.Text = "Install " + Path.GetFileName(path) + "... (cek HP kalau ada pop-up)";
            var result = await Task.Run(() => Run(adb, dev + " install -r \"" + path + "\"", 300000));
            if (!result.Contains("Success")) throw new Exception("Gagal install: " + result.Trim());
            MessageBox.Show(this, Path.GetFileName(path) + " berhasil diinstall.", "Mirror HP");
            loadedFor = null; // muat ulang daftar app
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    // ---- mode DeX ----
    static string DexFlag { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MirrorHP-dex.txt"); } }

    // Ngubah setelan HP, jadi minta izin dulu (sekali aja).
    bool DexAllowed()
    {
        if (File.Exists(DexFlag)) return true;
        var answer = MessageBox.Show(this, "Mode DeX bakal:\n\n1. Pasang app kecil \"Mirror Desktop\" di HP\n2. Nyalain setelan developer: jendela bebas dan paksa app bisa di-resize\n\nSetelah pertama kali, restart HP sekali biar app bisa kebuka jadi jendela. Lanjut?", "Mirror HP", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return false;
        File.WriteAllLines(DexFlag, new[] { "ok" });
        return true;
    }

    async void LaunchDex(string id)
    {
        try
        {
            status.Text = "Menyiapkan desktop DeX... (cek HP kalau ada pop-up izin pasang)";
            await Task.Run(() =>
            {
                var dev = "-s " + NeedDevice();
                InstallHelper(dev);
                string result;
                Run(adb, dev + " shell settings put global enable_freeform_support 1");
                Run(adb, dev + " shell settings put global force_resizable_activities 1");
                if (Run(adb, dev + " shell settings get global enable_freeform_support").Trim() != "1")
                    Log("HP nolak setelan jendela bebas. Nyalain 'Nonaktifkan pemantauan izin' di Opsi pengembang.");
                else Log("Jendela bebas aktif. Kalau app belum mengambang, restart HP sekali.");
                var token = Guid.NewGuid().ToString("N");
                deskToken = token;
                StartBridge(dev, id, token);
                result = Run(adb, dev + " shell am start --display " + id + " -n com.mirrorhp.desk/.Home --es token " + token + " --ei accent " + Accent());
                if (result.Contains("Error")) throw new Exception(result.Trim());
                if (File.Exists(WallpaperFile))
                {
                    System.Threading.Thread.Sleep(1500); // tunggu folder app-nya ada
                    Log(Run(adb, dev + " push \"" + WallpaperFile + "\" " + PhoneFiles + "/wallpaper").Trim());
                    Run(adb, dev + " shell am start --display " + id + " -n com.mirrorhp.desk/.Home --es token " + token + " --ei accent " + Accent());
                }
                else Run(adb, dev + " shell rm -f " + PhoneFiles + "/wallpaper");
            });
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    // Launcher di HP gak boleh buka app sendiri, jadi dia nulis permintaan ke log
    // dan laptop yang membukanya. Token mencegah app lain ikut nyuruh.
    void StartBridge(string dev, string id, string token)
    {
        StopBridge();
        var seen = new HashSet<string>();
        var p = new Process { StartInfo = Info(adb, dev + " logcat -T 1 -v raw -s MirrorDesk:*") };
        p.OutputDataReceived += (s, e) =>
        {
            var command = Regex.Match(e.Data ?? "", "^" + token + @" @(home|close)(?: ([\w.]+))?\s*$");
            if (command.Success)
            {
                try
                {
                    Log(Run(adb, dev + (command.Groups[1].Value == "home"
                        ? " shell am start --display " + id + " --windowingMode 1 -n com.mirrorhp.desk/.Home --es token " + token + " --ei accent " + Accent()
                        : " shell am force-stop " + command.Groups[2].Value)).Trim());
                }
                catch (Exception ex) { Log(ex.Message); }
                return;
            }
            var m = Regex.Match(e.Data ?? "", "^" + token + @" ([\w.]+/[\w.$]+)\s*$");
            if (!m.Success) return;
            try
            {
                var component = m.Groups[1].Value;
                Log("Diminta HP: " + component);
                // Pertama kali: matiin dulu (-S), biar gak nongol di layar HP.
                var fresh = seen.Add(component.Split(new[] { '/' })[0]) ? "-S " : "";
                var start = dev + " shell am start " + fresh + "--display " + id;
                var target = " -a android.intent.action.MAIN -c android.intent.category.LAUNCHER -n '" + component + "'";
                // 1 = full layar. Mode jendela (5) gak nongol di sebagian HP.
                var package = component.Split(new[] { '/' })[0];
                var percent = Percent(package);
                var windowed = percent < 100 || floating;
                var result = Run(adb, start + " --windowingMode " + (windowed ? "5" : "1") + target);
                Log(result.Trim());
                if (windowed) ResizeWindow(dev, id, package, percent);
                // Catat app-nya mendarat di layar mana.
                System.Threading.Thread.Sleep(2500);
                Log(Run(adb, dev + " shell \"dumpsys activity activities | grep -E 'Display #|ResumedActivity'\"").Trim());
            }
            catch (Exception ex) { Log(ex.Message); }
        };
        p.ErrorDataReceived += (s, e) => Log(e.Data);
        p.Start();
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        bridge = p;
    }

    void StopBridge()
    {
        var p = bridge; bridge = null;
        if (p != null) try { p.Kill(); } catch (InvalidOperationException) { }
    }

    // ---- toolbar: preset, tombol HP, ikon, tema ----
    NotifyIcon tray;
    bool quitting, told;
    string connected;
    bool reading;
    string info = "";
    Dictionary<string, int> sizes = new Dictionary<string, int>(); // paket -> persen jendela

    static string Local(string name) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name); }
    static string WallpaperFile { get { return Local("MirrorHP-wallpaper"); } }
    const string PhoneFiles = "/sdcard/Android/data/com.mirrorhp.desk/files";

    Control BuildTools()
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, WrapContents = false, Padding = new Padding(16, 5, 0, 0) };
        Action<string, int, Action> add = (text, width, act) =>
        {
            var b = Btn(text, Ui.Field, Ui.Field, width, 32, act);
            b.Margin = new Padding(0, 0, 6, 0); row.Controls.Add(b);
        };
        Action<string> label = text => { var l = Caption(text); l.Margin = new Padding(6, 8, 6, 0); row.Controls.Add(l); };
        label("Preset");
        add("Nonton", 76, () => Preset("16", "60", "1920", "1920x1080"));
        add("Hemat", 72, () => Preset("4", "30", "1280", "1280x720"));
        add("Game", 68, () => Preset("16", "90", "1280", "1280x720"));
        label("HP");
        add("Vol -", 62, () => Key("input keyevent 25"));
        add("Vol +", 62, () => Key("input keyevent 24"));
        add("Power", 68, () => Key("input keyevent 26"));
        add("Notifikasi", 90, () => Key("cmd statusbar expand-notifications"));
        label(" ");
        add("Ikon asli", 86, FetchIcons);
        add("Tema", 66, Theme);
        label("Jendela");
        var symbols = new[] { "\u25E7", "\u25E8", "\u25A1", "-", "+" };
        var actions = new[] { 0, 1, 2, 5, 4 };
        for (var i = 0; i < symbols.Length; i++)
        {
            var action = actions[i];
            add(symbols[i], 34, () =>
            {
                if (display == null) throw new Exception("Mulai Desktop dulu, terus buka app di mode DeX mengambang.");
                ArrangeWindow(NeedDevice(), display, action);
            });
        }

        var menu = new ContextMenuStrip();
        menu.Items.Add("Buka Mirror HP", null, (s, e) => Reveal());
        menu.Items.Add("Info melayang", null, (s, e) => ToggleInfo());
        menu.Items.Add("Keluar", null, (s, e) => { quitting = true; Close(); });
        tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "Mirror HP", ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) Reveal(); };
        return row;
    }

    public void Reveal() { Show(); WindowState = FormWindowState.Maximized; Activate(); }

    void HideToTray()
    {
        Hide();
        if (!told) tray.ShowBalloonTip(4000, "Mirror HP masih jalan", "Klik ikon ini buat munculin lagi. Klik kanan > Keluar buat nutup.", ToolTipIcon.Info);
        told = true;
    }

    void Preset(string bitrate, string frames, string mirror, string screen)
    {
        br.Text = bitrate; fps.Text = frames; ms.Text = mirror; res.Text = screen;
        status.Text = "Preset dipasang, berlaku pas jendela dibuka lagi";
    }

    void Key(string shell)
    {
        var dev = NeedDevice();
        Task.Run(() => { try { Run(adb, "-s " + dev + " shell " + shell); } catch (Exception ex) { Log(ex.Message); } });
    }

    async void ReadInfo()
    {
        clock.Text = DateTime.Now.ToString("HH:mm");
        // Gak usah baca kalau lagi ngumpet di tray atau bacaan sebelumnya belum kelar.
        var dev = connected;
        if (infoBox != null && dev == null) infoBox.Show("HP belum tersambung");
        if (freqBox != null && dev == null) freqBox.Show("HP belum tersambung");
        if (dev == null || reading || (!Visible && infoBox == null && freqBox == null && dataFile == null)) return;
        reading = true;
        try
        {
            if (dev != namedDevice)
            {
                var names = await Task.Run(() => Run(adb, "-s " + dev + " shell \"echo a=$(getprop ro.soc.manufacturer); echo b=$(getprop ro.soc.model); echo c=$(getprop ro.board.platform); echo d=$(cat /sys/class/power_supply/battery/model_name 2>/dev/null); dumpsys battery | grep technology\""));
                ReadNames(names);
                namedDevice = dev;
            }
            var text = await Task.Run(() => Run(adb, "-s " + dev + " shell \"cat /proc/meminfo; cat /sys/devices/system/cpu/cpu[0-9]*/cpufreq/scaling_cur_freq 2>/dev/null | sed s/^/freq=/; for p in /sys/devices/system/cpu/cpufreq/policy*; do echo cluster=$(cat $p/related_cpus):$(cat $p/scaling_cur_freq):$(cat $p/cpuinfo_max_freq); done 2>/dev/null; dumpsys thermalservice\""));
            if (dev != connected) return;
            var now = text.IndexOf("Current temperatures from HAL");
            var sensors = now < 0 ? text : text.Substring(now);
            string cpu = Hottest(sensors, 0), gpu = Hottest(sensors, 1), ram = Ram(text), speed = Frequency(text), rate = Fps();
            info = "FPS " + rate + "  \u2022  CPU " + cpu + "  \u2022  " + speed + "  \u2022  GPU " + gpu + "  \u2022  RAM " + ram;
            if (infoBox != null)
                infoBox.Show("FPS " + rate + "\nSuhu CPU " + cpu + "\nSuhu GPU " + gpu + "\nRAM " + ram,
                    "CPU " + cpuName + "\nBaterai " + batteryName);
            if (freqBox != null) freqBox.Show("Frekuensi CPU\n" + Clusters(text));
            status.Text = StatusLine();
            if (dataFile != null)
                File.AppendAllText(dataFile, DateTime.Now.ToString("HH:mm:ss") + ";" + rate + ";" + cpu + ";" + gpu + ";" + speed + ";" + ram + Environment.NewLine, System.Text.Encoding.UTF8);
        }
        catch (Exception ex) { Log(ex.Message); }
        finally { reading = false; }
    }

    string namedDevice, cpuName = "-", batteryName = "-";
    Dictionary<int, KeyValuePair<int, DateTime>> fpsBy = new Dictionary<int, KeyValuePair<int, DateTime>>();

    static string Value(string text, string key)
    {
        return Regex.Match(text, "^" + key + @"=(.*?)\r?$", RegexOptions.Multiline).Groups[1].Value.Trim();
    }

    void ReadNames(string text)
    {
        string maker = Value(text, "a"), model = Value(text, "b"), board = Value(text, "c"), battery = Value(text, "d");
        if (maker == "QTI" || maker == "Qualcomm") maker = "Snapdragon";
        if (maker.Equals("Mediatek", StringComparison.OrdinalIgnoreCase)) maker = "MediaTek";
        cpuName = model != "" ? (maker + " " + model).Trim() : board != "" ? board : "gak kebaca";
        var kind = Regex.Match(text, @"technology: (\S+)").Groups[1].Value;
        batteryName = battery != "" ? battery + (kind != "" ? " (" + kind + ")" : "") : kind != "" ? kind : "gak kebaca";
    }

    static string Comma(double value) { return value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ','); }

    // Terpakai / total dalam GB.
    static string Ram(string text)
    {
        var total = Regex.Match(text, @"MemTotal:\s+(\d+)");
        var free = Regex.Match(text, @"MemAvailable:\s+(\d+)");
        if (!total.Success || !free.Success) return "gak kebaca";
        double all = double.Parse(total.Groups[1].Value) / 1048576, left = double.Parse(free.Groups[1].Value) / 1048576;
        return Comma(all - left) + "/" + Comma(all) + " GB";
    }

    // Inti CPU yang lagi paling kencang.
    static string Frequency(string text)
    {
        var fastest = 0.0;
        foreach (Match m in Regex.Matches(text, @"freq=(\d+)")) fastest = Math.Max(fastest, double.Parse(m.Groups[1].Value));
        return fastest > 0 ? Comma(fastest / 1000000) + " GHz" : "gak kebaca";
    }

    // FPS gambar yang diterima laptop, dari jendela yang lagi aktif.
    string Fps()
    {
        var active = 0;
        if (Environment.OSVersion.Platform == PlatformID.Win32NT) GetWindowThreadProcessId(GetForegroundWindow(), out active);
        lock (fpsBy)
        {
            if (fpsBy.Count == 0) return "-";
            KeyValuePair<int, DateTime> pick;
            if (!fpsBy.TryGetValue(active, out pick)) pick = fpsBy.Values.OrderByDescending(x => x.Value).First();
            // Layar HP diam = gak ada frame baru.
            return (DateTime.Now - pick.Value).TotalSeconds > 2.5 ? "0" : pick.Key.ToString();
        }
    }

    InfoBox infoBox, freqBox;

    void ToggleInfo()
    {
        if (infoBox != null || freqBox != null)
        {
            if (infoBox != null) infoBox.Close();
            if (freqBox != null) freqBox.Close();
            return;
        }
        var font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        infoBox = new InfoBox(font);
        infoBox.FormClosed += (s, e) => infoBox = null;
        ((Form)infoBox).Show();
        freqBox = new InfoBox(font);
        freqBox.Location = new Point(infoBox.Left, infoBox.Top + (int)(130 * DeviceScale()));
        freqBox.FormClosed += (s, e) => freqBox = null;
        ((Form)freqBox).Show();
    }

    float DeviceScale() { using (var g = CreateGraphics()) return g.DpiX / 96f; }

    // Satu baris per cluster: frekuensi sekarang / maksimalnya.
    static string Clusters(string text)
    {
        var lines = new List<string>();
        foreach (Match m in Regex.Matches(text, @"cluster=([\d ]+):(\d+):(\d+)"))
        {
            var cores = m.Groups[1].Value.Trim().Split(new[] { ' ' });
            var range = cores.Length > 1 ? cores[0] + "-" + cores[cores.Length - 1] : cores[0];
            lines.Add("Cluster " + (lines.Count + 1) + " (core " + range + "):  "
                + Comma(double.Parse(m.Groups[2].Value) / 1000000) + " / " + Comma(double.Parse(m.Groups[3].Value) / 1000000) + " GHz");
        }
        return lines.Count > 0 ? string.Join("\n", lines.ToArray()) : "Gak kebaca di HP ini";
    }

    void Reboot()
    {
        var dev = "-s " + NeedDevice();
        if (MessageBox.Show(this, "Restart HP sekarang?\nMirroring bakal ketutup, dan kerjaan di HP yang belum disimpan bisa hilang.", "Mirror HP", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        StopAll();
        status.Text = "HP lagi restart...";
        Task.Run(() => { try { var r = Run(adb, dev + " reboot").Trim(); if (r != "") Log(r); } catch (Exception ex) { Log(ex.Message); } });
    }

    // ---- buka kunci layar ----
    // Cuma buat HP sendiri yang udah ngizinin Debugging USB. PIN gak disimpan.
    void Unlock()
    {
        var dev = "-s " + NeedDevice();
        var pin = AskPin();
        if (pin == null) return;
        if (pin != "" && !Regex.IsMatch(pin, @"^[A-Za-z0-9]{4,32}$")) throw new Exception("PIN/password cuma boleh huruf dan angka, minimal 4.");
        Task.Run(() =>
        {
            try
            {
                Run(adb, dev + " shell input keyevent 224"); // nyalain layar
                System.Threading.Thread.Sleep(500);
                Run(adb, dev + " shell wm dismiss-keyguard"); // munculin kolom PIN
                System.Threading.Thread.Sleep(900);
                if (pin == "") return;
                // Ketik PIN hanya kalau HP beneran terkunci, biar gak nyasar ke chat atau app lain.
                var state = Regex.Match(Run(adb, dev + " shell dumpsys trust"), @"deviceLocked=(\d)");
                if (!state.Success || state.Groups[1].Value != "1") { Log("PIN gak diketik: HP gak kebaca dalam keadaan terkunci"); return; }
                Run(adb, dev + " shell input text " + pin);
                Run(adb, dev + " shell input keyevent 66");
            }
            catch (Exception ex) { Log(ex.Message); }
        });
    }

    string AskPin()
    {
        using (var f = new Form { Text = "Buka kunci HP", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(300, 140), BackColor = Ui.Side, ForeColor = Color.White, Font = Font })
        {
            f.SuspendLayout();
            f.AutoScaleDimensions = new SizeF(96, 96); f.AutoScaleMode = AutoScaleMode.Dpi;
            var l = Caption("PIN / password (kosongin kalau pakai pola)"); l.Location = new Point(14, 12);
            var box = new TextBox { Location = new Point(16, 40), Width = 268, UseSystemPasswordChar = true, BackColor = Ui.Field, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            var ok = Btn("Buka", Ui.Violet, Ui.Blue, 268, 36, () => f.DialogResult = DialogResult.OK); ok.Location = new Point(16, 84);
            f.Controls.AddRange(new Control[] { l, box, ok });
            f.AcceptButton = ok;
            f.ResumeLayout(false);
            return f.ShowDialog(this) == DialogResult.OK ? box.Text : null;
        }
    }

    // Info HP udah nunjukin HP-nya nyambung, jadi gak perlu diawali tulisan lagi.
    string StatusLine()
    {
        if (info != "") return info.TrimStart(' ', '\u2022');
        return display != null ? "Desktop aktif" : "HP tersambung";
    }

    static string Hottest(string sensors, int type)
    {
        var hottest = 0.0;
        foreach (Match m in Regex.Matches(sensors, @"Temperature\{mValue=([\d.]+), mType=" + type + ","))
            hottest = Math.Max(hottest, double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
        return hottest > 0 && hottest < 150 ? Math.Round(hottest) + "\u00B0C" : "gak kebaca";
    }


    void InstallHelper(string dev)
    {
        var apk = Path.Combine(Path.GetTempPath(), "mirrorhp-desk.apk");
        using (var from = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("desk.apk"))
        using (var to = File.Create(apk))
            from.CopyTo(to);
        var result = Run(adb, dev + " install -r \"" + apk + "\"");
        if (!result.Contains("Success")) throw new Exception("Gagal pasang Mirror Desktop: " + result.Trim());
    }

    async void FetchIcons()
    {
        try
        {
            var dev = "-s " + NeedDevice();
            status.Text = "Ngambil ikon asli... (cek HP kalau ada pop-up izin pasang)";
            await Task.Run(() =>
            {
                InstallHelper(dev);
                var result = Run(adb, dev + " shell am broadcast --include-stopped-packages -n com.mirrorhp.desk/.Icons");
                if (!result.Contains("ikon=")) throw new Exception("HP gak ngasih ikon: " + result.Trim());
                var folder = Local("MirrorHP-icons");
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                result = Run(adb, dev + " pull " + PhoneFiles + "/icons \"" + folder + "\"");
                if (!Directory.Exists(folder)) throw new Exception("Gagal nyalin ikon: " + result.Trim());
            });
            LoadIcons();
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    void LoadIcons()
    {
        var folder = Local("MirrorHP-icons");
        if (!Directory.Exists(folder)) return;
        foreach (var file in Directory.GetFiles(folder, "*.png", SearchOption.AllDirectories))
            try { grid.Icons[Path.GetFileNameWithoutExtension(file)] = new Bitmap(new MemoryStream(File.ReadAllBytes(file))); }
            catch (ArgumentException) { } // file rusak, pakai huruf aja
        grid.Invalidate();
    }

    void LoadExtras()
    {
        if (File.Exists(Local("MirrorHP-fav.txt"))) foreach (var line in File.ReadAllLines(Local("MirrorHP-fav.txt"))) grid.Favorites.Add(line);
        if (File.Exists(Local("MirrorHP-window.txt")))
            foreach (var line in File.ReadAllLines(Local("MirrorHP-window.txt")))
            {
                var m = Regex.Match(line, @"^([\w.]+)=(50|70|90|100)$");
                if (m.Success) sizes[m.Groups[1].Value] = int.Parse(m.Groups[2].Value);
            }
        LoadIcons();
    }

    void ToggleFavorite(App a, Form dialog)
    {
        if (!grid.Favorites.Remove(a.Pkg)) grid.Favorites.Add(a.Pkg);
        File.WriteAllLines(Local("MirrorHP-fav.txt"), grid.Favorites.ToArray());
        dialog.Close();
        Draw();
    }

    void SetSize(App a, int percent)
    {
        if (percent == 0) sizes.Remove(a.Pkg); else sizes[a.Pkg] = percent;
        File.WriteAllLines(Local("MirrorHP-window.txt"), sizes.Select(x => x.Key + "=" + x.Value).ToArray());
    }

    // Atur jendela app yang baru dibuka. Cuma jalan kalau HP-nya dukung jendela bebas.
    void ResizeWindow(string dev, string id, string package, int percent)
    {
        if (!dev.StartsWith("-s ")) dev = "-s " + dev;
        System.Threading.Thread.Sleep(1500);
        var task = Regex.Match(Run(adb, dev + " shell am stack list"), @"taskId=(\d+): " + Regex.Escape(package) + "/");
        var screen = Regex.Match(res.Invoke((Func<string>)(() => res.Text)).ToString().ToLower(), @"^(\d+)x(\d+)$");
        if (!task.Success || !screen.Success) { Log("Jendela " + package + " gak bisa diatur di HP ini"); return; }
        int w = int.Parse(screen.Groups[1].Value), h = int.Parse(screen.Groups[2].Value);
        // Sisain tempat buat taskbar (52dp) biar gak ketutupan.
        int density;
        if (!int.TryParse((string)dpi.Invoke((Func<string>)(() => dpi.Text)), out density)) density = 200;
        h -= 52 * density / 160;
        int ww = w * percent / 100, wh = h * percent / 100, x = (w - ww) / 2, y = (h - wh) / 2;
        Run(adb, dev + " shell am task resizeable " + task.Groups[1].Value + " 2");
        Log("Ngatur jendela " + package + " (task " + task.Groups[1].Value + ")");
        Log(Run(adb, dev + " shell am task resize " + task.Groups[1].Value + " " + x + " " + y + " " + (x + ww) + " " + (y + wh)).Trim());
    }

    // ---- tema ----
    static readonly string[] AccentNames = { "Ungu", "Biru", "Hijau", "Merah", "Oranye", "Pink" };
    static readonly Color[] AccentColors = { Color.FromArgb(139, 92, 246), Color.FromArgb(14, 116, 220), Color.FromArgb(5, 150, 105), Color.FromArgb(220, 38, 60), Color.FromArgb(234, 108, 10), Color.FromArgb(219, 39, 119) };

    static int Accent() { return Ui.Violet.ToArgb(); }

    void SetAccent(string name, bool save)
    {
        var i = Array.IndexOf(AccentNames, name);
        if (i < 0) return;
        var old = Ui.Violet;
        Ui.Violet = AccentColors[i];
        Recolor(this, old);
        if (save) File.WriteAllText(Local("MirrorHP-accent.txt"), name);
        Invalidate(true);
    }

    void Recolor(Control parent, Color old)
    {
        foreach (Control c in parent.Controls)
        {
            if (c is Label && c.ForeColor == old) c.ForeColor = Ui.Violet;
            var b = c as RButton;
            if (b != null && b.A == old) { b.A = Ui.Violet; b.B = Ui.Light(Ui.Violet, 45); }
            Recolor(c, old);
        }
    }

    void Theme()
    {
        using (var f = new Form { Text = "Tema", FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(300, 190), BackColor = Ui.Side, ForeColor = Color.White, Font = Font })
        {
            f.SuspendLayout();
            f.AutoScaleDimensions = new SizeF(96, 96); f.AutoScaleMode = AutoScaleMode.Dpi;
            var l = Caption("Warna"); l.Location = new Point(14, 12);
            var color = new ComboBox { Location = new Point(16, 36), Width = 268, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Ui.Field, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            color.Items.AddRange(AccentNames);
            color.SelectedIndex = Math.Max(0, Array.IndexOf(AccentColors, Ui.Violet));
            color.SelectedIndexChanged += (s, e) => SetAccent((string)color.SelectedItem, true);
            var pick = Btn("Pilih wallpaper DeX", Ui.Field, Ui.Field, 268, 34, () =>
            {
                using (var open = new OpenFileDialog { Filter = "Gambar|*.jpg;*.jpeg;*.png" })
                    if (open.ShowDialog(f) == DialogResult.OK) File.Copy(open.FileName, WallpaperFile, true);
            });
            pick.Location = new Point(16, 76);
            var clear = Btn("Hapus wallpaper", Ui.Field, Ui.Field, 268, 34, () => File.Delete(WallpaperFile));
            clear.Location = new Point(16, 116);
            var note = Caption("Berlaku pas Mulai Desktop lagi."); note.Location = new Point(14, 160);
            f.Controls.AddRange(new Control[] { l, color, pick, clear, note });
            f.ResumeLayout(false);
            f.ShowDialog(this);
        }
    }

    // ---- simpan pengaturan ----
    void SaveSettings()
    {
        var lines = new List<string> { "br=" + br.Text, "fps=" + fps.Text, "ms=" + ms.Text, "res=" + res.Text, "dpi=" + dpi.Text,
            "kb=" + kb.SelectedIndex, "mouse=" + mouse.SelectedIndex, "audio=" + audio.SelectedIndex, "look=" + look.SelectedIndex,
            "off=" + off.Checked, "keys=" + keys.Checked, "own=" + own.Checked, "sys=" + sys.Checked };
        try { File.WriteAllLines(Local("MirrorHP-settings.txt"), lines.ToArray()); }
        catch (IOException ex) { Log("Pengaturan gagal disimpan: " + ex.Message); }
    }

    void LoadSettings()
    {
        if (!File.Exists(Local("MirrorHP-settings.txt"))) return;
        var saved = new Dictionary<string, string>();
        foreach (var line in File.ReadAllLines(Local("MirrorHP-settings.txt")))
        {
            var i = line.IndexOf('=');
            if (i > 0) saved[line.Substring(0, i)] = line.Substring(i + 1);
        }
        Action<string, Control> text = (key, c) => { string v; if (saved.TryGetValue(key, out v)) c.Text = v; };
        Action<string, ComboBox> choice = (key, c) => { string v; int n; if (saved.TryGetValue(key, out v) && int.TryParse(v, out n) && n >= 0 && n < c.Items.Count) c.SelectedIndex = n; };
        Action<string, CheckBox> check = (key, c) => { string v; bool on; if (saved.TryGetValue(key, out v) && bool.TryParse(v, out on)) c.Checked = on; };
        text("br", br); text("fps", fps); text("ms", ms); text("res", res); text("dpi", dpi);
        choice("kb", kb); choice("mouse", mouse); choice("audio", audio); choice("look", look);
        check("off", off); check("keys", keys); check("own", own); check("sys", sys);
    }

    // Ukuran jendela app di desktop dalam persen, 100 = full layar.
    int Percent(string package)
    {
        int saved;
        return sizes.TryGetValue(package, out saved) ? saved : floating ? 70 : 100;
    }

    // ---- resolusi per app ----
    // Disimpan di luar folder scrcpy supaya gak kehapus waktu download ulang.
    static string CustomFile { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MirrorHP-apps.txt"); } }

    void LoadCustom()
    {
        try
        {
            foreach (var line in File.ReadAllLines(CustomFile))
            {
                var m = Regex.Match(line, @"^([\w.]+)=(\d+x\d+/\d+)$");
                if (m.Success) custom[m.Groups[1].Value] = m.Groups[2].Value;
            }
        }
        catch (IOException) { } // belum pernah nyimpen
    }

    static string Spec(string resolution, string density)
    {
        var wh = resolution.ToLower().Split(new[] { 'x' });
        if (wh.Length != 2) throw new Exception("Format resolusi: LEBARxTINGGI, contoh 1600x900");
        return Number(wh[0], 240, 7680, "Lebar") + "x" + Number(wh[1], 240, 7680, "Tinggi") + "/" + Number(density, 72, 640, "DPI");
    }

    void Configure(App a)
    {
        string saved;
        var has = custom.TryGetValue(a.Pkg, out saved);
        var part = (has ? saved : res.Text + "/" + dpi.Text).Split(new[] { '/' });
        using (var f = new Form { Text = a.Name, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(330, 268), BackColor = Ui.Side, ForeColor = Color.White, Font = Font })
        {
            f.SuspendLayout();
            f.AutoScaleDimensions = new SizeF(96, 96); f.AutoScaleMode = AutoScaleMode.Dpi;
            var size = new ComboBox { Location = new Point(16, 36), Width = 180, BackColor = Ui.Field, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            size.Items.AddRange(new object[] { "1280x720", "1364x768", "1920x1080", "2560x1440", "1080x1920", "720x1280" });
            size.Text = part[0];
            var density = new TextBox { Location = new Point(214, 36), Width = 100, Text = part.Length > 1 ? part[1] : "200", BackColor = Ui.Field, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
            var save = Btn("Simpan", Ui.Violet, Ui.Blue, 140, 36, () => Store(a, Spec(size.Text, density.Text), f));
            save.Location = new Point(16, 82);
            var reset = Btn("Pakai default", Ui.Field, Ui.Field, 144, 36, () => Store(a, null, f));
            reset.Location = new Point(170, 82);
            var note = Caption("App ini bakal dibuka di jendelanya sendiri."); note.Location = new Point(14, 134);
            var l1 = Caption("Resolusi"); l1.Location = new Point(14, 12);
            var l2 = Caption("DPI"); l2.Location = new Point(212, 12);
            var favorite = Btn(grid.Favorites.Contains(a.Pkg) ? "\u2605 Hapus favorit" : "\u2606 Jadikan favorit", Ui.Field, Ui.Field, 298, 32, () => ToggleFavorite(a, f));
            favorite.Location = new Point(16, 164);
            var l3 = Caption("Ukuran jendela di desktop DeX"); l3.Location = new Point(14, 206);
            var window = new ComboBox { Location = new Point(16, 228), Width = 298, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Ui.Field, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            window.Items.AddRange(new object[] { "Ikut mode desktop", "Full layar", "Jendela 50%", "Jendela 70%", "Jendela 90%" });
            var choices = new List<int> { 0, 100, 50, 70, 90 };
            int current;
            window.SelectedIndex = sizes.TryGetValue(a.Pkg, out current) ? Math.Max(0, choices.IndexOf(current)) : 0;
            window.SelectedIndexChanged += (s, e) => SetSize(a, choices[window.SelectedIndex]);
            f.Controls.AddRange(new Control[] { l1, l2, size, density, save, reset, note, favorite, l3, window });
            f.ResumeLayout(false);
            f.ShowDialog(this);
        }
    }

    void Store(App a, string spec, Form dialog)
    {
        if (spec == null) custom.Remove(a.Pkg); else custom[a.Pkg] = spec;
        File.WriteAllLines(CustomFile, custom.Select(c => c.Key + "=" + c.Value).ToArray());
        grid.Invalidate();
        dialog.Close();
    }

    static int Number(string text, int min, int max, string name)
    {
        int n;
        if (!int.TryParse(text.Trim(), out n) || n < min || n > max) throw new Exception(name + " harus " + min + "-" + max);
        return n;
    }

    void Start(string mode, App app)
    {
        var dev = NeedDevice();
        SaveSettings();
        if (mode == "display" && desktop != null) throw new Exception("Desktop udah jalan.");
        var args = "-s " + dev;
        var modes = new[] { "sdk", "uhid", "disabled" };
        var sound = false;
        if (mode == "input")
        {
            // Tanpa video: laptop cuma jadi keyboard dan mouse buat HP.
            args += " --no-video --no-audio --keyboard=" + (kb.SelectedIndex == 2 ? "disabled" : "uhid") + " --mouse=" + (mouse.SelectedIndex == 2 ? "disabled" : "uhid") + " \"--window-title=Keyboard Mouse HP\"";
        }
        else
        {
            args += " --print-fps --video-bit-rate=" + Number(br.Text, 1, 200, "Bitrate") + "M --max-fps=" + Number(fps.Text, 1, 240, "FPS");
            args += " --keyboard=" + modes[kb.SelectedIndex] + " --mouse=" + modes[mouse.SelectedIndex];
            if (off.Checked) args += " --turn-screen-off --stay-awake";
            // Cukup satu jendela yang bawa suara, biar gak dobel.
            sound = audio.SelectedIndex != 1 && (audioProc == null || mode == "record");
            if (!sound) args += " --no-audio";
            else if (audio.SelectedIndex == 2) args += " --audio-source=playback --audio-dup";
        }
        if (mode == "mirror" || mode == "record")
        {
            var size = ms.Text.Trim() == "0" ? 0 : Number(ms.Text, 240, 7680, "Resolusi mirroring");
            if (size != 0) args += " --max-size=" + size;
            if (mode == "record")
            {
                // Kalau jendela lain udah bunyi, rekaman tetap bawa suara tapi gak diputar dobel.
                if (sound && audioProc != null) args += " --no-audio-playback";
                recordFile = NewFile("rekaman", "mp4");
                args += " \"--record=" + recordFile + "\" \"--window-title=MEREKAM - Mirror HP\"";
            }
            else args += " \"--window-title=Mirror HP\"";
        }
        else if (mode != "input")
        {
            string spec;
            if (app == null || !custom.TryGetValue(app.Pkg, out spec)) spec = Spec(res.Text, dpi.Text);
            args += " --new-display=" + spec;
            args += app == null ? " \"--window-title=Desktop HP\"" : " --start-app=+" + app.Pkg + " --window-title=" + app.Pkg;
        }
        if (mode == "display")
        {
            dexStarted = look.SelectedIndex < 2 && DexAllowed();
            floating = dexStarted && look.SelectedIndex == 0;
        }
        var p = new Process { StartInfo = Info(scrcpy, args), EnableRaisingEvents = true };
        var pid = 0;
        DataReceivedEventHandler read = (s, e) =>
        {
            var frames = Regex.Match(e.Data ?? "", @"INFO: (\d+) fps");
            if (frames.Success) { lock (fpsBy) fpsBy[pid] = new KeyValuePair<int, DateTime>(int.Parse(frames.Groups[1].Value), DateTime.Now); return; }
            Log(e.Data);
            var m = Regex.Match(e.Data ?? "", @"New display:.*\(id=(\d+)\)");
            if (m.Success && mode != "input") lock (windows) windows[pid] = new[] { dev, m.Groups[1].Value };
        };
        p.OutputDataReceived += read;
        p.ErrorDataReceived += read;
        p.Exited += (s, e) => { try { BeginInvoke((Action)(() => { lock (fpsBy) fpsBy.Remove(pid); procs.Remove(p); if (audioProc == p) audioProc = null; if (desktop == p) { desktop = null; display = null; StopBridge(); }
            if (recorder == p) { recorder = null; recordButton.Text = "Rekam layar"; status.Text = File.Exists(recordFile) ? "Rekaman disimpan: " + recordFile : "Rekaman gagal, cek Log"; } })); } catch (InvalidOperationException) { } };
        if (mode == "display") { desktop = p; display = null; }
        procs.Add(p);
        if (sound && audioProc == null) audioProc = p;
        try { p.Start(); }
        catch { procs.Remove(p); if (audioProc == p) audioProc = null; if (desktop == p) desktop = null; throw; }
        pid = p.Id;
        if (mode == "mirror" || mode == "record") lock (windows) windows[pid] = new[] { dev, "0" };
        if (mode == "record") { recorder = p; recordButton.Text = "Stop rekam"; }
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
    }

    void Open(App a)
    {
        try
        {
            if (desktop == null || own.Checked || custom.ContainsKey(a.Pkg)) { Start("app", a); return; }
            if (display == null) throw new Exception("Desktop belum siap, tunggu sebentar.");
            var dev = NeedDevice();
            var last = Run(adb, "-s " + dev + " shell cmd package resolve-activity --brief -a android.intent.action.MAIN -c android.intent.category.LAUNCHER " + a.Pkg)
                .Split(new[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
            if (!Regex.IsMatch(last, @"^[\w.]+/[\w.$]+$")) throw new Exception("App ini gak bisa dibuka.");
            var percent = Percent(a.Pkg);
            var windowed = percent < 100 || floating;
            var result = Run(adb, "-s " + dev + " shell am start --display " + display + (windowed ? " --windowingMode 5" : "") + " -n '" + last + "'");
            if (result.Contains("Error")) throw new Exception(result.Trim());
            if (windowed) { var id = display; Task.Run(() => { try { ResizeWindow(dev, id, a.Pkg, percent); } catch (Exception ex) { Log(ex.Message); } }); }
        }
        catch (Exception ex) { Error(ex.Message); }
    }

    void Back()
    {
        if (display == null) throw new Exception("Desktop belum jalan.");
        Run(adb, "-s " + NeedDevice() + " shell input -d " + display + " keyevent 4");
    }

    void StopAll()
    {
        StopBridge();
        if (recorder != null) try { if (recorder.CloseMainWindow()) recorder.WaitForExit(5000); } catch (InvalidOperationException) { }
        foreach (var p in procs.ToArray())
            try { p.Kill(); } catch (InvalidOperationException) { }
    }
}
