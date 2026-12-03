using TwinDock.Models;

namespace TwinDock.Services;

internal static class ProbeCatalog
{
    public static readonly ProbeTarget[] Overseas =
    [
        new("grok", "Grok", "grok.com", 443, "https://grok.com", true, "https://status.x.ai/feed.xml"),
        new("codex", "Codex", "chatgpt.com", 443, "https://chatgpt.com", true, "https://modelstatus.ai/api/provider/openai/status"),
        new("claude", "Claude", "claude.ai", 443, "https://claude.ai", true, "https://status.anthropic.com/api/v2/status.json"),
        new("gemini-antigravity", "Antigravity", "antigravity.google", 443, "https://antigravity.google", true, "https://status.cloud.google.com/incidents.json"),
        new("gemini-cli", "Gemini CLI", "gemini.google.com", 443, "https://gemini.google.com", true, "https://status.cloud.google.com/incidents.json"),
        new("gemini-aistudio", "AI Studio", "aistudio.google.com", 443, "https://aistudio.google.com", true, "https://status.cloud.google.com/incidents.json"),
        new("cursor", "Grok Build", "cursor.com", 443, "https://cursor.com", true, "https://status.cursor.com/api/v2/summary.json"),
        new("kimi", "Kimi", "api.kimi.com", 443, "https://api.kimi.com", false),
        new("workbuddy", "WorkBuddy", "www.workbuddy.cn", 443, "https://www.workbuddy.cn", false),
        new("glm", "GLM", "open.bigmodel.cn", 443, "https://open.bigmodel.cn", false),
        new("qoder", "Qoder", "qoder.com.cn", 443, "https://qoder.com.cn", false),
        new("trae", "Trae", "www.trae.cn", 443, "https://www.trae.cn", false),
        new("minimax", "MiniMax", "www.minimaxi.com", 443, "https://www.minimaxi.com", false)
    ];

    public static readonly ProbeTarget Mainland = new("cn", "国内", "www.baidu.com", 443, null, false);

    public static IReadOnlyList<string> DefaultIds { get; } = ["grok", "codex"];

    public static IReadOnlyList<string> Normalize(IEnumerable<string>? ids)
    {
        var known = Overseas.Select(target => target.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in ids ?? DefaultIds)
        {
            var mapped = MapId(raw, known);
            if (known.Contains(mapped))
            {
                set.Add(mapped);
            }
        }

        var ordered = Overseas.Select(target => target.Id).Where(set.Contains).ToList();
        return ordered.Count == 0 ? DefaultIds : ordered;
    }

    public static IEnumerable<ProbeTarget> Selected(IEnumerable<string> ids)
    {
        var set = new HashSet<string>(Normalize(ids), StringComparer.OrdinalIgnoreCase);
        return Overseas.Where(target => set.Contains(target.Id));
    }

    public static ProbeTarget? Find(string id)
    {
        var known = Overseas.Select(target => target.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var mapped = MapId(id, known);
        return Overseas.FirstOrDefault(target => target.Id.Equals(mapped, StringComparison.OrdinalIgnoreCase));
    }

    private static string MapId(string id, HashSet<string> known)
    {
        if (id.Equals("chatgpt", StringComparison.OrdinalIgnoreCase))
        {
            return "codex";
        }

        if (id.Equals("gemini", StringComparison.OrdinalIgnoreCase))
        {
            return "gemini-cli";
        }

        if (!known.Contains(id) &&
            (id.EndsWith("-cn", StringComparison.OrdinalIgnoreCase) ||
             id.EndsWith("-intl", StringComparison.OrdinalIgnoreCase)))
        {
            return id[..id.LastIndexOf('-')];
        }

        return id;
    }
}
