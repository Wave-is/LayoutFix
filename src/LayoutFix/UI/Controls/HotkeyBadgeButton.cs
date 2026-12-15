using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LayoutFix.UI.Controls;

/// <summary>
/// Button that renders assigned keyboard shortcuts as crisp Windows 11 key-cap badges.
/// </summary>
public sealed class HotkeyBadgeButton : Button
{
    public bool IsDarkTheme { get; set; } = true;
    private bool _hovered;

    public HotkeyBadgeButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
    }

    public static IReadOnlyList<string> SplitHotkeyTokens(string? hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey))
            return [];

        var trimmed = hotkey.Trim();
        var tokens = new List<string>();
        var start = 0;

        for (var i = 0; i < trimmed.Length; i++)
        {
            if (trimmed[i] != '+')
                continue;

            if (i > start)
            {
                var segment = trimmed[start..i].Trim();
                if (segment.Length > 0)
                    tokens.Add(segment);
                start = i + 1;
            }
            else if (i == trimmed.Length - 1)
            {
                tokens.Add("+");
                start = i + 1;
            }
        }

        if (start < trimmed.Length)
        {
            var tail = trimmed[start..].Trim();
            if (tail.Length > 0)
                tokens.Add(tail);
        }

        return tokens;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        var g = pevent.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        var surface = BackColor == Color.Transparent
            ? (Parent?.BackColor ?? (IsDarkTheme ? Color.FromArgb(35, 35, 38) : Color.FromArgb(230, 230, 230)))
            : BackColor;
        using var bgBrush = new SolidBrush(_hovered ? ControlPaint.Light(surface, 0.08f) : surface);
        g.FillRectangle(bgBrush, ClientRectangle);

        var tokens = SplitHotkeyTokens(Text);
        if (tokens.Count == 0)
        {
            var muted = IsDarkTheme ? Color.FromArgb(120, 124, 132) : Color.FromArgb(145, 150, 158);
            TextRenderer.DrawText(
                g,
                "—",
                Font,
                ClientRectangle,
                muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            return;
        }

        var badgeBg = IsDarkTheme ? Color.FromArgb(52, 55, 62) : Color.FromArgb(245, 246, 248);
        var badgeBorder = IsDarkTheme ? Color.FromArgb(84, 88, 98) : Color.FromArgb(186, 192, 200);
        var plusColor = IsDarkTheme ? Color.FromArgb(150, 155, 165) : Color.FromArgb(110, 115, 125);
        var textColor = ForeColor;

        var x = 6;
        using var badgeFont = new Font(Font.FontFamily, Math.Max(7.5F, Font.Size - 0.5F), FontStyle.Bold);
        using var fillBrush = new SolidBrush(badgeBg);
        using var borderPen = new Pen(badgeBorder, 1F);

        for (var i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            var measured = TextRenderer.MeasureText(
                g,
                token,
                badgeFont,
                Size.Empty,
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            var pillWidth = Math.Max(22, measured.Width + 10);
            var pillHeight = Math.Min(Height - 8, measured.Height + 6);
            var pillY = Math.Max(2, (Height - pillHeight) / 2);

            if (x + pillWidth > Width - 4)
                break;

            var rect = new Rectangle(x, pillY, pillWidth, pillHeight);
            using var path = CreateRoundedRect(rect, 5);
            g.FillPath(fillBrush, path);
            g.DrawPath(borderPen, path);

            TextRenderer.DrawText(
                g,
                token,
                badgeFont,
                rect,
                textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

            x += pillWidth + 3;

            if (i < tokens.Count - 1 && x + 12 < Width - 4)
            {
                var plusRect = new Rectangle(x, 0, 10, Height);
                TextRenderer.DrawText(
                    g,
                    "+",
                    Font,
                    plusRect,
                    plusColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                x += 12;
            }
        }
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
}
