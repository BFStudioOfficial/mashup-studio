using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace NovaAFK
{
    /// <summary>Sender en kort besked til en Discord-webhook (valgfrit).</summary>
    internal static class Discord
    {
        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        /// <summary>Kun rigtige Discord-webhooks over https accepteres.</summary>
        public static bool IsValidWebhook(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u)) return false;
            bool host = u.Host == "discord.com" || u.Host == "discordapp.com" ||
                        u.Host.EndsWith(".discord.com") || u.Host.EndsWith(".discordapp.com");
            return u.Scheme == Uri.UriSchemeHttps && host && u.AbsolutePath.StartsWith("/api/webhooks/");
        }

        public static async Task<bool> SendAsync(string url, string message)
        {
            if (!IsValidWebhook(url)) return false;
            try
            {
                var json = JsonSerializer.Serialize(new { username = "Novara", content = message });
                using var body = new StringContent(json, Encoding.UTF8, "application/json");
                using var res = await Http.PostAsync(url.Trim(), body);
                return res.IsSuccessStatusCode;
            }
            catch
            {
                return false;
            }
        }
    }
}
