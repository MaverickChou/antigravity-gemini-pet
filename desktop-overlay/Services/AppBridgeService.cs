using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using GeminiDesktopPet.Models;

namespace GeminiDesktopPet.Services;

public static class AppBridgeService
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    private const int SW_RESTORE = 9;

    public static string GetActiveWindowTitle()
    {
        try
        {
            IntPtr handle = GetForegroundWindow();
            if (handle == IntPtr.Zero) return string.Empty;
            var sb = new StringBuilder(256);
            int len = GetWindowText(handle, sb, sb.Capacity);
            return len > 0 ? sb.ToString() : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    public static (bool Success, string Message) FocusOrLaunchAntigravity(PetConfig config)
    {
        // 1. Try focusing any running Antigravity window first
        try
        {
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (proc.MainWindowHandle == IntPtr.Zero) continue;
                    string name = proc.ProcessName;
                    string title = proc.MainWindowTitle ?? string.Empty;
                    if (name.Contains("Antigravity", StringComparison.OrdinalIgnoreCase) ||
                        title.Contains("Antigravity", StringComparison.OrdinalIgnoreCase))
                    {
                        if (IsIconic(proc.MainWindowHandle))
                            ShowWindowAsync(proc.MainWindowHandle, SW_RESTORE);
                        SetForegroundWindow(proc.MainWindowHandle);
                        return (true, "已帮你切回 Antigravity 啦，一起加油~");
                    }
                }
                catch { }
            }
        }
        catch { }

        // 2. Try configured path or common install paths
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(config.AntigravityPath))
            candidates.Add(config.AntigravityPath);

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string startMenu = Environment.GetFolderPath(Environment.SpecialFolder.StartMenu);
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

        candidates.Add(Path.Combine(localAppData, "Programs", "Antigravity", "Antigravity.exe"));
        candidates.Add(Path.Combine(localAppData, "Antigravity", "Antigravity.exe"));
        candidates.Add(Path.Combine(programFiles, "Antigravity", "Antigravity.exe"));
        candidates.Add(Path.Combine(desktop, "Antigravity.lnk"));
        candidates.Add(Path.Combine(startMenu, "Programs", "Antigravity.lnk"));

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
                    return (true, "正在启动 Antigravity，反重力引擎点火！");
                }
                catch { }
            }
        }

        // 3. Fallback: try launching via shell command 'agy' / 'antigravity'
        foreach (var cmd in new[] { "antigravity", "agy" })
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = cmd,
                    UseShellExecute = true
                });
                return (true, "正在呼唤 Antigravity……");
            }
            catch { }
        }

        return (false, "还没找到 Antigravity 路径，可以在右键「助手设置」里填一下哦~");
    }

    public static (bool Success, string Message) OpenGemini(PetConfig config, string? promptToCopy = null)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(promptToCopy))
            {
                try
                {
                    System.Windows.Clipboard.SetText(promptToCopy);
                }
                catch { }
            }

            // Try focusing an existing Gemini PWA window if running
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (proc.MainWindowHandle == IntPtr.Zero) continue;
                    string title = proc.MainWindowTitle ?? string.Empty;
                    if (title.Equals("Gemini", StringComparison.OrdinalIgnoreCase) ||
                        title.StartsWith("Gemini -", StringComparison.OrdinalIgnoreCase) ||
                        title.Contains("Google Gemini", StringComparison.OrdinalIgnoreCase))
                    {
                        if (IsIconic(proc.MainWindowHandle))
                            ShowWindowAsync(proc.MainWindowHandle, SW_RESTORE);
                        SetForegroundWindow(proc.MainWindowHandle);
                        return (true, string.IsNullOrWhiteSpace(promptToCopy)
                            ? "已经切到 Gemini 窗口啦~"
                            : "问题已复制到剪贴板，直接粘贴发给 Gemini 吧！");
                    }
                }
                catch { }
            }

            string url = string.IsNullOrWhiteSpace(config.GeminiAppUrl)
                ? "https://gemini.google.com/app"
                : config.GeminiAppUrl;

            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });

            return (true, string.IsNullOrWhiteSpace(promptToCopy)
                ? "已帮你打开 Gemini 啦，有什么想法随时聊~"
                : "已打开 Gemini 并复制了你的问题，粘贴发送就行！");
        }
        catch
        {
            return (false, "打开 Gemini 失败了，检查一下网络或默认浏览器设置吧~");
        }
    }
}
