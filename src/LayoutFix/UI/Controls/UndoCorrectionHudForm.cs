using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LayoutFix.Core.Interfaces;
using LayoutFix.Infrastructure.Native;

namespace LayoutFix.UI.Controls;

/// <summary>
/// Non-activating bottom-right mini-HUD offering 1-click undo and exception learning after auto-correction.
/// </summary>
public sealed class UndoCorrectionHudForm : Form
{
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTopmost = 0x00000008;

    private readonly System.Windows.Forms.Timer _closeTimer;
    private readonly Action _onUndo;
    private readonly Action _onAddException;
    private readonly bool _isDark;

    public UndoCorrectionHudForm(
        string originalWord,
        string correctedWord,
        Action onUndo,
        Action onAddException,
        ILocalizationService? localization,
        bool isDark)
    {
        _onUndo = onUndo;
        _onAddException = onAddException;
        _isDark = isDark;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoSize = false;
        BackColor = isDark ? Color.FromArgb(32, 34, 38) : Color.FromArgb(250, 250, 252);
        ForeColor = isDark ? Color.White : Color.FromArgb(24, 24, 27);
        Size = new Size(340, 44);
        Padding = new Padding(10, 6, 10, 6);
        AccessibleName = "AutoCorrection.UndoHud";

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var preview = $"{Truncate(originalWord, 12)} → {Truncate(correctedWord, 14)}";
        var lblSummary = new Label
        {
            Text = preview,
            ForeColor = ForeColor,
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        var btnUndo = CreateActionButton(
            localization?.GetString("Hud_Undo", "Undo") ?? "Undo",
            primary: true,
            "AutoCorrection.UndoHud.Undo");
        btnUndo.Click += (_, _) =>
        {
            Close();
            _onUndo();
        };

        var btnException = CreateActionButton(
            localization?.GetString("Hud_AddException", "+ Exception") ?? "+ Exception",
            primary: false,
            "AutoCorrection.UndoHud.AddException");
        btnException.Click += (_, _) =>
        {
            Close();
            _onAddException();
        };

        layout.Controls.Add(lblSummary, 0, 0);
        layout.Controls.Add(btnUndo, 1, 0);
        layout.Controls.Add(btnException, 2, 0);
        Controls.Add(layout);

        _closeTimer = new System.Windows.Forms.Timer { Interval = 4_500 };
        _closeTimer.Tick += (_, _) => Close();

        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Right - Width - 16, area.Bottom - Height - 16);
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExNoActivate | WsExToolWindow | WsExTopmost;
            return cp;
        }
    }

    public void ShowInactive()
    {
        Show();
        _closeTimer.Start();
    }

    private Button CreateActionButton(string text, bool primary, string accessibleName)
    {
        var btn = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(56, 26),
            Height = 26,
            Margin = new Padding(6, 2, 0, 2),
            Padding = new Padding(8, 0, 8, 0),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            BackColor = primary
                ? Color.FromArgb(0, 120, 215)
                : (_isDark ? Color.FromArgb(52, 54, 60) : Color.FromArgb(228, 230, 235)),
            ForeColor = primary ? Color.White : ForeColor,
            Cursor = Cursors.Hand,
            TabStop = false,
            AccessibleName = accessibleName
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = new GraphicsPath();
        const int radius = 10;
        path.AddArc(0, 0, radius, radius, 180, 90);
        path.AddArc(Width - radius - 1, 0, radius, radius, 270, 90);
        path.AddArc(Width - radius - 1, Height - radius - 1, radius, radius, 0, 90);
        path.AddArc(0, Height - radius - 1, radius, radius, 90, 90);
        path.CloseAllFigures();
        Region = new Region(path);

        using var pen = new Pen(_isDark ? Color.FromArgb(72, 74, 80) : Color.FromArgb(200, 204, 210), 1);
        e.Graphics.DrawPath(pen, path);
    }

    private static string Truncate(string text, int maxLength)
    {
        if (string.IsNullOrEmpty(text) || text.Length <= maxLength)
            return text;
        return text[..(maxLength - 1)] + "…";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _closeTimer.Dispose();
        base.Dispose(disposing);
    }
}
