using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using LayoutFix.Core.Interfaces;
using LayoutFix.Core.Models;
using LayoutFix.Infrastructure.Native;

namespace LayoutFix.UI;

/// <summary>
/// Floating Windows 11 command palette giving 1-keystroke access to manual LayoutFix tools.
/// </summary>
public sealed class QuickActionPaletteForm : Form
{
    private readonly ISettingsService _settings;
    private readonly ILocalizationService _loc;
    private readonly List<PaletteEntry> _allEntries = [];
    private readonly List<PaletteEntry> _filteredEntries = [];
    private readonly TextBox _txtSearch;
    private readonly ListBox _lstActions;
    private IntPtr _previousForegroundWindow;
    private Action<HotkeyAction>? _onActionSelected;
    private bool _isDark = true;
    private bool _actionInvoked;

    private Color _bgColor;
    private Color _surfaceColor;
    private Color _borderColor;
    private Color _textColor;
    private Color _mutedColor;
    private readonly Color _accentColor = Color.FromArgb(0, 120, 215);

    private sealed record PaletteEntry(int Number, HotkeyAction Action, string Title, string HotkeyHint);

    public QuickActionPaletteForm(
        ISettingsService settings,
        ILocalizationService loc)
    {
        _settings = settings;
        _loc = loc;

        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Width = 390;
        Height = 368;
        Padding = new Padding(12);
        KeyPreview = true;
        AccessibleName = "QuickActionPalette";

        _txtSearch = new TextBox
        {
            Dock = DockStyle.Top,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 11F),
            AccessibleName = "QuickActionPalette.Search"
        };
        _txtSearch.TextChanged += (_, _) => ApplyFilter(_txtSearch.Text);
        _txtSearch.KeyDown += HandleNavigationKeyDown;

        _lstActions = new ListBox
        {
            Dock = DockStyle.Fill,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 36,
            BorderStyle = BorderStyle.None,
            IntegralHeight = false,
            AccessibleName = "QuickActionPalette.List"
        };
        _lstActions.DrawItem += DrawPaletteItem;
        _lstActions.MouseMove += (_, e) =>
        {
            var hovered = _lstActions.IndexFromPoint(e.Location);
            if (hovered >= 0 && hovered < _lstActions.Items.Count && _lstActions.SelectedIndex != hovered)
                _lstActions.SelectedIndex = hovered;
        };
        _lstActions.MouseClick += (_, e) =>
        {
            var index = _lstActions.IndexFromPoint(e.Location);
            if (index >= 0 && index < _filteredEntries.Count)
                CommitSelection(_filteredEntries[index].Action);
        };
        _lstActions.KeyDown += HandleNavigationKeyDown;

        var spacer = new Panel { Dock = DockStyle.Top, Height = 8, BackColor = Color.Transparent };
        Controls.Add(_lstActions);
        Controls.Add(spacer);
        Controls.Add(_txtSearch);

