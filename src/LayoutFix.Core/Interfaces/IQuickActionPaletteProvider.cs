using System;
using LayoutFix.Core.Models;

namespace LayoutFix.Core.Interfaces;

public interface IQuickActionPaletteProvider
{
    void ShowPalette(Action<HotkeyAction> onActionSelected);
}
