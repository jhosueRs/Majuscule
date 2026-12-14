using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace TextCase;

public sealed class HotkeyBinding
{
    public bool Enabled { get; set; } = true;
    public uint Modifiers { get; set; }   // MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4, MOD_WIN=8
    public uint Key { get; set; }         // virtual-key code

    public override string ToString()
    {
        var parts = new List<string>();
        if ((Modifiers & 2) != 0) parts.Add("Ctrl");
        if ((Modifiers & 1) != 0) parts.Add("Alt");
        if ((Modifiers & 4) != 0) parts.Add("Shift");
        if ((Modifiers & 8) != 0) parts.Add("Win");
        if (Key != 0) parts.Add(((Keys)Key).ToString());
        return string.Join(" + ", parts);
    }
}

public sealed class AppSettings
{
    public Dictionary<TransformKind, HotkeyBinding> Hotkeys { get; set; } = Defaults();
    public bool TitleCaseKeepSmallWords { get; set; } = true;
    /// <summary>If the clipboard can't be fully backed up (e.g. exotic delayed-render formats), do nothing instead of risking data loss.</summary>
    public bool AbortIfClipboardCannotBeRestored { get; set; } = true;
    /// <summary>How long to wait after pasting before restoring the clipboard.</summary>
    public int PasteSettleMs { get; set; } = 200;
    /// <summary>Process names (without .exe) in which TextCase never acts.</summary>
    public List<string> ExcludedProcesses { get; set; } = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TextCase", "settings.json");

    // Ctrl+Alt+Shift is used on purpose: Ctrl+Shift+T/I/S/U/L are already taken in browsers and editors,
    // and RegisterHotKey would swallow them system-wide.
    public static Dictionary<TransformKind, HotkeyBinding> Defaults() => new()
    {
        [TransformKind.Upper]    = new() { Modifiers = 7, Key = (uint)Keys.U },
        [TransformKind.Lower]    = new() { Modifiers = 7, Key = (uint)Keys.L },
        [TransformKind.Title]    = new() { Modifiers = 7, Key = (uint)Keys.T },
        [TransformKind.Sentence] = new() { Modifiers = 7, Key = (uint)Keys.S },
        [TransformKind.Invert]   = new() { Modifiers = 7, Key = (uint)Keys.I },
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json);
                if (s != null)
                {
                    foreach (var (k, v) in Defaults())
                        s.Hotkeys.TryAdd(k, v);
                    return s;
                }
            }
        }
        catch { /* corrupt file: fall back to defaults */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch { /* non-fatal */ }
    }

    public AppSettings Clone() => JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, Json), Json)!;

    public void CopyFrom(AppSettings o)
    {
        Hotkeys = o.Hotkeys;
        TitleCaseKeepSmallWords = o.TitleCaseKeepSmallWords;
        AbortIfClipboardCannotBeRestored = o.AbortIfClipboardCannotBeRestored;
        PasteSettleMs = o.PasteSettleMs;
        ExcludedProcesses = o.ExcludedProcesses;
    }
}

public static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsEnabled
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("TextCase") != null; }
    }

    public static void Set(bool enabled)
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (k == null) return;
        if (enabled) k.SetValue("TextCase", $"\"{Environment.ProcessPath}\"");
        else k.DeleteValue("TextCase", throwOnMissingValue: false);
    }
}
