namespace TextCase;

internal sealed class SettingsForm : Form
{
    private readonly AppSettings _s;
    private readonly Func<AppSettings, Dictionary<TransformKind, string>> _apply;
    private readonly Dictionary<TransformKind, (CheckBox Enabled, TextBox Box, Label Error)> _rows = new();
    private readonly CheckBox _startup = new() { Text = "Start TextCase with Windows", AutoSize = true };
    private readonly CheckBox _small = new() { Text = "Title Case: keep small words (a, the, of…) lowercase", AutoSize = true };

    public SettingsForm(AppSettings working, Func<AppSettings, Dictionary<TransformKind, string>> apply)
    {
        _s = working;
        _apply = apply;

        Text = "TextCase Settings";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Dock = DockStyle.Fill };
        grid.Controls.Add(new Label { Text = "Transformation", AutoSize = true, Font = new Font(Font, FontStyle.Bold) }, 0, 0);
        grid.Controls.Add(new Label { Text = "Shortcut (click, then press keys)", AutoSize = true, Font = new Font(Font, FontStyle.Bold) }, 1, 0);

        int row = 1;
        foreach (TransformKind kind in Enum.GetValues<TransformKind>())
        {
            var b = _s.Hotkeys[kind];
            var en = new CheckBox { Text = TransformEngine.DisplayName(kind), Checked = b.Enabled, AutoSize = true, Margin = new Padding(3, 8, 12, 3) };
            var box = new TextBox { ReadOnly = true, Width = 200, Text = b.ToString(), Margin = new Padding(3, 5, 3, 3) };
            var err = new Label { AutoSize = true, ForeColor = Color.Firebrick, Margin = new Padding(8, 8, 3, 3) };

            box.KeyDown += (_, e) =>
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                var key = e.KeyCode;
                if (key is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin or Keys.None) return;

                uint mods = 0;
                if (e.Control) mods |= Native.MOD_CONTROL;
                if (e.Alt) mods |= Native.MOD_ALT;
                if (e.Shift) mods |= Native.MOD_SHIFT;
                if (Native.IsDown(Native.VK_LWIN) || Native.IsDown(Native.VK_RWIN)) mods |= Native.MOD_WIN;
                if (mods == 0) { err.Text = "Include Ctrl, Alt, Shift or Win."; return; }

                b.Modifiers = mods;
                b.Key = (uint)key;
                box.Text = b.ToString();
                err.Text = "";
            };

            grid.Controls.Add(en, 0, row);
            grid.Controls.Add(box, 1, row);
            grid.Controls.Add(err, 2, row);
            _rows[kind] = (en, box, err);
            row++;
        }

        _startup.Checked = Startup.IsEnabled;
        _small.Checked = _s.TitleCaseKeepSmallWords;

        var save = new Button { Text = "Save", AutoSize = true, DialogResult = DialogResult.None };
        var close = new Button { Text = "Close", AutoSize = true, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) => Save();
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.Add(close);
        buttons.Controls.Add(save);

        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        layout.Controls.Add(grid);
        layout.Controls.Add(_small);
        layout.Controls.Add(_startup);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = close;
    }

    private void Save()
    {
        foreach (var (kind, r) in _rows) _s.Hotkeys[kind].Enabled = r.Enabled.Checked;
        _s.TitleCaseKeepSmallWords = _small.Checked;
        Startup.Set(_startup.Checked);

        var errors = _apply(_s);
        foreach (var (kind, r) in _rows)
            r.Error.Text = errors.TryGetValue(kind, out var msg) ? msg : "";
        if (errors.Count == 0) Close();
    }
}
