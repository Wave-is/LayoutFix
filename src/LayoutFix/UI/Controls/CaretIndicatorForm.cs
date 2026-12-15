using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using LayoutFix.Infrastructure.Native;

namespace LayoutFix.UI.Controls;

/// <summary>
/// Non-activating, click-through floating language pill positioned near the active text caret.
/// </summary>
public sealed class CaretIndicatorForm : Form
{
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTopmost = 0x00000008;
    private const int WsExNoActivate = 0x08000000;

    private readonly System.Windows.Forms.Timer _hideTimer;
    private string _code = "EN";
    private bool _isDark = true;

    public CaretIndicatorForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Size = new Size(44, 24);
        DoubleBuffered = true;
        TopMost = true;

        _hideTimer = new System.Windows.Forms.Timer { Interval = 950 };
        _hideTimer.Tick += (_, _) =>
        {
            _hideTimer.Stop();
            Hide();
        };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExNoActivate | WsExToolWindow | WsExTopmost | WsExTransparent;
            return cp;
        }
    }

    public void ShowLanguage(string? layoutCode, string appTheme)
    {
        if (IsDisposed)
            return;

        var code = NormalizeDisplayCode(layoutCode);
        if (code.Length == 0)
            return;

        _code = code;
        _isDark = ThemeManager.IsDarkTheme(appTheme);

        var location = ResolveIndicatorLocation();
        Location = location;
        Invalidate();

        _hideTimer.Stop();
        if (!Visible)
            Show();
        Invalidate();
        _hideTimer.Start();
    }

    internal static string NormalizeDisplayCode(string? layoutCode)
    {
        if (string.IsNullOrWhiteSpace(layoutCode))
            return string.Empty;

        var trimmed = layoutCode.Trim();
        var atIndex = trimmed.IndexOf('@');
        if (atIndex >= 0)
            trimmed = trimmed[..atIndex];

        var separatorIndex = trimmed.IndexOfAny(['-', '_']);
        if (separatorIndex > 0)
            trimmed = trimmed[..separatorIndex];

        if (trimmed.Length > 2)
            trimmed = trimmed[..2];

        return trimmed.ToUpperInvariant();
    }

    private Point ResolveIndicatorLocation()
    {
        Point anchor;
        if (TryGetCaretScreenPoint(out var caretPoint))
        {
            anchor = new Point(caretPoint.X + 8, caretPoint.Y - Height - 6);
        }
        else
        {
            var cursor = Cursor.Position;
            anchor = new Point(cursor.X + 14, cursor.Y - Height - 10);
        }

        var workArea = Screen.FromPoint(anchor).WorkingArea;
        var x = Math.Clamp(anchor.X, workArea.Left + 4, workArea.Right - Width - 4);
        var y = anchor.Y < workArea.Top + 4
            ? Math.Min(workArea.Bottom - Height - 4, anchor.Y + Height + 28)
            : Math.Min(anchor.Y, workArea.Bottom - Height - 4);
        return new Point(x, y);
    }

    private static bool TryGetCaretScreenPoint(out Point screenPoint)
    {
        screenPoint = default;
        var foreground = Win32.GetForegroundWindow();
        if (foreground == IntPtr.Zero)
            return false;

        var threadId = Win32.GetWindowThreadProcessId(foreground, out _);
        if (threadId == 0)
            return false;

        var info = new Win32.GUITHREADINFO { cbSize = Marshal.SizeOf<Win32.GUITHREADINFO>() };
        if (!Win32.GetGUIThreadInfo(threadId, ref info) || info.hwndCaret == IntPtr.Zero)
            return false;

        if (info.rcCaret.Bottom <= info.rcCaret.Top && info.rcCaret.Right <= info.rcCaret.Left)
            return false;

        var pt = new Win32.POINT { X = info.rcCaret.Right, Y = info.rcCaret.Top };
        if (!Win32.ClientToScreen(info.hwndCaret, ref pt))
            return false;

        screenPoint = new Point(pt.X, pt.Y);
        return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var bg = _isDark ? Color.FromArgb(32, 34, 38) : Color.FromArgb(248, 249, 250);
        var border = Color.FromArgb(0, 120, 215);
        var fg = _isDark ? Color.White : Color.FromArgb(24, 24, 27);

        var rect = new Rectangle(0, 0, Width - 1, Height - 1);
        using var path = CreateRoundedRect(rect, 8);
        using var fill = new SolidBrush(bg);
        using var pen = new Pen(border, 1.5F);
        g.FillPath(fill, path);
        g.DrawPath(pen, path);

        Region = new Region(path);

        using var font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        TextRenderer.DrawText(
            g,
            _code,
            font,
            new Rectangle(0, 0, Width, Height),
            fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        var diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _hideTimer.Dispose();
        base.Dispose(disposing);
    }
}
