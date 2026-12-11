using System.IO;
using System.Text.Json;

namespace GeminiDesktopPet.Services;

public class AntigravityLiveStatus
{
    public string State { get; set; } = "idle";
    public string Badge { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Event { get; set; } = string.Empty;
    public double Timestamp { get; set; }
}

public class AntigravityLiveMonitor : IDisposable
{
    private readonly string _statusFilePath;
    private readonly Action<AntigravityLiveStatus> _onUpdate;
    private FileSystemWatcher? _watcher;
    private double _lastSeenTimestamp;
    private DateTime _lastReadAttempt = DateTime.MinValue;

    public AntigravityLiveMonitor(Action<AntigravityLiveStatus> onUpdate)
    {
        _onUpdate = onUpdate;
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string dir = Path.Combine(userProfile, ".gemini", "antigravity", "plugin_data", "gemini-pet");
        _statusFilePath = Path.Combine(dir, "live_status.json");

        try
        {
            Directory.CreateDirectory(dir);
            _watcher = new FileSystemWatcher(dir, "live_status.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.FileName
            };
            _watcher.Changed += (_, _) => TryRead();
            _watcher.Created += (_, _) => TryRead();
            _watcher.Renamed += (_, _) => TryRead();
            _watcher.EnableRaisingEvents = true;
        }
        catch
        {
            // Polling fallback will still work
        }
    }

    public void Poll()
    {
        if ((DateTime.UtcNow - _lastReadAttempt).TotalMilliseconds < 450)
            return;
        TryRead();
    }

    private void TryRead()
    {
        _lastReadAttempt = DateTime.UtcNow;
        try
        {
            if (!File.Exists(_statusFilePath)) return;
            string json = File.ReadAllText(_statusFilePath);
            if (string.IsNullOrWhiteSpace(json)) return;

            var status = JsonSerializer.Deserialize<AntigravityLiveStatus>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            if (status == null || status.Timestamp <= _lastSeenTimestamp)
                return;

            // Ignore stale status older than 3 minutes on first startup
            double nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (_lastSeenTimestamp == 0 && (nowUnix - status.Timestamp) > 180)
            {
                _lastSeenTimestamp = status.Timestamp;
                return;
            }

            _lastSeenTimestamp = status.Timestamp;
            _onUpdate(status);
        }
        catch
        {
            // File may be mid-replace; next poll will pick it up
        }
    }

    public void Dispose()
    {
        if (_watcher != null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
            _watcher = null;
        }
    }
}
