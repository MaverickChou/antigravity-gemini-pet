using System.IO;
using System.Text.Json;

namespace GeminiDesktopPet.Services;

public class PetControlPayload
{
    public bool? DesktopPetEnabled { get; set; }
    public bool? PinPosition { get; set; }
    public string? AnchorPreset { get; set; }
    public double? Scale { get; set; }
    public bool? AlwaysOnTop { get; set; }
    public bool? AutoWalk { get; set; }
    public string? Command { get; set; }
    public string? CommandArg { get; set; }
    public long CommandId { get; set; }
    public double UpdatedAt { get; set; }
}

public class PetControlSync : IDisposable
{
    private readonly string _controlPath;
    private readonly Action<PetControlPayload> _onControl;
    private FileSystemWatcher? _watcher;
    private double _lastUpdatedAt;
    private long _lastCommandId;
    private DateTime _lastPoll = DateTime.MinValue;

    public PetControlSync(Action<PetControlPayload> onControl)
    {
        _onControl = onControl;
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string dir = Path.Combine(userProfile, ".gemini", "antigravity", "plugin_data", "gemini-pet");
        _controlPath = Path.Combine(dir, "pet_control.json");

        // Record existing baseline so startup never replays stale commands or overwrites loaded settings
        SeedBaseline();

        try
        {
            Directory.CreateDirectory(dir);
            _watcher = new FileSystemWatcher(dir, "pet_control.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.CreationTime | NotifyFilters.FileName
            };
            _watcher.Changed += (_, _) => TryRead();
            _watcher.Created += (_, _) => TryRead();
            _watcher.Renamed += (_, _) => TryRead();
            _watcher.EnableRaisingEvents = true;
        }
        catch { }
    }

    private void SeedBaseline()
    {
        try
        {
            if (!File.Exists(_controlPath)) return;
            var payload = JsonSerializer.Deserialize<PetControlPayload>(File.ReadAllText(_controlPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (payload != null)
            {
                _lastUpdatedAt = payload.UpdatedAt;
                _lastCommandId = payload.CommandId;
            }
        }
        catch { }
    }

    public void SuppressTimestamp(double ts)
    {
        if (ts > _lastUpdatedAt)
            _lastUpdatedAt = ts;
    }

    public void Poll()
    {
        if ((DateTime.UtcNow - _lastPoll).TotalMilliseconds < 400) return;
        TryRead();
    }

    private void TryRead()
    {
        _lastPoll = DateTime.UtcNow;
        try
        {
            if (!File.Exists(_controlPath)) return;
            string json = File.ReadAllText(_controlPath);
            if (string.IsNullOrWhiteSpace(json)) return;

            var payload = JsonSerializer.Deserialize<PetControlPayload>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            if (payload == null) return;

            bool hasNewUpdate = payload.UpdatedAt > _lastUpdatedAt + 0.0005;
            bool hasNewCmd = payload.CommandId > _lastCommandId;
            if (!hasNewUpdate && !hasNewCmd) return;

            if (!hasNewCmd)
            {
                payload.Command = null;
                payload.CommandArg = null;
            }
            _lastUpdatedAt = Math.Max(_lastUpdatedAt, payload.UpdatedAt);
            _lastCommandId = Math.Max(_lastCommandId, payload.CommandId);

            _onControl(payload);
        }
        catch { }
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
