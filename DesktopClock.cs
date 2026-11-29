using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        bool created;
        using (var mutex = new System.Threading.Mutex(true, "Local\\DesktopClockWidget", out created))
        {
            if (!created)
            {
                return;
            }

            try
            {
                SetProcessDPIAware();
            }
            catch
            {
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ClockForm());
        }
    }

    [DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();
}

internal sealed class ClockForm : Form
{
    private const int WmNcLButtonDown = 0xA1;
    private const int HtCaption = 0x2;
    private const int CsDropShadow = 0x00020000;
    private const string CityChina = "\u5317\u4eac";
    private const string CityUs = "\u7ebd\u7ea6"; // 纽约

    private static readonly Color ColorBg = Color.FromArgb(0, 0, 0);
    private static readonly Color ColorTime = Color.FromArgb(204, 255, 0);
    private static readonly Color ColorLabel = Color.FromArgb(118, 128, 48);

    private readonly TimeZoneInfo _tzChina;
    private readonly TimeZoneInfo _tzUs;
    private readonly Timer _timer;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _itemToggle;
    private readonly ToolStripMenuItem _itemTopMost;
    private readonly string _configPath;
    private readonly StringFormat _typo;

    private float _scale = 1f;
    private Font _labelFont;
    private Font _timeFont;
    private int _padX;
    private int _padY;
    private int _colGap;
    private int _labelTimeGap;
    private int _timeLineOffset;
    private int _colWidth;
    private int _labelHeight;
    private int _timeLineHeight;
    private Icon _trayIcon;

    public ClockForm()
    {
        _tzChina = TimeZoneInfo.FindSystemTimeZoneById("China Standard Time");
        _tzUs = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        _configPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DesktopClock",
            "position.txt");

        _typo = (StringFormat)StringFormat.GenericTypographic.Clone();
        _typo.Alignment = StringAlignment.Near;
        _typo.LineAlignment = StringAlignment.Near;
        _typo.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoClip | StringFormatFlags.FitBlackBox;

        Text = "\u684c\u9762\u65f6\u949f";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = ColorBg;
        Opacity = 1.0;
        TopMost = false;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        UpdateStyles();

        _menu = new ContextMenuStrip();
        _itemToggle = new ToolStripMenuItem("\u9690\u85cf\u65f6\u949f", null, OnToggleVisible);
        _itemTopMost = new ToolStripMenuItem("\u7a97\u53e3\u7f6e\u9876", null, OnToggleTopMost);
        ToolStripMenuItem itemExit = new ToolStripMenuItem("\u9000\u51fa", null, OnExit);
        _menu.Items.Add(_itemToggle);
        _menu.Items.Add(_itemTopMost);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(itemExit);

        _trayIcon = CreateTrayIcon();
        _tray = new NotifyIcon();
        _tray.Icon = _trayIcon;
        _tray.Visible = true;
        _tray.Text = "\u684c\u9762\u65f6\u949f";
        _tray.ContextMenuStrip = _menu;
        _tray.DoubleClick += OnToggleVisible;

        ContextMenuStrip = _menu;

