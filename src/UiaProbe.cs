using System.Windows.Automation;

namespace TextCase;

internal static class UiaProbe
{
    /// <summary>
    /// Belt-and-braces check: refuse to act when the focused control is a password box.
    /// Bounded by a timeout because some apps answer UI Automation slowly.
    /// </summary>
    public static bool IsPasswordFieldFocused(int timeoutMs = 300)
    {
        try
        {
            var task = Task.Run(() =>
            {
                var el = AutomationElement.FocusedElement;
                return el != null && (bool)el.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty);
            });
            return task.Wait(timeoutMs) && task.Result;
        }
        catch { return false; }
    }
}
