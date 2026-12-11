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
    public string AnchorPreset { get; set; } = "bottom-right";
    public bool MonitorActiveApp { get; set; } = true;
    public string GeminiApiKey { get; set; } = string.Empty;
    public string GeminiModel { get; set; } = "gemini-2.5-flash";
    public string GeminiAppUrl { get; set; } = "https://gemini.google.com/app";
    public string AntigravityPath { get; set; } = string.Empty;

    private static string ConfigPath
    {
        get
        {
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string dir = Path.Combine(userProfile, ".gemini", "antigravity", "plugin_data", "gemini-pet");
            try { Directory.CreateDirectory(dir); } catch { }
            return Path.Combine(dir, "pet_config.json");
        }
    }

    public static PetConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<PetConfig>(json);
                if (cfg != null) return cfg;
            }
        }
        catch { }
        return new PetConfig();
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigPath, json);
        }
        catch { }
    }
}
