extern alias CoreAsm;
extern alias GameAsm;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

using MelonLoader;
using SudanAutoFill.Api;

namespace SudanAutoFill;

internal sealed class FillReport
{
    public int Placed;
    public int RitesTouched;
    public bool DryRun;
    public readonly List<string> Lines = new();

    public string Summary => Placed <= 0
        ? "没有可填的卡"
        : (DryRun ? $"可放入 {Placed} 张卡（{RitesTouched} 个仪式）" : $"已放入 {Placed} 张卡（{RitesTouched} 个仪式）");

    public string Details
    {
        get
        {
            if (Lines.Count == 0) return Summary;
            return Summary + "：" + string.Join("；", Lines);
        }
    }
}

/// <summary>
/// 核心：扫描场上所有未开始的仪式，按槽位要求（属性/标签/类型/费用…）用游戏自身的
/// RiteExtensions.CanPutCard 判定，挑最合适的追随者直接写进 rite.cards，全程不打开仪式界面。
/// </summary>
internal static class RiteAutoFiller
{
    private static readonly Regex RichTextTag = new Regex("<[^>]+>", RegexOptions.Compiled);

    private static readonly string[] AttributeNames =
    {
        "体魄", "魅力", "智慧", "隐匿", "战斗", "社交", "学识", "生存", "魔力"
    };

    private static readonly HashSet<string> AttributeSet = new HashSet<string>(AttributeNames, StringComparer.Ordinal);

