using System.Runtime.InteropServices;

namespace TextCase;

/// <summary>Message-only window that owns the RegisterHotKey registrations (no hooks, no polling).</summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private readonly Dictionary<int, TransformKind> _ids = new();
    public event Action<TransformKind>? HotkeyPressed;

    public HotkeyWindow() => CreateHandle(new CreateParams { Parent = new IntPtr(-3) /* HWND_MESSAGE */ });

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY && _ids.TryGetValue((int)m.WParam, out var kind))
        {
            HotkeyPressed?.Invoke(kind);
            return;
        }
        base.WndProc(ref m);
    }

    public void UnregisterAll()
    {
        foreach (int id in _ids.Keys) Native.UnregisterHotKey(Handle, id);
        _ids.Clear();
    }

    /// <summary>Registers all enabled bindings. Returns a per-transformation error message for each that failed.</summary>
    public Dictionary<TransformKind, string> Apply(IReadOnlyDictionary<TransformKind, HotkeyBinding> map)
    {
        UnregisterAll();
        var errors = new Dictionary<TransformKind, string>();
        var seen = new Dictionary<(uint, uint), TransformKind>();

        foreach (var (kind, b) in map)
        {
            if (!b.Enabled) continue;
            if (b.Modifiers == 0 || b.Key == 0) { errors[kind] = "Needs at least one modifier key."; continue; }
            if (seen.TryGetValue((b.Modifiers, b.Key), out var other))
            {
                errors[kind] = $"Same shortcut as {TransformEngine.DisplayName(other)}.";
                continue;
            }
            seen[(b.Modifiers, b.Key)] = kind;

            int id = (int)kind + 1;
            if (Native.RegisterHotKey(Handle, id, b.Modifiers | Native.MOD_NOREPEAT, b.Key))
                _ids[id] = kind;
            else
                errors[kind] = Marshal.GetLastWin32Error() == Native.ERROR_HOTKEY_ALREADY_REGISTERED
                    ? "Already used by another application."
                    : "Could not register this shortcut.";
        }
        return errors;
    }

    public void Dispose()
    {
        UnregisterAll();
        DestroyHandle();
    }
}
