using System.IO;
using System.Text.Json;

namespace GeminiDesktopPet.Models;

public class PetConfig
{
    public double Left { get; set; } = -1;
    public double Top { get; set; } = -1;
    public double Scale { get; set; } = 1.0;
    public bool AlwaysOnTop { get; set; } = true;
    public bool AutoWalk { get; set; } = true;
    public bool PinPosition { get; set; } = false;
    public string AnchorPreset { get; set; } = "custom";
    public bool MonitorActiveApp { get; set; } = true;
    public double UpdatedAt { get; set; } = 0;
    public string GeminiApiKey { get; set; } = string.Empty;
    public string GeminiModel { get; set; } = "gemini-2.5-flash";
    public string GeminiAppUrl { get; set; } = "https://gemini.google.com/app";
    public string AntigravityPath { get; set; } = string.Empty;

    public static string DataDir
    {
        get
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string dir = Path.Combine(userProfile, ".gemini", "antigravity", "plugin_data", "gemini-pet");
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }
    }

    private static string ConfigPath => Path.Combine(DataDir, "pet_config.json");
    private static string ControlPath => Path.Combine(DataDir, "pet_control.json");

    public static PetConfig Load()
    {
        PetConfig cfg = new();
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var loaded = JsonSerializer.Deserialize<PetConfig>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                if (loaded != null) cfg = loaded;
            }
        }
        catch { }

        // If pet_control.json has a newer timestamp from the Antigravity panel, merge its settings
        try
        {
            if (File.Exists(ControlPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(ControlPath));
                var root = doc.RootElement;
                double ctrlTs = root.TryGetProperty("updatedAt", out var tsProp) && tsProp.ValueKind == JsonValueKind.Number
                    ? tsProp.GetDouble() : 0;

                if (ctrlTs > cfg.UpdatedAt)
                {
                    if (root.TryGetProperty("scale", out var sc) && sc.ValueKind == JsonValueKind.Number)
                        cfg.Scale = sc.GetDouble();
                    if (root.TryGetProperty("alwaysOnTop", out var top) && (top.ValueKind == JsonValueKind.True || top.ValueKind == JsonValueKind.False))
                        cfg.AlwaysOnTop = top.GetBoolean();
                    if (root.TryGetProperty("autoWalk", out var walk) && (walk.ValueKind == JsonValueKind.True || walk.ValueKind == JsonValueKind.False))
                        cfg.AutoWalk = walk.GetBoolean();
                    if (root.TryGetProperty("pinPosition", out var pin) && (pin.ValueKind == JsonValueKind.True || pin.ValueKind == JsonValueKind.False))
                        cfg.PinPosition = pin.GetBoolean();
                    if (root.TryGetProperty("anchorPreset", out var ap) && ap.ValueKind == JsonValueKind.String)
                        cfg.AnchorPreset = ap.GetString() ?? cfg.AnchorPreset;
                    cfg.UpdatedAt = ctrlTs;
                }
            }
        }
        catch { }

        return cfg;
    }

    public void Save(bool syncToControlFile = true)
    {
        try
        {
            UpdatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            WriteAtomic(ConfigPath, json);

            if (syncToControlFile)
                SyncSettingsToControlFile();
        }
        catch { }
    }

    private void SyncSettingsToControlFile()
    {
        try
        {
            Dictionary<string, object?> dict = new();
            if (File.Exists(ControlPath))
            {
                try
                {
                    var existing = JsonSerializer.Deserialize<Dictionary<string, object?>>(File.ReadAllText(ControlPath));
                    if (existing != null) dict = existing;
                }
                catch { }
            }

            if (!dict.ContainsKey("desktopPetEnabled"))
                dict["desktopPetEnabled"] = true;
            dict["pinPosition"] = PinPosition;
            dict["anchorPreset"] = AnchorPreset;
            dict["scale"] = Scale;
            dict["alwaysOnTop"] = AlwaysOnTop;
            dict["autoWalk"] = AutoWalk;
            dict["updatedAt"] = UpdatedAt;

            var json = JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true });
            WriteAtomic(ControlPath, json);
        }
        catch { }
    }

    private static void WriteAtomic(string path, string content)
    {
        string tmp = path + "." + Environment.ProcessId + ".tmp";
        File.WriteAllText(tmp, content);
        File.Move(tmp, path, true);
    }
}