    private static readonly Dictionary<string, string> AttributeAlias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["charm"] = "魅力", ["wisdom"] = "智慧", ["physique"] = "体魄", ["conceal"] = "隐匿",
        ["battle"] = "战斗", ["social"] = "社交", ["knowledge"] = "学识", ["survival"] = "生存",
        ["magic"] = "魔力"
    };

    /// <summary>「苏丹的密语」自动安排覆盖的仪式（默认不特殊处理，配置可跳过）。</summary>
    public static readonly int[] LlmDialogueCoveredRites =
    {
        5000001, 5002006, 5001501, 5001001, 5002001, 5000135, 5000136,
        5003020, 5003021, 5003022, 5003023, 5003024, 5003025, 5003026,
        5006622, 5006623
    };

    private sealed class SlotCandidate
    {
        public Rite Rite = null!;
        public int Index;
        public RiteNode.Slot Slot = null!;
        public bool Required;
        public bool Strict;
        public List<string> Need = new List<string>();
        public List<string> RitualTips = new List<string>();
        public string SlotKey = "";
        public SlotCost.Info? Cost;
    }

    public static FillReport FillAll(AutoFillConfig cfg, bool dryRun = false)
    {
        // dryRun=true：只模拟匹配、写日志，不真正放卡、不动手牌、不存档。
        FillReport report = new FillReport();
        Player? player = Common.Player;
        GameAsm::Il2Cpp.GameController? game = GameAsm::Il2Cpp.GameController.Inst;
        if (player == null || game == null)
        {
            report.Lines.Add("游戏未就绪");
            return report;
        }

        List<Card> hand = ReadHand(player);
        if (hand.Count == 0)
        {
            report.Lines.Add("手牌为空");
            return report;
        }

        Il2CppSystem.Collections.Generic.List<Rite> allRites = player.rites;
        if (allRites == null)
        {
            report.Lines.Add("读取不到场上仪式");
            return report;
        }

        HashSet<int> used = new HashSet<int>();
        List<Rite> targetRites = new List<Rite>();
        int riteCount = allRites.Count;
        for (int i = 0; i < riteCount; i++)
        {
            Rite? rite = allRites[i];
            if (rite == null) continue;
            CollectPlacedCards(rite, used); // 已经在任何仪式里的卡不能再用
            if (rite.start || rite.cards == null) continue;
            RiteNode? node = GetNode(rite);
            if (node == null || node.cards_slot == null) continue;
            if (cfg.SkipEnemyRites && node.type == RiteType.ENEMY) continue;
            if (IsSkipRite(cfg, rite.id)) continue;
            targetRites.Add(rite);
        }

        int rawHand = hand.Count;
        List<Card> rawHandList = new List<Card>();
        foreach (Card rh in hand) rawHandList.Add(rh);
        string bagSummary = "";
        {
            Dictionary<int, int> bc = new Dictionary<int, int>();
            foreach (Card cc in hand)
            {
                if (cc == null) continue;
                int b = cc.bag;
                bc[b] = bc.TryGetValue(b, out int nb) ? nb + 1 : 1;
            }
            foreach (var kv in bc) bagSummary += " bag" + kv.Key + "=" + kv.Value;
        }
        int removedNull = 0, removedUsed = 0, removedGuest = 0, removedItem = 0, removedOther = 0;
        List<Card> kept = new List<Card>();
        foreach (Card card in hand)
        {
            if (card == null) { removedNull++; continue; }
            if (used.Contains(card.uid)) { removedUsed++; continue; }
            string ctype = card.data?.type ?? card.Type ?? "";
            if (ctype == "item") { removedItem++; continue; }
            if (cfg.ExcludeGuestFollowers && Res.IsGuest(card)) { removedGuest++; continue; }
            if (!IsAllowedCard(card, cfg)) { removedOther++; continue; }
            kept.Add(card);
        }
        hand = kept;
        if (kept.Count == 0)
        {
            string bags = "";
            MelonLogger.Msg("[自动填充] 手牌诊断：raw=" + rawHand + " 保留=0 已用=" + removedUsed + " 食客=" + removedGuest + " 道具=" + removedItem + " 其他=" + removedOther + " null=" + removedNull + " |" + bags + bagSummary);
        }
        if (targetRites.Count == 0)
        {
            report.Lines.Add("场上没有可填的未开始仪式");
            return report;
        }
        if (hand.Count == 0)
        {
            report.Lines.Add("没有可用的人物卡（道具已放行：" + (cfg.IncludeItems ? "是" : "否") + "）");
            return report;
        }

        HashSet<int> touchedRites = new HashSet<int>();
        HashSet<string> poemAttributes = new HashSet<string>();
        List<SlotCandidate> slots = CollectSlots(targetRites, cfg);
        Dictionary<int, List<(int Rite, int Slot)>> reserved = BuildPreferenceReservations(targetRites, cfg);
        if (slots.Count == 0)
        {
            report.Lines.Add("所有仪式卡槽都已填满或被跳过");
            return report;
        }

        // 先填「必填 + 属性要求明确」的槽，再填其余槽，尽量把最合适的人留给最挑的槽。
        bool[][] buckets =
        {
            new[] { true, true }, new[] { true, false }, new[] { false, true }, new[] { false, false }
        };
        foreach (bool[] bucket in buckets)
        {
            foreach (SlotCandidate sc in slots)
            {
                if (sc.Required != bucket[0] || sc.Strict != bucket[1]) continue;
                if (TryItemSlot(sc, cfg, rawHandList, used, report, dryRun, player, poemAttributes)) continue;
                Card? best = PreferredCard(sc.Rite.id, sc.Index, cfg, used);
                if (best != null && !CanPut(sc.Slot, sc.Rite, best)) best = null;
                double bestScore = best != null ? double.MaxValue : double.MinValue;
                if (best == null)
                {
                    foreach (Card card in hand)
                    {
                        if (used.Contains(card.uid)) continue;
                        if (!IsReservationAllowed(reserved, card, sc.Rite.id, sc.Index)) continue;
                        if (!CanPut(sc.Slot, sc.Rite, card)) continue;
                        double score = Score(card, sc);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            best = card;
                        }
                    }
                }
                if (best == null) continue;

                string cardName = CardName(best);
                string riteName = RiteName(sc.Rite);
                try
                {
                    if (!dryRun)
                    {
                        sc.Rite.cards[sc.Index] = best;
                        Il2Cpp.PlayerExtensions.RemoveCard(player, best.uid);
                    }
                    used.Add(best.uid);
                    touchedRites.Add(sc.Rite.uid);
                    report.Placed++;
                    if (cfg.LogDetails || dryRun)
                    {
                        report.Lines.Add((dryRun ? "[试运行] " : string.Empty) + riteName + " s" + (sc.Index + 1) + "←" + cardName);
                    }
                }
                catch (Exception e)
                {
                    report.Lines.Add(riteName + " s" + (sc.Index + 1) + " 放入失败：" + e.Message);
                }
            }
        }

        report.DryRun = dryRun;
        report.RitesTouched = touchedRites.Count;
        if (report.Placed > 0 && !dryRun)
        {
            TryRun(() => game.UpdateHandCards(false), "刷新手牌");
            TryRun(() => game.CheckUseableHandCards(), "刷新手牌可用状态");
            TryRun(() => game.RequestSavePlayer(), "保存");
        }

        if (report.Lines.Count > 40)
        {
            report.Lines.RemoveRange(40, report.Lines.Count - 40);
            report.Lines.Add("（明细过多，仅显示前 40 条）");
        }
        return report;
    }

    private static List<Card> ReadHand(Player player)
    {
        List<Card> result = new List<Card>();
        Il2CppSystem.Collections.Generic.List<Card> raw = Il2Cpp.PlayerExtensions.GetHandCards(player);
        if (raw == null) return result;
        for (int i = 0; i < raw.Count; i++)
        {
            Card? c = raw[i];
            if (c != null) result.Add(c);
        }
        return result;
    }

    private static void CollectPlacedCards(Rite rite, HashSet<int> used)
    {
        Il2CppSystem.Collections.Generic.List<Card>? cards = rite.cards;
        if (cards == null) return;
        for (int i = 0; i < cards.Count; i++)
        {
            Card? c = cards[i];
            if (c != null) used.Add(c.uid);
        }
    }

    /// <summary>偏好保留：热娜留给浴场 s1、哈桑留给治理家业 s2、贝姬夫人/小留留给权力游戏 s4/s5。</summary>
    private static Dictionary<int, List<(int Rite, int Slot)>> BuildPreferenceReservations(List<Rite> rites, AutoFillConfig cfg)
    {
        Dictionary<int, List<(int, int)>> map = new Dictionary<int, List<(int, int)>>();
        foreach (Rite rite in rites)
        {
            if (rite == null || rite.start || rite.cards == null) continue;
            if (rite.id == 5001501 && cfg.KeepHotnaInBath && rite.cards.Count > 0 && rite.cards[0] == null)
                AddReservation(map, 2000019, (5001501, 0));
            if (rite.id == 5000001 && cfg.KeepHassanInGovernS2 && rite.cards.Count > 1 && rite.cards[1] == null)
                AddReservation(map, 2000460, (5000001, 1));
            if (rite.id == 5001001)
            {
                if (cfg.PowerGamePreferBecky)
                {
                    if (rite.cards.Count > 3 && rite.cards[3] == null) AddReservation(map, 2000461, (5001001, 3));
                    if (rite.cards.Count > 4 && rite.cards[4] == null) AddReservation(map, 2000461, (5001001, 4));
                }
                if (cfg.PowerGamePreferXiaoLiu)
                {
                    if (rite.cards.Count > 3 && rite.cards[3] == null) AddReservation(map, 2000434, (5001001, 3));
                    if (rite.cards.Count > 4 && rite.cards[4] == null) AddReservation(map, 2000434, (5001001, 4));
                }
            }
        }
        return map;
    }

    private static void AddReservation(Dictionary<int, List<(int, int)>> map, int cardId, (int, int) target)
    {
        if (!map.TryGetValue(cardId, out List<(int, int)>? list))
        {
            list = new List<(int, int)>();
            map[cardId] = list;
        }
        list.Add(target);
    }

    private static bool IsReservationAllowed(Dictionary<int, List<(int, int)>> map, Card card, int riteId, int slotIndex)
    {
        if (card == null || !map.TryGetValue(card.id, out List<(int, int)>? allowed)) return true;
        foreach ((int Rite, int Slot) target in allowed)
        {
            if (target.Rite == riteId && target.Slot == slotIndex) return true;
        }
        return false;
    }

    /// <summary>读书自动化用：这张卡当前是否被偏好保留。</summary>
    internal static bool IsReservedForPreference(Card card, AutoFillConfig cfg)
    {
        try
        {
            Player? p = Common.Player;
            if (p?.rites == null || card == null) return false;
            List<Rite> unstarted = new List<Rite>();
            for (int i = 0; i < p.rites.Count; i++)
            {
                Rite? r = p.rites[i];
                if (r != null && !r.start) unstarted.Add(r);
            }
            var map = BuildPreferenceReservations(unstarted, cfg);
            if (!map.TryGetValue(card.id, out List<(int, int)>? allowed)) return false;
            // 检查是否还有允许的空槽
            foreach ((int Rite, int Slot) target in allowed)
            {
                for (int i = 0; i < unstarted.Count; i++)
                {
                    Rite r = unstarted[i];
                    if (r.id == target.Rite && r.cards != null && r.cards.Count > target.Slot && r.cards[target.Slot] == null) return true;
                }
            }
        }
        catch { }
        return false;
    }
    private static List<SlotCandidate> CollectSlots(List<Rite> rites, AutoFillConfig cfg)
    {
        List<SlotCandidate> result = new List<SlotCandidate>();
        foreach (Rite rite in rites)
        {
            RiteNode? node = GetNode(rite);
            if (node?.cards_slot == null || rite.cards == null) continue;
            List<string> keys = Keys(node.cards_slot);
            int count = Math.Min(keys.Count, rite.cards.Count);
            List<string> ritualTips = ReadRitualTips(node);
            for (int i = 0; i < count; i++)
            {
                if (rite.cards[i] != null) continue;
                RiteNode.Slot? slot;
                try
                {
                    slot = node.cards_slot[keys[i]];
                }
                catch
                {
                    continue;
                }
                if (slot == null || slot.condition == null) continue;
                if (cfg.SkipEnemySlots && slot.is_enemy) continue;
                if (cfg.SkipAdsorbSlots && slot.open_adsorb) continue;
                bool required = !slot.is_empty;
                if (!required && !cfg.FillOptionalSlots) continue;

                List<string> need = ReadNeedAttributes(slot);
                result.Add(new SlotCandidate
                {
                    Rite = rite,
                    Index = i,
                    Slot = slot,
                    Required = required,
                    Strict = need.Count > 0,
                    Need = need,
                    RitualTips = ritualTips,
                    SlotKey = keys[i],
                    Cost = SlotCost.Get(rite.id, keys[i])
                });
            }
        }
        return result;
    }

    private static bool CanPut(RiteNode.Slot slot, Rite rite, Card card)
    {
        try
        {
            return Il2Cpp.RiteExtensions.CanPutCard(slot, new ConditionContext(rite, null, null, card, false, false));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>评分：槽位明确要求属性时优先属性高的；否则用仪式提示属性；再否则用九维总和。</summary>
    private static double Score(Card card, SlotCandidate sc)
    {
        List<string> attrs = sc.Need;
        if (attrs.Count == 0) attrs = sc.RitualTips;
        double score = 0;
        if (attrs.Count > 0)
        {
            foreach (string a in attrs) score += TagValue(card, a) * 10.0;
        }
        else
        {
            foreach (string a in AttributeNames) score += TagValue(card, a);
        }
        // 权力的游戏：派去朝堂的人本身的支持/反对也会影响 f:反对-支持
        if (sc.Rite.id == 5001001 && (sc.Index == 3 || sc.Index == 4))
        {
            score += (Res.TagValue(card, "support") - Res.TagValue(card, "oppose")) * 10.0;
        }
        // 稳定的小 tiebreak：同一分时优先 uid 小的，结果可复现。
        score += card.uid * 1e-6;
        return score;
    }

    /// <summary>运行时 card.tag 的 key 是英文 code（如 charm/intelligent），这里统一走 Res 的中文名→code 映射。</summary>
    private static int TagValue(Card card, string tag) => Res.TagValueByName(card, tag);

    /// <summary>本模组功能仪式：默认只对这些仪式自动支付费用，避免乱花玩家金币。</summary>
    private static readonly HashSet<int> FeatureCostRites = new HashSet<int>
    {
        5000100, // 热娜珠宝设计
        5000101, // 马尔基娜裁缝店
        5000734, // 玛希尔长期研究
        5008178, // 拜铃耶刺肉者
        5008132, // 哈比卜大餐
    };

    private static readonly HashSet<int> ItemFriendlyRites = new HashSet<int>
    {
        5008132,                 // 哈比卜大餐：食材槽
        5000105, 5000106, 5000107, 5000108, // 哈桑写诗：情报槽
    };

    /// <summary>
    /// 处理道具/费用槽：金币费用自动复制金币卡支付；消耗品费用自动挑情报/食材等；
    /// 哈比卜大餐、哈桑写诗等特定仪式允许自动放道具。
    /// </summary>
    private static bool TryItemSlot(SlotCandidate sc, AutoFillConfig cfg, List<Card> hand,
        HashSet<int> used, FillReport report, bool dryRun, Player player, HashSet<string> poemAttributes)
    {
        bool costPayAllowed = sc.Cost != null && cfg.AutoPayCosts && (cfg.AutoPayAllCosts || FeatureCostRites.Contains(sc.Rite.id));
        bool allowItems = cfg.IncludeItems || ItemFriendlyRites.Contains(sc.Rite.id) || costPayAllowed;
        if (!allowItems) return false;

        if (costPayAllowed)
        {
            string tag = sc.Cost.Tag ?? string.Empty;
            if (cfg.LogDetails)
                MelonLogger.Msg("[自动填充] 费用槽 " + RiteName(sc.Rite) + " s" + (sc.Index + 1) + " tag=" + tag + " min=" + sc.Cost.Min + " coins=" + Res.CoinCount());
            if (tag.Contains("金币"))
            {
                int need = Math.Max(1, sc.Cost.Min);
                int coins = Res.CoinCount();
                if (coins < need) return false;
                Card? coin = null;
                for (int i = 0; i < hand.Count; i++)
                {
                    Card? c = hand[i];
                    if (c != null && c.id == 2000029 && !used.Contains(c.uid)) { coin = c; break; }
                }
                if (coin == null) return false;
                if (!dryRun)
                {
                    Card copy = CardExtensions.Copy(coin, true);
                    copy.count = need;
                    sc.Rite.cards[sc.Index] = copy;
                    if (!Cards.SpendStack(2000029, need))
                    {
                        // 扣款失败：回滚槽位，避免“白拿”
                        sc.Rite.cards[sc.Index] = null;
                        MelonLogger.Warning("[自动填充] 金币费用支付失败（需要 " + need + "），已回滚槽位。");
                        return false;
                    }
                }
                report.Placed++;
                if (cfg.LogDetails || dryRun)
                    report.Lines.Add((dryRun ? "[试运行] " : string.Empty) + RiteName(sc.Rite) + " s" + (sc.Index + 1) + "←" + need + " 金币");
                return true;
            }
            if (tag.Contains("消耗品"))
            {
                return TryPlaceConsumable(sc, cfg, hand, used, report, dryRun, player, poemAttributes);
            }
        }

        if (ItemFriendlyRites.Contains(sc.Rite.id) && sc.Cost == null)
        {
            // 例如哈比卜大餐 s2：优先放食材/灵感来源；没有食材时也允许满足条件的人物（如小留+驯兽）
            Card? item = null;
            foreach (Card c in hand)
            {
                if (c == null || used.Contains(c.uid)) continue;
                string type = c.data?.type ?? c.Type ?? "";
                if (type != "item") continue;
                if (c.id == 2000029) continue;
                if (!CanPut(sc.Slot, sc.Rite, c)) continue;
                item = c;
                break;
            }
            if (item == null)
            {
                foreach (Card c in hand)
                {
                    if (c == null || used.Contains(c.uid)) continue;
                    string type = c.data?.type ?? c.Type ?? "";
                    if (type != "char") continue;
                    if (!CanPut(sc.Slot, sc.Rite, c)) continue;
                    item = c;
                    break;
                }
            }
            if (item == null) return false;
            if (!dryRun) PlaceDirect(sc, item, player);
            used.Add(item.uid);
            report.Placed++;
            if (cfg.LogDetails || dryRun)
                report.Lines.Add((dryRun ? "[试运行] " : string.Empty) + RiteName(sc.Rite) + " s" + (sc.Index + 1) + "←" + CardName(item));
            return true;
        }
        return false;
    }

    /// <summary>消耗品费用槽：哈桑写诗优先按配置挑「属性最劣/最好」的情报。</summary>
    private static bool TryPlaceConsumable(SlotCandidate sc, AutoFillConfig cfg, List<Card> hand,
        HashSet<int> used, FillReport report, bool dryRun, Player player, HashSet<string> poemAttributes)
    {
        bool poem = IsPoemRite(sc.Rite.id);
        List<Card> candidates = new List<Card>();
        foreach (Card c in hand)
        {
            if (c == null || used.Contains(c.uid)) continue;
            string type = c.data?.type ?? c.Type ?? "";
            if (type != "item") continue;
            if (c.id == 2000029) continue;
            if (Res.TagValue(c, "consumable") <= 0) continue;
            if (poem && Res.TagValue(c, "intelligent") <= 0) continue;
            if (!CanPut(sc.Slot, sc.Rite, c)) continue;
            candidates.Add(c);
        }
        if (candidates.Count == 0) return false;
        Card? pick = null;
        if (poem)
        {
            candidates.Sort((a, b) =>
            {
                int va = AttributeSum(a), vb = AttributeSum(b);
                return cfg.PoemPreferWorstIntel ? va.CompareTo(vb) : vb.CompareTo(va);
            });
            // 不同属性：优先挑「主导属性」还没用过的情报
            foreach (Card c in candidates)
            {
                string attr = DominantAttribute(c);
                if (attr.Length > 0 && poemAttributes.Contains(attr)) continue;
                pick = c;
                if (attr.Length > 0) poemAttributes.Add(attr);
                break;
            }
            if (pick == null) pick = candidates[0];
        }
        else
        {
            pick = candidates[0];
        }
        if (pick == null) return false;
        if (!dryRun)
        {
            if (pick.count > 1)
            {
                // 可堆叠消耗品（如情报）：只消耗 1 份，复制一张 count=1 放槽，手牌堆叠 -1
                Card copy = CardExtensions.Copy(pick, true);
                copy.count = 1;
                sc.Rite.cards[sc.Index] = copy;
                pick.count -= 1;
            }
            else
            {
                PlaceDirect(sc, pick, player);
            }
        }
        used.Add(pick.uid);
        report.Placed++;
        if (cfg.LogDetails || dryRun)
            report.Lines.Add((dryRun ? "[试运行] " : string.Empty) + RiteName(sc.Rite) + " s" + (sc.Index + 1) + "←" + CardName(pick));
        return true;
    }

    private static readonly string[] AttributeCodes = { "charm", "wisdom", "social", "battle", "conceal", "physique", "survival", "magic" };

    private static string DominantAttribute(Card card)
    {
        string best = "";
        int bestValue = 0;
        foreach (string code in AttributeCodes)
        {
            int v = Res.TagValue(card, code);
            if (v > bestValue) { bestValue = v; best = code; }
        }
        return best;
    }

    private static bool IsPoemRite(int riteId) => riteId == 5000105 || riteId == 5000106 || riteId == 5000107 || riteId == 5000108;

    private static int AttributeSum(Card card)
    {
        return Res.TagValue(card, "charm") + Res.TagValue(card, "wisdom") + Res.TagValue(card, "social")
             + Res.TagValue(card, "battle") + Res.TagValue(card, "conceal") + Res.TagValue(card, "physique")
             + Res.TagValue(card, "survival") + Res.TagValue(card, "magic");
    }

    private static void PlaceDirect(SlotCandidate sc, Card card, Player player)
    {
        try
        {
            sc.Rite.cards[sc.Index] = card;
            Il2Cpp.PlayerExtensions.RemoveCard(player, card.uid);
        }
        catch
        {
            // ignore
        }
    }

    /// <summary>【5】特殊仪式的人员偏好（热娜常驻浴池 / 哈桑常驻治理家业 s2 / 权力游戏优先贝姬夫人或小留）。</summary>
    private static Card? PreferredCard(int riteId, int slotIndex, AutoFillConfig cfg, HashSet<int> used)
    {
        int wantId = 0;
        if (riteId == 5001501 && slotIndex == 0 && cfg.KeepHotnaInBath) wantId = 2000019; // 热娜
        else if (riteId == 5000001 && slotIndex == 1 && cfg.KeepHassanInGovernS2) wantId = 2000460; // 哈桑
        else if (riteId == 5001001 && (slotIndex == 3 || slotIndex == 4))
        {
            // 反对 > 支持时不要硬塞偏好角色，交回普通评分（支持高的会被优先）
            int balance = SupportBalance(riteId);
            if (balance < 0) return null;
            if (cfg.PowerGamePreferBecky)
            {
                Card? becky = FindInHand(2000461, used);
                if (becky != null) return becky;
            }
            if (cfg.PowerGamePreferXiaoLiu)
            {
                Card? xiaoliu = FindInHand(2000434, used);
                if (xiaoliu != null) return xiaoliu;
            }
            return null;
        }
        if (wantId == 0) return null;
        Il2CppSystem.Collections.Generic.List<Card>? hand = Res.Hand();
        if (hand == null) return null;
        for (int i = 0; i < hand.Count; i++)
        {
            Card? c = hand[i];
            if (c != null && c.id == wantId && !used.Contains(c.uid)) return c;
        }
        return null;
    }

    /// <summary>权力的游戏：场上 s3+s4+s5 已放卡的「支持-反对」tag 总和。</summary>
    private static int SupportBalance(int riteId)
    {
        Player? player = Common.Player;
        if (player?.rites == null) return 0;
        for (int i = 0; i < player.rites.Count; i++)
        {
            Rite? r = player.rites[i];
            if (r == null || r.id != riteId || r.cards == null) continue;
            int sum = 0;
            for (int j = 0; j < r.cards.Count; j++)
            {
                Card? c = r.cards[j];
                if (c == null) continue;
                sum += Res.TagValue(c, "support") - Res.TagValue(c, "oppose");
            }
            return sum;
        }
        return 0;
    }

    private static Card? FindInHand(int cardId, HashSet<int> used)
    {
        Il2CppSystem.Collections.Generic.List<Card>? hand = Res.Hand();
        if (hand == null) return null;
        for (int i = 0; i < hand.Count; i++)
        {
            Card? c = hand[i];
            if (c != null && c.id == cardId && !used.Contains(c.uid)) return c;
        }
        return null;
    }

    private static bool IsAllowedCard(Card card, AutoFillConfig cfg)
    {
        CardNode? data = card.data;
        string type = data?.type ?? card.Type ?? string.Empty;
        if (cfg.ExcludeGuestFollowers && Res.IsGuest(card)) return false;
        if (cfg.ExcludeTags != null)
        {
            foreach (string tag in cfg.ExcludeTags)
            {
                if (!string.IsNullOrWhiteSpace(tag) && TagValue(card, tag) > 0) return false;
            }
        }
        if (type == "char")
        {
            if (!cfg.IncludeProtagonist && TagValue(card, "主角") > 0) return false;
            if (TagValue(card, "苏丹") > 0) return false;
            return true;
        }
        if (type == "item")
        {
            if (!cfg.IncludeItems) return false;
            if (card.count > 1) return false; // 堆叠道具/金币交给玩家自己处理
            return true;
        }
        return false; // sudan 卡不自动放
    }

    private static List<string> ReadNeedAttributes(RiteNode.Slot slot)
    {
        List<string> result = new List<string>();
        try
        {
            Il2CppStringArray? icons = slot.tips_icon;
            if (icons != null && icons.Length > 0)
            {
                for (int i = 0; i < icons.Length; i++) AddAttribute(result, icons[i]);
            }
            if (result.Count == 0 && slot.condition != null)
            {
                Il2CppStringArray? need = CoreAsm::Il2Cpp.ConditionExtensions.GetNeedTypes(slot.condition);
                if (need != null)
                {
                    for (int i = 0; i < need.Length; i++) AddAttribute(result, need[i]);
                }
            }
        }
        catch
        {
            // 取不到需求就按“通用槽”处理。
        }
        return result;
    }

    private static List<string> ReadRitualTips(RiteNode node)
    {
        List<string> result = new List<string>();
        try
        {
            Il2CppStringArray? tips = node.tag_tips_up?.tips;
            if (tips != null)
            {
                for (int i = 0; i < tips.Length; i++) AddAttribute(result, tips[i]);
            }
        }
        catch
        {
            // ignore
        }
        return result;
    }

    private static void AddAttribute(List<string> list, string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return;
        string text = StripRichText(raw).Trim();
        string mapped;
        if (!AttributeSet.Contains(text) && AttributeAlias.TryGetValue(text, out string? alias)) mapped = alias;
        else mapped = text;
        if (AttributeSet.Contains(mapped) && !list.Contains(mapped)) list.Add(mapped);
    }

    private static bool IsSkipRite(AutoFillConfig cfg, int riteId)
    {
        if (cfg.SkipLlmDialogueRites && Array.IndexOf(LlmDialogueCoveredRites, riteId) >= 0) return true;
        return cfg.SkipRiteIds != null && Array.IndexOf(cfg.SkipRiteIds, riteId) >= 0;
    }

    private static RiteNode? GetNode(Rite rite)
    {
        try
        {
            RiteNode? node = rite.data;
            return node ?? Common.GetRiteNode(rite.id);
        }
        catch
        {
            return null;
        }
    }

    private static List<string> Keys(Il2CppSystem.Collections.Generic.Dictionary<string, RiteNode.Slot> dict)
    {
        List<string> list = new List<string>();
        try
        {
            var keys = dict.Keys;
            var e = keys.GetEnumerator();
            while (e.MoveNext())
            {
                list.Add(e.Current);
            }
        }
        catch
        {
            // ignore
        }
        return list;
    }

    public static string RiteName(Rite rite)
    {
        try
        {
            RiteNode? node = GetNode(rite);
            return StripRichText(node?.name) is { Length: > 0 } name ? name : rite.id.ToString();
        }
        catch
        {
            return rite.id.ToString();
        }
    }

    private static string CardName(Card card)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(card.custom_name)) return StripRichText(card.custom_name);
            string? name = card.data?.name;
            if (!string.IsNullOrWhiteSpace(name)) return StripRichText(name);
        }
        catch
        {
            // ignore
        }
        return card.id.ToString();
    }

    private static string StripRichText(string? text)
    {
        return string.IsNullOrEmpty(text) ? string.Empty : RichTextTag.Replace(text, string.Empty).Trim();
    }

    private static void TryRun(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            MelonLoader.MelonLogger.Warning("[自动填充] " + what + "失败：" + e.Message);
        }
    }
}
