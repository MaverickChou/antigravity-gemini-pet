using System.Net.Http;
using System.Text;
using System.Text.Json;
using GeminiDesktopPet.Models;

namespace GeminiDesktopPet.Services;

public static class GeminiChatService
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(25)
    };

    public static async Task<(bool Ok, string Reply)> AskAsync(PetConfig config, string userPrompt)
    {
        if (string.IsNullOrWhiteSpace(config.GeminiApiKey))
        {
            return (false, "还没有配置 Gemini API Key 哦，已帮你直接打开 Gemini 网页端~");
        }

        string model = string.IsNullOrWhiteSpace(config.GeminiModel)
            ? "gemini-2.5-flash"
            : config.GeminiModel.Trim();

        string url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={Uri.EscapeDataString(config.GeminiApiKey.Trim())}";

        var payload = new
        {
            systemInstruction = new
            {
                parts = new[]
                {
                    new
                    {
                        text = "你是住在用户 Windows 桌面上的 Q 版 Gemini 娘，也是 Antigravity（反重力）和 Gemini 的专属萌系小助手。请用自然、可爱、简洁的中文回答用户问题，尽量控制在 80 字以内，方便展示在桌面气泡里。"
                    }
                }
            },
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new[] { new { text = userPrompt } }
                }
            }
        };

        try
        {
            using var content = new StringContent(
                JsonSerializer.Serialize(payload),
                Encoding.UTF8,
                "application/json");

            using var resp = await Http.PostAsync(url, content);
            string body = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
            {
                return (false, $"连接 Gemini 失败 ({(int)resp.StatusCode})，可以检查一下 API Key 或网络代理哦~");
            }

            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("candidates", out var candidates) &&
                candidates.GetArrayLength() > 0)
            {
                var parts = candidates[0].GetProperty("content").GetProperty("parts");
                var sb = new StringBuilder();
                foreach (var p in parts.EnumerateArray())
                {
                    if (p.TryGetProperty("text", out var t))
                        sb.Append(t.GetString());
                }
                string reply = sb.ToString().Trim();
                if (!string.IsNullOrEmpty(reply))
                    return (true, reply);
            }

            return (false, "唔……Gemini 娘走神了，没收到有效回复，再试一次吧~");
        }
        catch (TaskCanceledException)
        {
            return (false, "请求超时啦，检查一下网络连接或代理哦~");
        }
        catch (Exception ex)
        {
            return (false, $"出错啦：{ex.Message}");
        }
    }
}
