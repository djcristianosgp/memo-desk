using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace MemoDesk.App.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private HwndSource? _source;
    private readonly Dictionary<int, Action> _handlers = [];
    private int _nextId = 9000;

    public void Initialize(IntPtr windowHandle)
    {
        _source = HwndSource.FromHwnd(windowHandle);
        _source?.AddHook(WndProc);
    }

    public void RegisterAll(
        string newNoteShortcut, Action onNewNote,
        string newChecklistShortcut, Action onNewChecklist,
        string toggleWidgetsShortcut, Action onToggleWidgets)
    {
        UnregisterAll();
        TryRegister(newNoteShortcut, onNewNote);
        TryRegister(newChecklistShortcut, onNewChecklist);
        TryRegister(toggleWidgetsShortcut, onToggleWidgets);
    }

    public void UnregisterAll()
    {
        if (_source is null) return;
        foreach (var id in _handlers.Keys)
        {
            UnregisterHotKey(_source.Handle, id);
        }
        _handlers.Clear();
    }

    private void TryRegister(string shortcut, Action handler)
    {
        if (_source is null || !TryParseShortcut(shortcut, out var mods, out var vk))
            return;

        var id = _nextId++;
        if (RegisterHotKey(_source.Handle, id, mods, vk))
        {
            _handlers[id] = handler;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && _handlers.TryGetValue(wParam.ToInt32(), out var action))
        {
            action.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static bool TryParseShortcut(string shortcut, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        if (string.IsNullOrWhiteSpace(shortcut)) return false;

        var parts = shortcut.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= 0x0002;
                    break;
                case "ALT":
                    modifiers |= 0x0001;
                    break;
                case "SHIFT":
                    modifiers |= 0x0004;
                    break;
                case "WIN":
                    modifiers |= 0x0008;
                    break;
                default:
                    if (Enum.TryParse<Key>(part, ignoreCase: true, out var key))
                        vk = (uint)KeyInterop.VirtualKeyFromKey(key);
                    break;
            }
        }
        return vk != 0;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source?.RemoveHook(WndProc);
    }
}
