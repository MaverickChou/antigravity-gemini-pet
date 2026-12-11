using System.Threading;
using System.Windows;

namespace GeminiDesktopPet;

public partial class App : System.Windows.Application
{
    private static Mutex? _singleInstanceMutex;
    public static int OwnerPid { get; private set; } = -1;

    protected override void OnStartup(StartupEventArgs e)
    {
        for (int i = 0; i < e.Args.Length - 1; i++)
        {
            if (e.Args[i] == "--owner-pid" && int.TryParse(e.Args[i + 1], out int pid))
            {
                OwnerPid = pid;
            }
        }

        _singleInstanceMutex = new Mutex(true, "GeminiDesktopPet_AntigravityAssistant_Mutex", out bool createdNew);
        if (!createdNew)
        {
            // Silently exit if already running (managed automatically by Antigravity plugin)
            Shutdown();
            return;
        }

        base.OnStartup(e);
        var mainWindow = new MainWindow();
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _singleInstanceMutex?.ReleaseMutex();
            _singleInstanceMutex?.Dispose();
        }
        catch { }
        base.OnExit(e);
    }
}
