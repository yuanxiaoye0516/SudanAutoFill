using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using SudanAutoFill.Api;

namespace SudanAutoFill;

/// <summary>
/// 【4】读书自动化：所有仪式填充完成后，用剩余手牌读书。
/// 默认按书的属性挑最合适的人（如高社交的人读提升社交的书）；开关打开则全部给鲁梅拉。
/// 书→读书仪式的映射由基础配置生成（BookRites.g.cs，122 条）。
/// </summary>
internal static class ReadingAutomation
{
    private const int RumeilaId = 2000123;
    private static readonly HashSet<int> ReadBookUids = new HashSet<int>();
    private static AutoFillConfig? _cfg;
    private static AutoFillConfig CurrentCfg => _cfg ??= new AutoFillConfig();

    internal static void Run(AutoFillConfig cfg)
    {
        try
        {
            if (!cfg.AutoReadBooks) return;
            _cfg = cfg;
            Player? player = Common.Player;
            if (player == null) return;
            if (Counters.DoneToday(Counters.ReadBookDay))
            {
                // 每天只跑一次；但读完后书会离手，所以同一天重跑也无意义。
                return;
            }
            Il2CppSystem.Collections.Generic.List<Card>? hand = Res.Hand();
            if (hand == null) return;

            List<Card> books = new List<Card>();
            for (int i = 0; i < hand.Count; i++)
            {
                Card? c = hand[i];
                if (c == null) continue;
                if (Res.TagValue(c, "read") <= 0) continue;
                if (!BookRites.BookToRite.ContainsKey(c.id)) continue;
                if (ReadBookUids.Contains(c.uid)) continue;
                int riteId = BookRites.BookToRite[c.id];
                if (RiteOnTable(player, riteId)) continue;
                books.Add(c);
            }
            if (books.Count == 0)
            {
                Counters.MarkToday(Counters.ReadBookDay);
                return;
            }

            List<Card> freeReaderCards = GetFreeReaders();
            if (freeReaderCards.Count == 0) return;
            // 按「和剩余手牌人物的属性匹配度」排序：剩余人物哪项属性高，就优先读对应属性的书
            books.Sort((a, b) => BookMatchScore(b, freeReaderCards).CompareTo(BookMatchScore(a, freeReaderCards)));
            int freeReaders = freeReaderCards.Count;

            int opened = 0;
            foreach (Card book in books)
            {
                if (opened >= freeReaders) break;
                int riteId = BookRites.BookToRite[book.id];
                // 关键：开读书仪式前必须让书处于「正在阅读」状态，否则游戏校验不通过、仪式不会上桌
                try { CardExtensions.AddTag(book, "reading", 1); } catch { }
                if (!OperationRunner.OpenRite(riteId)) continue;
                ReadBookUids.Add(book.uid);
                opened++;
                int capturedRite = riteId;
                Card capturedBook = book;
                SudanAutoFillMod.ScheduleInternal(30, () => PlaceBookAndReader(capturedRite, capturedBook, cfg));
                MelonLogger.Msg($"[自动填充] 读书：自动俺寻思「{CardName(book)}」→ 仪式 {riteId}。");
            }
            if (opened > 0) Counters.MarkToday(Counters.ReadBookDay);
        }
        catch (Exception e)
        {
            MelonLogger.Warning("[自动填充] 读书自动化出错：" + e.Message);
        }
    }

    private static void PlaceBookAndReader(int riteId, Card book, AutoFillConfig cfg)
    {
        try
        {
            Player? player = Common.Player;
            if (player == null) return;
            Rite? rite = FindRite(player, riteId);
            if (rite == null || rite.start || rite.cards == null || rite.cards.Count < 2) return;
            if (rite.cards[0] == null)
            {
                try { CardExtensions.AddTag(book, "reading", 1); } catch { }
                try { PlayerExtensions.RemoveCard(player, book.uid); } catch { }
                rite.cards[0] = book;
            }
            if (rite.cards[1] == null)
            {
                Card? reader = ChooseReader(player, rite, book, cfg);
                if (reader != null)
                {
                    try { PlayerExtensions.RemoveCard(player, reader.uid); } catch { }
                    rite.cards[1] = reader;
                    MelonLogger.Msg($"[自动填充] 读书：{CardName(book)} → {CardName(reader)}。");
                }
            }
            Cards.RefreshHand();
        }
        catch (Exception e)
        {
            MelonLogger.Warning("[自动填充] 读书填卡出错：" + e.Message);
        }
    }

