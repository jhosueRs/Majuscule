using System.Runtime.InteropServices;

namespace TextCase;

internal static class ClipboardHelper
{
    private const uint GMEM_MOVEABLE = 0x2;
    private static readonly uint FmtExclude = Native.RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");
    private static readonly uint FmtNoHistory = Native.RegisterClipboardFormatW("CanIncludeInClipboardHistory");
    private static readonly uint FmtNoCloud = Native.RegisterClipboardFormatW("CanUploadToCloudClipboard");

    public static bool TryOpen(IntPtr owner)
    {
        for (int i = 0; i < 10; i++)
        {
            if (Native.OpenClipboard(owner)) return true;
            Thread.Sleep(10);
        }
        return false;
    }

    public static string? GetText(IntPtr owner)
    {
        if (!TryOpen(owner)) return null;
        try
        {
            IntPtr h = Native.GetClipboardData(Native.CF_UNICODETEXT);
            if (h == IntPtr.Zero) return null;
            IntPtr p = Native.GlobalLock(h);
            if (p == IntPtr.Zero) return null;
            try { return Marshal.PtrToStringUni(p); }
            finally { Native.GlobalUnlock(h); }
        }
        finally { Native.CloseClipboard(); }
    }

    /// <summary>Places text on the clipboard and asks Windows clipboard history / cloud sync to ignore it.</summary>
    public static bool SetText(IntPtr owner, string text)
    {
        if (!TryOpen(owner)) return false;
        try
        {
            Native.EmptyClipboard();
            byte[] data = new byte[(text.Length + 1) * 2];
            System.Text.Encoding.Unicode.GetBytes(text, 0, text.Length, data, 0);
            if (!SetBytes(Native.CF_UNICODETEXT, data)) return false;
            SetBytes(FmtExclude, new byte[] { 1 });
            SetBytes(FmtNoHistory, new byte[4]);   // DWORD 0
            SetBytes(FmtNoCloud, new byte[4]);     // DWORD 0
            return true;
        }
        finally { Native.CloseClipboard(); }
    }

    /// <summary>Must be called with the clipboard open.</summary>
    internal static bool SetBytes(uint format, byte[] data)
    {
        IntPtr h = Native.GlobalAlloc(GMEM_MOVEABLE, (nuint)Math.Max(data.Length, 1));
        if (h == IntPtr.Zero) return false;
        IntPtr p = Native.GlobalLock(h);
        if (p == IntPtr.Zero) { Native.GlobalFree(h); return false; }
        Marshal.Copy(data, 0, p, data.Length);
        Native.GlobalUnlock(h);
        if (Native.SetClipboardData(format, h) == IntPtr.Zero) { Native.GlobalFree(h); return false; }
        return true;   // clipboard owns h now
    }
}

/// <summary>Byte-for-byte copy of every memory-backed clipboard format (text, HTML, RTF, DIB/PNG images, file lists...).</summary>
internal sealed class ClipboardSnapshot
{
    private const uint CF_BITMAP = 2, CF_METAFILEPICT = 3, CF_PALETTE = 9, CF_ENHMETAFILE = 14;
    private const long MaxBytes = 128L * 1024 * 1024;

    private readonly List<(uint Format, byte[] Data)> _items = new();

    /// <summary>False if some format could not be copied, so a restore would be lossy.</summary>
    public bool Complete { get; private set; } = true;

    public static ClipboardSnapshot? Capture(IntPtr owner)
    {
        if (!ClipboardHelper.TryOpen(owner)) return null;
        try
        {
            var snap = new ClipboardSnapshot();
            long total = 0;
            uint fmt = 0;
            while ((fmt = Native.EnumClipboardFormats(fmt)) != 0)
            {
                // CF_BITMAP is synthesized by Windows from CF_DIB/CF_DIBV5, so it needn't be stored.
                if (fmt == CF_BITMAP) continue;
                if (fmt is CF_METAFILEPICT or CF_PALETTE or CF_ENHMETAFILE) { snap.Complete = false; continue; }
                if (fmt is >= 0x0200 and <= 0x03FF) { snap.Complete = false; continue; } // CF_PRIVATEFIRST..GDIOBJLAST

                IntPtr h = Native.GetClipboardData(fmt);
                if (h == IntPtr.Zero) { snap.Complete = false; continue; }

                nuint size = Native.GlobalSize(h);
                if (size == 0 || (long)size + total > MaxBytes) { snap.Complete = false; continue; }

                IntPtr p = Native.GlobalLock(h);
                if (p == IntPtr.Zero) { snap.Complete = false; continue; }
                try
                {
                    var buf = new byte[(int)size];
                    Marshal.Copy(p, buf, 0, buf.Length);
                    snap._items.Add((fmt, buf));
                    total += buf.Length;
                }
                finally { Native.GlobalUnlock(h); }
            }
            return snap;
        }
        finally { Native.CloseClipboard(); }
    }

    public bool Restore(IntPtr owner)
    {
        if (!ClipboardHelper.TryOpen(owner)) return false;
        try
        {
            Native.EmptyClipboard();
            foreach (var (format, data) in _items)
                ClipboardHelper.SetBytes(format, data);
            return true;
        }
        finally { Native.CloseClipboard(); }
    }
}
