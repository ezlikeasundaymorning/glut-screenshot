using System;
using System.Collections.Generic;
using System.Linq;

namespace Glut.Core
{
    /// <summary>
    /// Eine KI, an die Glut Screenshots schicken kann.
    /// Gesucht wird zuerst das Fenster einer Desktop-App (Prozessname), dann ein Browserfenster,
    /// dessen aktiver Tab die KI zeigt (Adresse, ersatzweise Titel). Ist nichts offen, öffnet Glut die Web-Adresse.
    /// </summary>
    public class AiTarget
    {
        public string Id { get; init; } = "";
        public string Name { get; init; } = "";
        /// <summary>Prozessnamen der Desktop-App ohne „.exe“.</summary>
        public string[] Processes { get; init; } = Array.Empty<string>();
        /// <summary>Stichwörter im Fenstertitel eines Browsers (Groß-/Kleinschreibung egal).</summary>
        public string[] Titles { get; init; } = Array.Empty<string>();
        /// <summary>Adressen, unter denen die KI im Browser läuft (Domain, wahlweise mit Pfad).</summary>
        public string[] Sites { get; init; } = Array.Empty<string>();
        public string Url { get; init; } = "";
        /// <summary>Nur Claude kann Screenshots zusätzlich selbst über den MCP-Server abrufen.</summary>
        public bool SupportsMcp { get; init; }
    }

    public static class AiTargets
    {
        public const string CustomId = "custom";

        public static readonly AiTarget[] Known =
        {
            new() { Id = "claude", Name = "Claude", Processes = new[] { "claude" }, Titles = new[] { "Claude" }, Sites = new[] { "claude.ai" }, Url = "https://claude.ai/new", SupportsMcp = true },
            new() { Id = "chatgpt", Name = "ChatGPT", Processes = new[] { "ChatGPT" }, Titles = new[] { "ChatGPT" }, Sites = new[] { "chatgpt.com", "chat.openai.com" }, Url = "https://chatgpt.com/" },
            new() { Id = "gemini", Name = "Gemini", Titles = new[] { "Gemini" }, Sites = new[] { "gemini.google.com" }, Url = "https://gemini.google.com/app" },
            new() { Id = "copilot", Name = "Copilot", Processes = new[] { "Copilot", "mscopilot" }, Titles = new[] { "Copilot" }, Sites = new[] { "copilot.microsoft.com", "m365.cloud.microsoft" }, Url = "https://copilot.microsoft.com/" },
            new() { Id = "grok", Name = "Grok", Titles = new[] { "Grok" }, Sites = new[] { "grok.com", "x.com/i/grok" }, Url = "https://grok.com/" },
            new() { Id = "perplexity", Name = "Perplexity", Processes = new[] { "Perplexity" }, Titles = new[] { "Perplexity" }, Sites = new[] { "perplexity.ai" }, Url = "https://www.perplexity.ai/" },
            new() { Id = "mistral", Name = "Le Chat (Mistral)", Titles = new[] { "Le Chat", "Mistral AI" }, Sites = new[] { "chat.mistral.ai" }, Url = "https://chat.mistral.ai/chat" },
            new() { Id = "deepseek", Name = "DeepSeek", Titles = new[] { "DeepSeek" }, Sites = new[] { "chat.deepseek.com" }, Url = "https://chat.deepseek.com/" },
            new() { Id = "meta", Name = "Meta AI", Titles = new[] { "Meta AI" }, Sites = new[] { "meta.ai" }, Url = "https://www.meta.ai/" },
            new() { Id = "qwen", Name = "Qwen", Titles = new[] { "Qwen" }, Sites = new[] { "chat.qwen.ai" }, Url = "https://chat.qwen.ai/" },
            new() { Id = "kimi", Name = "Kimi", Titles = new[] { "Kimi" }, Sites = new[] { "kimi.com" }, Url = "https://www.kimi.com/" },
            new() { Id = "poe", Name = "Poe", Titles = new[] { "Poe" }, Sites = new[] { "poe.com" }, Url = "https://poe.com/" },
        };

        /// <summary>Browser, in deren Fenstern nach dem Titel-Stichwort gesucht wird.</summary>
        public static readonly string[] Browsers =
        {
            "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi", "arc", "zen", "floorp",
            "librewolf", "waterfox", "thorium", "chromium", "comet", "dia", "iexplore"
        };

        /// <summary>Das in den Einstellungen gewählte Ziel (Standard: Claude).</summary>
        public static AiTarget Resolve(AppSettings s)
        {
            if (s.AiTargetId == CustomId && !string.IsNullOrWhiteSpace(s.CustomAiName))
            {
                return new AiTarget
                {
                    Id = CustomId,
                    Name = s.CustomAiName.Trim(),
                    Processes = Split(s.CustomAiProcess).Select(p => p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p[..^4] : p).ToArray(),
                    Titles = Split(s.CustomAiTitle),
                    Url = (s.CustomAiUrl ?? "").Trim(),
                    Sites = BrowserTabs.ParseAddress(s.CustomAiUrl) is { } uri ? new[] { uri.Host } : Array.Empty<string>(),
                };
            }
            return Known.FirstOrDefault(t => t.Id == s.AiTargetId) ?? Known[0];
        }

        private static string[] Split(string v) =>
            (v ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
