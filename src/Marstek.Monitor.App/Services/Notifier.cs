using System.Diagnostics;

namespace Marstek.Monitor.App.Services;

public interface INotifier { void Show(string title, string body); }

public sealed class NullNotifier : INotifier { public void Show(string title, string body) { } }

/// <summary>System notifications without extra packages: osascript on macOS, a PowerShell toast on Windows (Windows not yet verified).</summary>
public sealed class SystemNotifier : INotifier
{
    public void Show(string title, string body)
    {
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                var script = $"display notification \"{Esc(body)}\" with title \"{Esc(title)}\"";
                Run("osascript", ["-e", script]);
            }
            else if (OperatingSystem.IsWindows())
            {
                var ps = "$ErrorActionPreference='Stop';" +
                         "[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null;" +
                         "$t=[Windows.UI.Notifications.ToastNotificationManager]::GetTemplateContent([Windows.UI.Notifications.ToastTemplateType]::ToastText02);" +
                         $"$t.GetElementsByTagName('text').Item(0).AppendChild($t.CreateTextNode('{PsEsc(title)}')) | Out-Null;" +
                         $"$t.GetElementsByTagName('text').Item(1).AppendChild($t.CreateTextNode('{PsEsc(body)}')) | Out-Null;" +
                         "[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('Marstek Monitor').Show([Windows.UI.Notifications.ToastNotification]::new($t))";
                Run("powershell", ["-NoProfile", "-WindowStyle", "Hidden", "-Command", ps]);
            }
        }
        catch (Exception) { /* a failed notification must never break monitoring */ }
    }

    private static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    private static string PsEsc(string s) => s.Replace("'", "''");

    private static void Run(string file, string[] args)
    {
        var psi = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        Process.Start(psi);
    }
}