        Deactivate += (_, _) =>
        {
            if (!_actionInvoked && Visible)
                Hide();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeManager.ApplyWindows11Chrome(this, _isDark);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(_borderColor, 1);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    public void ShowForSelection(IntPtr previousForeground, Action<HotkeyAction> onActionSelected)
    {
        _previousForegroundWindow = previousForeground;
        _onActionSelected = onActionSelected;
        _actionInvoked = false;

        ApplyThemePalette();
        RebuildEntries();
        _txtSearch.Text = string.Empty;
        ApplyFilter(string.Empty);

        PositionNearCaretOrCursor();

        if (!Visible)
            Show();
        Activate();
        _txtSearch.Focus();
        _txtSearch.SelectAll();
    }

    private void PositionNearCaretOrCursor()
    {
        var anchor = Cursor.Position;
        var foreground = _previousForegroundWindow != IntPtr.Zero
            ? _previousForegroundWindow
            : Win32.GetForegroundWindow();
        if (foreground != IntPtr.Zero)
        {
            var threadId = Win32.GetWindowThreadProcessId(foreground, out _);
            var gui = new Win32.GUITHREADINFO
            {
                cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.GUITHREADINFO>()
            };
            if (Win32.GetGUIThreadInfo(threadId, ref gui) && gui.hwndCaret != IntPtr.Zero)
            {
                var pt = new Win32.POINT { X = gui.rcCaret.Left, Y = gui.rcCaret.Bottom + 6 };
                if (Win32.ClientToScreen(gui.hwndCaret, ref pt))
                    anchor = new Point(pt.X, pt.Y);
            }
        }

        var workArea = Screen.FromPoint(anchor).WorkingArea;
        var x = Math.Clamp(anchor.X, workArea.Left + 8, workArea.Right - Width - 8);
        var y = anchor.Y + Height + 10 <= workArea.Bottom
            ? anchor.Y + 6
            : Math.Clamp(anchor.Y - Height - 28, workArea.Top + 8, workArea.Bottom - Height - 8);
        Location = new Point(x, y);
    }

    private void ApplyThemePalette()
    {
        _isDark = ThemeManager.IsDarkTheme(_settings.Current.AppTheme);
        _bgColor = _isDark ? Color.FromArgb(26, 28, 32) : Color.FromArgb(247, 248, 250);
        _surfaceColor = _isDark ? Color.FromArgb(38, 41, 47) : Color.White;
        _borderColor = _isDark ? Color.FromArgb(62, 66, 74) : Color.FromArgb(212, 216, 222);
        _textColor = _isDark ? Color.White : Color.FromArgb(24, 24, 27);
        _mutedColor = _isDark ? Color.FromArgb(156, 163, 175) : Color.FromArgb(100, 116, 139);

        BackColor = _bgColor;
        ForeColor = _textColor;
        _txtSearch.BackColor = _surfaceColor;
        _txtSearch.ForeColor = _textColor;
        _txtSearch.PlaceholderText = _loc.GetString("Palette_SearchPlaceholder", "Type action or press 1–8…");
        _lstActions.BackColor = _bgColor;
        _lstActions.ForeColor = _textColor;
        if (IsHandleCreated)
            ThemeManager.ApplyWindows11Chrome(this, _isDark);
    }

    private void RebuildEntries()
    {
        _allEntries.Clear();
        _allEntries.AddRange([
            CreateEntry(1, HotkeyAction.FixLayout, _loc.GetString("Palette_FixLayout", "Fix keyboard layout")),
            CreateEntry(2, HotkeyAction.ChangeCase, _loc.GetString("Palette_ChangeCase", "Change text case")),
            CreateEntry(3, HotkeyAction.Transliterate, _loc.GetString("Palette_Transliterate", "Transliterate text")),
            CreateEntry(4, HotkeyAction.NumberToText, _loc.GetString("Palette_NumberToText", "Convert number to words")),
            CreateEntry(5, HotkeyAction.PastePlain, _loc.GetString("Palette_PastePlain", "Paste as plain text")),
            CreateEntry(6, HotkeyAction.Translate1, _loc.GetString("Palette_Translate", "Translate selected text")),
            CreateEntry(7, HotkeyAction.OpenTranslator, _loc.GetString("Palette_OpenTranslator", "Open Translator window")),
            CreateEntry(8, HotkeyAction.Proofread, _loc.GetString("Palette_Proofread", "Proofread & fix grammar"))
        ]);
    }

    private PaletteEntry CreateEntry(int number, HotkeyAction action, string title)
    {
        var actionName = action.ToString();
        var hint = _settings.Current.HotkeyConfigs?
            .FirstOrDefault(c => c.Enabled &&
                                 string.Equals(c.Action, actionName, StringComparison.OrdinalIgnoreCase) &&
                                 !string.IsNullOrWhiteSpace(c.Hotkey))
            ?.Hotkey ?? string.Empty;
        return new PaletteEntry(number, action, title, hint);
    }

    private void ApplyFilter(string query)
    {
        var trimmed = (query ?? string.Empty).Trim();
        _filteredEntries.Clear();
        _filteredEntries.AddRange(string.IsNullOrEmpty(trimmed)
            ? _allEntries
            : _allEntries.Where(entry =>
                entry.Title.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ||
                entry.Action.ToString().Contains(trimmed, StringComparison.OrdinalIgnoreCase)));

        _lstActions.BeginUpdate();
        _lstActions.Items.Clear();
        foreach (var entry in _filteredEntries)
            _lstActions.Items.Add(entry);
        if (_lstActions.Items.Count > 0)
            _lstActions.SelectedIndex = 0;
        _lstActions.EndUpdate();
    }

    private void HandleNavigationKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            Hide();
            return;
        }

