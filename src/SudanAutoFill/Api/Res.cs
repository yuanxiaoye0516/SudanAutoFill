using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Il2Cpp;
using MelonLoader;
using MelonLoader.Utils;

namespace SudanAutoFill.Api;

/// <summary>标签（运行时 key 是英文 code）、金币/情报数量、仪式金币费用。</summary>
internal static class Res
{
    internal const int CoinCardId = 2000029;
    internal const string IntelCode = "intelligent";
    internal const string GuestCode = "lock_23";
    internal const string InspirationCode = "inspiration";
    internal const string DressupCode = "dressup";

    /// <summary>中文标签名 → 运行时 tag code（来自 config/tag.json）。</summary>
    private static readonly Dictionary<string, string> NameToCode = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["体魄"] = "physique", ["魅力"] = "charm", ["智慧"] = "wisdom", ["隐匿"] = "conceal",
        ["战斗"] = "battle", ["社交"] = "social", ["学识"] = "knowledge", ["生存"] = "survival",
        ["魔力"] = "magic", ["贵族"] = "noble", ["追随者"] = "adherent", ["主角"] = "player",
        ["妻子"] = "wife", ["金币"] = "coin", ["情报"] = "intelligent", ["消耗品"] = "consumable",
        ["可堆叠"] = "stackable", ["已拥有"] = "own", ["读物"] = "read", ["正在阅读"] = "reading",
        ["食客"] = "lock_23", ["无主"] = "lock_48", ["支持"] = "support", ["反对"] = "oppose",
        ["暂留的食客1"] = "lock_24", ["暂留的食客2"] = "lock_25", ["暂留的食客3"] = "lock_26",
        ["暂留的食客4"] = "lock_27", ["暂留的食客5"] = "lock_28", ["暂留的食客6"] = "lock_29", ["苏丹"] = "lock_104", ["灵感"] = "inspiration", ["妆扮"] = "dressup",
        ["动物"] = "animal", ["怪物"] = "monster", ["装备"] = "equip", ["已装备"] = "equipped",
        ["部队"] = "army", ["价值"] = "money", ["思潮"] = "thought", ["羁绊"] = "bond",
    };

    internal static string CodeOf(string nameOrCode)
        => NameToCode.TryGetValue(nameOrCode, out string? code) ? code : nameOrCode;

    internal static int TagValue(Card card, string code)
    {
        if (card == null) return 0;
        try { return CardExtensions.GetTag(card, code, false); }
        catch { try { return card.tag != null && card.tag.ContainsKey(code) ? card.tag[code] : 0; } catch { return 0; } }
    }

    internal static int TagValueByName(Card card, string name) => TagValue(card, CodeOf(name));

    internal static bool HasTag(Card card, string name) => TagValueByName(card, name) > 0;

    private static readonly string[] GuestCodes = { "lock_23", "lock_24", "lock_25", "lock_26", "lock_27", "lock_28", "lock_29", "lock_48" };

    /// <summary>是否是「食客」家族（含罪犯投奔食客、暂留的食客、无主）。</summary>
    internal static bool IsGuest(Card card)
    {
        foreach (string code in GuestCodes)
        {
            if (TagValue(card, code) > 0) return true;
        }
        return false;
    }

    internal static Il2CppSystem.Collections.Generic.List<Card>? Hand()
    {
        Player? p = Common.Player;
        return p == null ? null : PlayerExtensions.GetHandCards(p);
    }

    internal static int CoinCount()
    {
        Il2CppSystem.Collections.Generic.List<Card>? hand = Hand();
        int total = 0;
        if (hand == null) return 0;
        for (int i = 0; i < hand.Count; i++)
        {
            Card? c = hand[i];
            if (c != null && c.id == CoinCardId) total += Math.Max(1, c.count);
        }
        return total;
    }

    internal static List<Card> IntelCards()
    {
        List<Card> result = new List<Card>();
        Il2CppSystem.Collections.Generic.List<Card>? hand = Hand();
        if (hand == null) return result;
        for (int i = 0; i < hand.Count; i++)
        {
            Card? c = hand[i];
            if (c != null && TagValue(c, IntelCode) > 0) result.Add(c);
        }
        return result;
    }

    internal static int IntelCount()
    {
        int total = 0;
        foreach (Card c in IntelCards()) total += Math.Max(1, c.count);
        return total;
    }

    /// <summary>读基础配置里某个仪式卡槽的「cost.金币」最小需求量（找不到返回 0）。</summary>
    internal static int GoldCostMin(int riteId)
    {
        try
        {
            string path = Path.Combine(MelonEnvironment.GameRootDirectory,
                "Sultan's Game_Data", "StreamingAssets", "config", "rite", riteId + ".json");
            if (!File.Exists(path)) return 0;
            string text = File.ReadAllText(path);
            int min = int.MaxValue;
            bool found = false;
            foreach (Match m in Regex.Matches(text, "\"cost\\.金币[^\"]*\"\\s*:\\s*(?<v>\\[?\\s*\\d+)"))
            {
                if (int.TryParse(m.Groups["v"].Value.TrimStart('[').Trim(), out int v))
                {
                    if (v < min) min = v;
                    found = true;
                }
            }
            return found ? min : 0;
        }
        catch
        {
            return 0;
        }
    }
}