using System.Diagnostics;
using System.Text;

namespace TextCase;

internal enum Outcome { Done, Unchanged, NoSelection, Protected, Unsupported, ClipboardUnsafe, Failed, Busy }

/// <summary>
/// Copy selection -> transform -> paste -> restore the user's original clipboard.
/// Runs on a worker thread; only one operation at a time.
/// </summary>
internal sealed class SelectionService
{
    private static readonly string[] ConsoleClasses = { "ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS" };
    private static readonly int[] Modifiers =
        { Native.VK_SHIFT, Native.VK_CONTROL, Native.VK_MENU, Native.VK_LWIN, Native.VK_RWIN };

    private readonly IntPtr _owner;
    private readonly Func<AppSettings> _settings;
    private int _busy;

    public SelectionService(IntPtr clipboardOwner, Func<AppSettings> settings)
    {
        _owner = clipboardOwner;
        _settings = settings;
    }

    public Outcome Run(TransformKind kind)
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return Outcome.Busy;
        try
        {
            var cfg = _settings();
            IntPtr fg = Native.GetForegroundWindow();

            // Ctrl+C is "interrupt" in consoles when nothing is selected, so never send it there.
            if (ConsoleClasses.Contains(ClassName(fg))) return Outcome.Unsupported;
            string? proc = ProcessName(fg);
            if (proc != null && cfg.ExcludedProcesses.Contains(proc, StringComparer.OrdinalIgnoreCase))
                return Outcome.Unsupported;

            if (UiaProbe.IsPasswordFieldFocused()) return Outcome.Protected;

            // The hotkey's own modifiers are still physically held; Ctrl+Shift+Alt+C is not Ctrl+C.
            ReleaseModifiers();

            var snapshot = ClipboardSnapshot.Capture(_owner);
            if (snapshot == null) return Outcome.ClipboardUnsafe;
            if (!snapshot.Complete && cfg.AbortIfClipboardCannotBeRestored) return Outcome.ClipboardUnsafe;

            uint seq = Native.GetClipboardSequenceNumber();
            Native.Chord(Native.VK_CONTROL, Native.VK_C);

            // Clipboard untouched => nothing was copied => nothing to restore.
            if (!WaitForClipboardChange(seq, 600)) return Outcome.NoSelection;

            try
            {
                string? original = ClipboardHelper.GetText(_owner);
                if (string.IsNullOrEmpty(original)) return Outcome.NoSelection;

                string result = TransformEngine.Apply(kind, original, cfg.TitleCaseKeepSmallWords);
                if (result == original) return Outcome.Unchanged;

                if (!ClipboardHelper.SetText(_owner, result)) return Outcome.Failed;
                Native.Chord(Native.VK_CONTROL, Native.VK_V);
                Thread.Sleep(Math.Clamp(cfg.PasteSettleMs, 50, 2000));   // let the target read the clipboard
                return Outcome.Done;
            }
            finally
            {
                if (!snapshot.Restore(_owner)) { Thread.Sleep(50); snapshot.Restore(_owner); }
            }
        }
        catch { return Outcome.Failed; }
        finally { Interlocked.Exchange(ref _busy, 0); }
    }

    private static void ReleaseModifiers()
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 700 && Modifiers.Any(Native.IsDown)) Thread.Sleep(10);
        foreach (int vk in Modifiers.Where(Native.IsDown)) Native.KeyUp((ushort)vk);
    }

    private static bool WaitForClipboardChange(uint oldSeq, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (Native.GetClipboardSequenceNumber() != oldSeq) return true;
            Thread.Sleep(15);
        }
        return false;
    }

    private static string ClassName(IntPtr h)
    {
        var sb = new StringBuilder(256);
        Native.GetClassName(h, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string? ProcessName(IntPtr h)
    {
        Native.GetWindowThreadProcessId(h, out uint pid);
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch { return null; }
    }
}
