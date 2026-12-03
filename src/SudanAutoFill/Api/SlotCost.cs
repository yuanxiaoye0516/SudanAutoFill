using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using MelonLoader.Utils;

namespace SudanAutoFill.Api;

/// <summary>
/// 支付费用槽所需的信息。运行时 CostCondition 不暴露资源名（只有 Min/Max），
/// 所以从基础配置 rite JSON 里按槽位键解析 "cost.金币"/"cost.消耗品=" 等。
/// </summary>
internal static class SlotCost
{
    internal sealed class Info
    {
        public string Tag = "";
        public int Min;
        public int Max;
    }

    private static readonly Dictionary<int, string> FileCache = new Dictionary<int, string>();
    private static readonly Dictionary<string, Info?> Cache = new Dictionary<string, Info?>();

    internal static Info? Get(int riteId, string slotKey)
    {
        try
        {
            string cacheKey = riteId + ":" + slotKey;
            if (Cache.TryGetValue(cacheKey, out Info? cached)) return cached;
            Info? result = Parse(Load(riteId), slotKey);
            Cache[cacheKey] = result;
            return result;
        }
        catch
        {
            return null;
        }
    }

    private static string Load(int riteId)
    {
        if (FileCache.TryGetValue(riteId, out string? text)) return text;
        string path = Path.Combine(MelonEnvironment.GameRootDirectory,
            "Sultan's Game_Data", "StreamingAssets", "config", "rite", riteId + ".json");
        text = File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        FileCache[riteId] = text;
        return text;
    }

    private static Info? Parse(string text, string slotKey)
    {
        if (string.IsNullOrEmpty(text)) return null;
        // 只匹配「槽位键: {」这种定义形式，避免命中条件里的跨槽引用（如 "!s3" / "s2.is"）
        Match keyMatch = Regex.Match(text, "\"" + Regex.Escape(slotKey) + "\"\\s*:\\s*\\{");
        if (!keyMatch.Success) return null;
        int open = text.IndexOf('{', keyMatch.Index);
        if (open < 0) return null;
        int depth = 0;
        int close = -1;
        for (int i = open; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '{') depth++;
            else if (c == '}')
            {
                depth--;
                if (depth == 0) { close = i; break; }
            }
        }
        if (close < 0) return null;
        string block = text.Substring(open, close - open + 1);
        Match m = Regex.Match(block, "\"cost\\.(?<tag>[^\"=<>:]+?)(?:[=<>]+)?\"\\s*:\\s*(?<v>\\[?\\s*\\d+)");
        if (!m.Success) return null;
        if (!int.TryParse(m.Groups["v"].Value.TrimStart('[').Trim(), out int min)) return null;
        return new Info { Tag = m.Groups["tag"].Value.Trim(), Min = min, Max = min };
    }
}