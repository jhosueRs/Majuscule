# TextCase

Select text anywhere in Windows, press a shortcut, get it transformed.

## Build
Requires the .NET 10 SDK on Windows.

    dotnet publish src -c Release -o publish      # -> publish\TextCase.exe (self-contained, single file)
    iscc installer\TextCase.iss                   # -> dist\TextCaseSetup.exe (Inno Setup 6)

## Default shortcuts (Ctrl+Alt+Shift+…)
U = UPPERCASE, L = lowercase, T = Title Case, S = Sentence case, I = InVeRt. Change them in the tray -> Settings.
Settings live in %APPDATA%\TextCase\settings.json (also holds ExcludedProcesses, PasteSettleMs).

## How it works
1. RegisterHotKey on a message-only window (no hooks, no polling).
2. Waits for you to release the shortcut's modifiers, backs up every clipboard format.
3. Ctrl+C -> if the clipboard sequence number didn't change, nothing was selected and the clipboard is untouched.
4. Transform -> put text on clipboard (excluded from Win+V history / cloud sync) -> Ctrl+V -> restore your clipboard.
5. UI Automation is used only to refuse password fields.

## Known limits
- Elevated (admin) windows ignore input from a non-elevated TextCase (Windows UIPI).
- Classic consoles / Windows Terminal are blocked (Ctrl+C would interrupt the running process).
- Very slow apps may read the clipboard after PasteSettleMs; raise it in settings.
- Clipboard content with non-memory formats (metafiles, palettes) can't be backed up; by default TextCase then skips.