    private static Card? ChooseReader(Player player, Rite rite, Card book, AutoFillConfig cfg)
    {
        Il2CppSystem.Collections.Generic.List<Card>? hand = Res.Hand();
        if (hand == null) return null;
        RiteNode.Slot? slot = SlotAt(rite, 1);
        if (slot == null) return null;

        if (cfg.AllBooksToRumeila)
        {
            for (int i = 0; i < hand.Count; i++)
            {
                Card? c = hand[i];
                if (c != null && c.id == RumeilaId && CanPut(slot, rite, c)) return c;
            }
        }

        Card? best = null;
        double bestScore = double.MinValue;
        for (int i = 0; i < hand.Count; i++)
        {
            Card? c = hand[i];
            if (c == null || c.id == book.id) continue;
            if (Res.TagValue(c, "player") > 0) continue;
            if (RiteAutoFiller.IsReservedForPreference(c, cfg)) continue;
            if (!CanPut(slot, rite, c)) continue;
            double score = 0;
            score += Res.TagValue(book, "charm") * Res.TagValue(c, "charm");
            score += Res.TagValue(book, "wisdom") * Res.TagValue(c, "wisdom");
            score += Res.TagValue(book, "social") * Res.TagValue(c, "social");
            score += Res.TagValue(book, "battle") * Res.TagValue(c, "battle");
            score += Res.TagValue(book, "conceal") * Res.TagValue(c, "conceal");
            score += Res.TagValue(book, "physique") * Res.TagValue(c, "physique");
            score += Res.TagValue(book, "survival") * Res.TagValue(c, "survival");
            score += Res.TagValue(book, "magic") * Res.TagValue(c, "magic");
            if (cfg.AllBooksToRumeila && c.id == RumeilaId) score += 1000;
            if (score > bestScore) { bestScore = score; best = c; }
        }
        return best;
    }

    private static readonly string[] AttrCodes = { "charm", "wisdom", "social", "battle", "conceal", "physique", "survival", "magic" };

    private static int BookAttrSum(Card book)
    {
        int sum = 0;
        foreach (string code in AttrCodes) sum += Res.TagValue(book, code);
        return sum;
    }

    /// <summary>这本书和剩余手牌里最强属性人物的匹配度（属性点积最大值）。</summary>
    private static int BookMatchScore(Card book, List<Card> candidates)
    {
        int best = 0;
        foreach (Card c in candidates)
        {
            int score = 0;
            foreach (string code in AttrCodes) score += Res.TagValue(book, code) * Res.TagValue(c, code);
            if (score > best) best = score;
        }
        return best;
    }

    private static List<Card> GetFreeReaders()
    {
        List<Card> result = new List<Card>();
        Il2CppSystem.Collections.Generic.List<Card>? hand = Res.Hand();
        if (hand == null) return result;
        for (int i = 0; i < hand.Count; i++)
        {
            Card? c = hand[i];
            if (c == null) continue;
            if (c.Type != "char") continue;
            if (Res.TagValue(c, "player") > 0) continue;
            if (Res.TagValue(c, "animal") > 0 || Res.TagValue(c, "monster") > 0) continue;
            if (RiteAutoFiller.IsReservedForPreference(c, CurrentCfg)) continue;
            result.Add(c);
        }
        return result;
    }

    private static int CountFreeReaders(Player player)
    {
        Il2CppSystem.Collections.Generic.List<Card>? hand = Res.Hand();
        if (hand == null) return 0;
        int count = 0;
        for (int i = 0; i < hand.Count; i++)
        {
            Card? c = hand[i];
            if (c == null) continue;
            if (c.Type != "char") continue;
            if (Res.TagValue(c, "player") > 0) continue;
            if (Res.TagValue(c, "animal") > 0 || Res.TagValue(c, "monster") > 0) continue;
            count++;
        }
        return count;
    }

    private static RiteNode.Slot? SlotAt(Rite rite, int index)
    {
        try
        {
            RiteNode? node = rite.data ?? Common.GetRiteNode(rite.id);
            if (node?.cards_slot == null) return null;
            var keys = new List<string>();
            var e = node.cards_slot.Keys.GetEnumerator();
            while (e.MoveNext()) keys.Add(e.Current);
            if (index >= keys.Count) return null;
            return node.cards_slot[keys[index]];
        }
        catch { return null; }
    }

    private static bool CanPut(RiteNode.Slot slot, Rite rite, Card card)
    {
        try { return Il2Cpp.RiteExtensions.CanPutCard(slot, new ConditionContext(rite, null, null, card, false, false)); }
        catch { return false; }
    }

    private static Rite? FindRite(Player player, int riteId)
    {
        if (player.rites == null) return null;
        for (int i = player.rites.Count - 1; i >= 0; i--)
        {
            Rite? r = player.rites[i];
            if (r != null && r.id == riteId) return r;
        }
        return null;
    }

    private static bool RiteOnTable(Player player, int riteId) => FindRite(player, riteId) != null;

    private static string CardName(Card card)
    {
        try { return card.data?.name ?? card.id.ToString(); } catch { return card.id.ToString(); }
    }
}