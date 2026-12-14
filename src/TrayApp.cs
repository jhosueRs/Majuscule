using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Media;

namespace TextCase;

internal sealed class TrayApp : ApplicationContext
{
    private readonly AppSettings _settings = AppSettings.Load();
    private readonly HotkeyWindow _hotkeys = new();
    private readonly Control _ui = new();   // only used to marshal back to the UI thread
    private readonly NotifyIcon _tray;
    private readonly SelectionService _selection;
    private SettingsForm? _form;
    private bool _paused;

    public TrayApp()
    {
        _ = _ui.Handle;
        _selection = new SelectionService(_hotkeys.Handle, () => _settings);
        _hotkeys.HotkeyPressed += OnHotkey;

        var pause = new ToolStripMenuItem("Pause shortcuts") { CheckOnClick = true };
        pause.CheckedChanged += (_, _) => SetPaused(pause.Checked);

        var menu = new ContextMenuStrip();
        menu.Items.Add("Settings…", null, (_, _) => ShowSettings());
        menu.Items.Add(pause);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());

        _tray = new NotifyIcon { Icon = IconFactory.Create(), Text = "TextCase", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => ShowSettings();

        var errors = _hotkeys.Apply(_settings.Hotkeys);
        if (errors.Count > 0) ReportShortcutErrors(errors);
    }

    private void SetPaused(bool paused)
    {
        _paused = paused;
        // Pausing really releases the keys so games / other apps get them back.
        if (paused) _hotkeys.UnregisterAll();
        else _hotkeys.Apply(_settings.Hotkeys);
        _tray.Text = paused ? "TextCase (paused)" : "TextCase";
    }

    private void OnHotkey(TransformKind kind)
    {
        if (_paused) return;
        Task.Run(() =>
        {
            var outcome = _selection.Run(kind);
            _ui.BeginInvoke(new Action(() => Report(outcome)));
        });
    }

    private void Report(Outcome o)
    {
        switch (o)
        {
            case Outcome.Done: case Outcome.Unchanged: case Outcome.Busy: break;
            case Outcome.NoSelection: case Outcome.Failed: SystemSounds.Beep.Play(); break;
            case Outcome.Protected: Balloon("TextCase", "Skipped: password field."); break;
            case Outcome.Unsupported: Balloon("TextCase", "Not supported in this window (console or excluded app)."); break;
            case Outcome.ClipboardUnsafe:
                Balloon("TextCase", "Skipped: your clipboard contents couldn't be safely backed up."); break;
        }
    }

    private void ReportShortcutErrors(Dictionary<TransformKind, string> errors) =>
        Balloon("Some shortcuts are unavailable",
            string.Join("\n", errors.Select(e => $"{TransformEngine.DisplayName(e.Key)}: {e.Value}")));

    private void Balloon(string title, string text)
    {
        _tray.BalloonTipTitle = title;
        _tray.BalloonTipText = text;
        _tray.ShowBalloonTip(4000);
    }

    private void ShowSettings()
    {
        if (_form is { IsDisposed: false }) { _form.Activate(); return; }
        _form = new SettingsForm(_settings.Clone(), edited =>
        {
            _settings.CopyFrom(edited);
            _settings.Save();
            return _paused ? new Dictionary<TransformKind, string>() : _hotkeys.Apply(_settings.Hotkeys);
        });
        _form.FormClosed += (_, _) => _form = null;
        _form.Show();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tray.Visible = false;
            _tray.Dispose();
            _hotkeys.Dispose();
            _ui.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal static class IconFactory
{
    /// <summary>Draws a simple "Aa" tray icon at runtime. Replace with a real .ico before release.</summary>
    public static Icon Create()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var bg = new SolidBrush(Color.FromArgb(0x2D, 0x6C, 0xDF));
            g.FillEllipse(bg, 0, 0, 31, 31);
            using var font = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel);
            var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("Aa", font, Brushes.White, new RectangleF(0, 0, 32, 32), fmt);
        }
        IntPtr h = bmp.GetHicon();
        try { using var tmp = Icon.FromHandle(h); return (Icon)tmp.Clone(); }
        finally { Native.DestroyIcon(h); }
    }
}