        _timer = new Timer();
        _timer.Interval = 1000;
        _timer.Tick += OnTick;
        _timer.Start();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ClassStyle |= CsDropShadow;
            return cp;
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);

        using (Graphics g = CreateGraphics())
        {
            _scale = g.DpiX / 96f;
            if (_scale < 1f)
            {
                _scale = 1f;
            }
        }

        _labelFont = new Font("Microsoft YaHei UI", 7.5f * _scale, FontStyle.Regular, GraphicsUnit.Point);
        _timeFont = CreateTimeFont(22f * _scale);

        RecalcLayout();
        RestorePosition();
        _itemTopMost.Checked = TopMost;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState != FormWindowState.Minimized && Width > 0 && Height > 0)
        {
            ApplyRoundRegion();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);

        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(ColorBg);

        DateTime utc = DateTime.UtcNow;
        DateTime china = TimeZoneInfo.ConvertTimeFromUtc(utc, _tzChina);
        DateTime us = TimeZoneInfo.ConvertTimeFromUtc(utc, _tzUs);

        int leftX = _padX;
        int rightX = _padX + _colWidth + _colGap;
        int labelY = _padY;
        int hourY = _padY + _labelHeight + _labelTimeGap;
        int minuteY = hourY + _timeLineOffset;

        using (SolidBrush labelBrush = new SolidBrush(ColorLabel))
        using (SolidBrush timeBrush = new SolidBrush(ColorTime))
        {
            g.DrawString(CityChina, _labelFont, labelBrush, leftX, labelY, _typo);
            g.DrawString(CityUs, _labelFont, labelBrush, rightX, labelY, _typo);

            g.DrawString(china.ToString("HH"), _timeFont, timeBrush, leftX, hourY, _typo);
            g.DrawString(china.ToString("mm"), _timeFont, timeBrush, leftX, minuteY, _typo);
            g.DrawString(us.ToString("HH"), _timeFont, timeBrush, rightX, hourY, _typo);
            g.DrawString(us.ToString("mm"), _timeFont, timeBrush, rightX, minuteY, _typo);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            ReleaseCapture();
            SendMessage(Handle, WmNcLButtonDown, HtCaption, 0);
            SavePosition();
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SavePosition();
        if (_tray != null)
        {
            _tray.Visible = false;
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_timer != null)
            {
                _timer.Stop();
                _timer.Dispose();
            }
            if (_tray != null)
            {
                _tray.Visible = false;
                _tray.Dispose();
            }
            if (_menu != null)
            {
                _menu.Dispose();
            }
            if (_labelFont != null)
            {
                _labelFont.Dispose();
            }
            if (_timeFont != null)
            {
                _timeFont.Dispose();
            }
            if (_trayIcon != null)
            {
                _trayIcon.Dispose();
            }
            if (_typo != null)
            {
                _typo.Dispose();
            }
        }
        base.Dispose(disposing);
    }

    private Font CreateTimeFont(float sizePt)
    {
        string[] families = new string[] { "Segoe UI Black", "Segoe UI", "Arial Black", "Arial" };
        FontStyle[] styles = new FontStyle[] { FontStyle.Bold, FontStyle.Regular };
        for (int i = 0; i < families.Length; i++)
        {
            try
            {
                using (FontFamily family = new FontFamily(families[i]))
                {
                    for (int j = 0; j < styles.Length; j++)
                    {
                        if (family.IsStyleAvailable(styles[j]))
                        {
                            return new Font(family, sizePt, styles[j], GraphicsUnit.Point);
                        }
                    }
                }
            }
            catch
            {
            }
        }
        return new Font("Segoe UI", sizePt, FontStyle.Bold, GraphicsUnit.Point);
    }

    private void RecalcLayout()
    {
        _padX = (int)Math.Round(12 * _scale);
        _padY = (int)Math.Round(9 * _scale);
        _colGap = (int)Math.Round(14 * _scale);
        _labelTimeGap = (int)Math.Round(1 * _scale);

        using (Bitmap bmp = new Bitmap(1, 1))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            SizeF labelChina = g.MeasureString(CityChina, _labelFont, int.MaxValue, _typo);
            SizeF labelUs = g.MeasureString(CityUs, _labelFont, int.MaxValue, _typo);
            SizeF digits = g.MeasureString("00", _timeFont, int.MaxValue, _typo);

            _labelHeight = (int)Math.Ceiling(Math.Max(labelChina.Height, labelUs.Height));
            _timeLineHeight = (int)Math.Ceiling(digits.Height);
            _timeLineOffset = (int)Math.Round(digits.Height * 0.78);
            _colWidth = (int)Math.Ceiling(Math.Max(digits.Width, Math.Max(labelChina.Width, labelUs.Width)));
        }

        int width = _padX + _colWidth + _colGap + _colWidth + _padX;
        int height = _padY + _labelHeight + _labelTimeGap + _timeLineOffset + _timeLineHeight + _padY;
        ClientSize = new Size(width, height);
        ApplyRoundRegion();
    }

    private void OnTick(object sender, EventArgs e)
    {
        Invalidate();
    }

    private void OnToggleVisible(object sender, EventArgs e)
    {
        if (Visible)
        {
            Hide();
            _itemToggle.Text = "\u663e\u793a\u65f6\u949f";
        }
        else
        {
            Show();
            WindowState = FormWindowState.Normal;
            _itemToggle.Text = "\u9690\u85cf\u65f6\u949f";
        }
    }

    private void OnToggleTopMost(object sender, EventArgs e)
    {
        TopMost = !TopMost;
        _itemTopMost.Checked = TopMost;
        SavePosition();
    }

    private void OnExit(object sender, EventArgs e)
    {
        SavePosition();
        if (_tray != null)
        {
            _tray.Visible = false;
        }
        Application.Exit();
    }

    private void ApplyRoundRegion()
    {
        int r = (int)Math.Round(16 * _scale);
        IntPtr hRgn = CreateRoundRectRgn(0, 0, Width + 1, Height + 1, r, r);
        if (hRgn != IntPtr.Zero)
        {
            Region old = Region;
            Region = Region.FromHrgn(hRgn);
            DeleteObject(hRgn);
            if (old != null)
            {
                old.Dispose();
            }
        }
    }

    private void RestorePosition()
    {
        bool restored = false;
        if (File.Exists(_configPath))
        {
            try
            {
                string[] lines = File.ReadAllLines(_configPath);
                int x = Left;
                int y = Top;
                bool topMost = false;
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                    {
                        continue;
                    }
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();
                    if (key == "X")
                    {
                        x = int.Parse(val);
                    }
                    else if (key == "Y")
                    {
                        y = int.Parse(val);
                    }
                    else if (key == "TopMost")
                    {
                        topMost = (val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase));
                    }
                }

                Rectangle bounds = new Rectangle(x, y, Width, Height);
                if (IsOnAnyScreen(bounds))
                {
                    Location = ClampToScreen(new Point(x, y));
                    restored = true;
                }
                TopMost = topMost;
            }
            catch
            {
            }
        }

        if (!restored)
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = wa.Right - Width - (int)(24 * _scale);
            int y = wa.Top + (int)(24 * _scale);
            Location = new Point(x, y);
        }
    }

    private Point ClampToScreen(Point location)
    {
        Rectangle wa = Screen.FromPoint(location).WorkingArea;
        int x = location.X;
        int y = location.Y;
        if (x + Width > wa.Right)
        {
            x = wa.Right - Width;
        }
        if (y + Height > wa.Bottom)
        {
            y = wa.Bottom - Height;
        }
        if (x < wa.Left)
        {
            x = wa.Left;
        }
        if (y < wa.Top)
        {
            y = wa.Top;
        }
        return new Point(x, y);
    }

    private void SavePosition()
    {
        try
        {
            string dir = Path.GetDirectoryName(_configPath);
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(_configPath, string.Format("X={0}\r\nY={1}\r\nTopMost={2}\r\n", Left, Top, TopMost ? "1" : "0"));
        }
        catch
        {
        }
    }

    private static bool IsOnAnyScreen(Rectangle bounds)
    {
        Screen[] screens = Screen.AllScreens;
        for (int i = 0; i < screens.Length; i++)
        {
            if (screens[i].WorkingArea.IntersectsWith(bounds))
            {
                return true;
            }
        }
        return false;
    }

    private static Icon CreateTrayIcon()
    {
        Bitmap bmp = new Bitmap(16, 16);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using (SolidBrush face = new SolidBrush(Color.Black))
            using (SolidBrush volt = new SolidBrush(Color.FromArgb(204, 255, 0)))
            {
                g.FillEllipse(face, 1, 1, 14, 14);
                g.FillRectangle(volt, 7, 3, 2, 6);
                g.FillRectangle(volt, 7, 8, 5, 2);
            }
        }
        IntPtr hIcon = bmp.GetHicon();
        Icon icon = Icon.FromHandle(hIcon);
        Icon clone = (Icon)icon.Clone();
        DestroyIcon(hIcon);
        bmp.Dispose();
        return clone;
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern int SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