        if (e.KeyCode == Keys.Down)
        {
            e.Handled = true;
            if (_lstActions.Items.Count > 0)
                _lstActions.SelectedIndex = (_lstActions.SelectedIndex + 1) % _lstActions.Items.Count;
            return;
        }

        if (e.KeyCode == Keys.Up)
        {
            e.Handled = true;
            if (_lstActions.Items.Count > 0)
                _lstActions.SelectedIndex = (_lstActions.SelectedIndex - 1 + _lstActions.Items.Count) % _lstActions.Items.Count;
            return;
        }

        if (e.KeyCode == Keys.Enter)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            if (_lstActions.SelectedIndex >= 0 && _lstActions.SelectedIndex < _filteredEntries.Count)
                CommitSelection(_filteredEntries[_lstActions.SelectedIndex].Action);
            return;
        }

        if (string.IsNullOrEmpty(_txtSearch.Text) &&
            e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D8)
        {
            var number = e.KeyCode - Keys.D0;
            var match = _allEntries.FirstOrDefault(entry => entry.Number == number);
            if (match != null)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                CommitSelection(match.Action);
            }
        }
    }

    private async void CommitSelection(HotkeyAction action)
    {
        if (_actionInvoked)
            return;

        _actionInvoked = true;
        var callback = _onActionSelected;
        var targetWindow = _previousForegroundWindow;
        Hide();

        if (targetWindow != IntPtr.Zero)
        {
            try { Win32.SetForegroundWindow(targetWindow); } catch { }
            await Task.Delay(45);
        }

        callback?.Invoke(action);
    }

    private void DrawPaletteItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _filteredEntries.Count)
            return;

        var entry = _filteredEntries[e.Index];
        var isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        var g = e.Graphics;
        var rowBack = isSelected
            ? (_isDark ? Color.FromArgb(49, 54, 63) : Color.FromArgb(229, 241, 251))
            : _bgColor;
        using (var bgBrush = new SolidBrush(rowBack))
            g.FillRectangle(bgBrush, e.Bounds);

        if (isSelected)
        {
            using var accentBrush = new SolidBrush(_accentColor);
            g.FillRectangle(accentBrush, e.Bounds.Left + 2, e.Bounds.Top + 6, 3, e.Bounds.Height - 12);
        }

        var badgeRect = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 7, 22, 22);
        using (var badgeBrush = new SolidBrush(_surfaceColor))
        using (var badgeBorder = new Pen(_borderColor))
        {
            g.FillRectangle(badgeBrush, badgeRect);
            g.DrawRectangle(badgeBorder, badgeRect);
        }

        using var badgeFont = new Font("Segoe UI", 8.5F, FontStyle.Bold);
        using var titleFont = new Font("Segoe UI", 9.5F, FontStyle.Regular);
        using var hintFont = new Font("Segoe UI", 8.5F, FontStyle.Regular);

        TextRenderer.DrawText(
            g,
            entry.Number.ToString(),
            badgeFont,
            badgeRect,
            _mutedColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        var hintSize = string.IsNullOrEmpty(entry.HotkeyHint)
            ? Size.Empty
            : TextRenderer.MeasureText(g, entry.HotkeyHint, hintFont);
        var titleRect = new Rectangle(
            badgeRect.Right + 10,
            e.Bounds.Top,
            Math.Max(60, e.Bounds.Width - badgeRect.Right - 20 - hintSize.Width),
            e.Bounds.Height);

        TextRenderer.DrawText(
            g,
            entry.Title,
            titleFont,
            titleRect,
            _textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        if (!string.IsNullOrEmpty(entry.HotkeyHint))
        {
            var hintRect = new Rectangle(
                e.Bounds.Right - hintSize.Width - 10,
                e.Bounds.Top,
                hintSize.Width,
                e.Bounds.Height);
            TextRenderer.DrawText(
                g,
                entry.HotkeyHint,
                hintFont,
                hintRect,
                _mutedColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
