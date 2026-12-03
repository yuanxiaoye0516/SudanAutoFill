using System;
using System.IO;
using System.Text.Json;
using SudanAutoFill;
using SudanAutoFill.Api;

internal static class Program
{
    private static int _fail;

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { Console.WriteLine("PASS " + name); }
        else { _fail++; Console.WriteLine("FAIL " + name + " " + detail); }
    }

    private static int Main()
    {
        string dir = Path.Combine(Path.GetTempPath(), "SudanAutoFillTest-" + Guid.NewGuid().ToString("N"));
        MelonLoader.Utils.MelonEnvironment.UserDataDirectory = dir;

        // 1) 默认值
        var c = new AutoFillConfig();
        Check("Enabled", c.Enabled);
        Check("FillAtDayStart", c.FillAtDayStart);
        Check("ExcludeGuestFollowers", c.ExcludeGuestFollowers);
        Check("AutoThinkGold", c.AutoThinkGold);
        Check("AutoThinkIntel", c.AutoThinkIntel);
        Check("AutoThinkFollowers default off", !c.AutoThinkFollowers);
        Check("RequireGoldForThink", c.RequireGoldForThink);
        Check("AutoCook", c.AutoCook);
        Check("AutoReadBooks", c.AutoReadBooks);
        Check("AllBooksToRumeila default off", !c.AllBooksToRumeila);
        Check("MakeupDifferentTargets", c.MakeupDifferentTargets);
        Check("PreferMakeupLab", c.PreferMakeupLab);
        Check("TattooDifferentTargets", c.TattooDifferentTargets);
        Check("AutoJewelryDesign", c.AutoJewelryDesign);
        Check("JewelryThreshold=10", c.JewelryInspirationThreshold == 10);
        Check("AutoWritePoem", c.AutoWritePoem);
        Check("PoemThreshold=10", c.PoemInspirationThreshold == 10);
        Check("PoemPreferWorstIntel", c.PoemPreferWorstIntel);
        Check("AutoLongTermResearch", c.AutoLongTermResearch);
        Check("PowerGamePreferBecky default on", c.PowerGamePreferBecky);
        Check("PowerGamePreferXiaoLiu default on", c.PowerGamePreferXiaoLiu);
        Check("KeepHotnaInBath", c.KeepHotnaInBath);
        Check("KeepHassanInGovernS2", c.KeepHassanInGovernS2);
        Check("SpendThinkMaterials", c.SpendThinkMaterials);
        Check("AutoPayCosts", c.AutoPayCosts);
        Check("MakeupResearchChoice=0", c.MakeupResearchChoice == 0);
        Check("JewelryIncludeWisdom default off", !c.JewelryIncludeWisdom);

        // 2) 保存 / 读取 回环
        c.AutoThinkFollowers = true;
        c.JewelryInspirationThreshold = 7;
        c.SkipRiteIds = new[] { 5001501, 5000001 };
        c.Save();
        Check("config file exists", File.Exists(AutoFillConfig.FilePath));
        var loaded = AutoFillConfig.Load(out string? err);
        Check("load no error", err == null, err ?? "");
        Check("roundtrip follower", loaded.AutoThinkFollowers);
        Check("roundtrip threshold", loaded.JewelryInspirationThreshold == 7);
        Check("roundtrip skip ids", loaded.SkipRiteIds != null && loaded.SkipRiteIds.Length == 2 && loaded.SkipRiteIds[0] == 5001501);

        // 3) 旧配置缺字段 → 默认值补齐
        File.WriteAllText(AutoFillConfig.FilePath, "{\"Enabled\":false,\"AutoThinkFollowers\":true}");
        var oldCfg = AutoFillConfig.Load(out string? err2);
        Check("old config no error", err2 == null, err2 ?? "");
        Check("old config Enabled=false", !oldCfg.Enabled);
        Check("old config follower=true", oldCfg.AutoThinkFollowers);
        Check("old config missing field uses default", oldCfg.AutoCook && oldCfg.AutoReadBooks && oldCfg.PowerGamePreferBecky);

        // 4) 坏 JSON → 回退默认且不崩溃
        File.WriteAllText(AutoFillConfig.FilePath, "{ not json");
        var bad = AutoFillConfig.Load(out string? err3);
        Check("bad json fallback no crash", bad != null);
        Check("bad json has error msg", err3 != null);
        Check("bad json defaults", bad.Enabled && bad.AutoReadBooks);

        // 5) 费用解析（读真实游戏配置）
        var c100 = SlotCost.Get(5000100, "s2");
        Check("cost 5000100 s2 = 5 金币", c100 != null && c100.Min == 5 && c100.Tag.Contains("金币"), c100 == null ? "null" : (c100.Tag + "/" + c100.Min));
        var c101 = SlotCost.Get(5000101, "s4");
        Check("cost 5000101 s4 = 5 金币", c101 != null && c101.Min == 5 && c101.Tag.Contains("金币"), c101 == null ? "null" : (c101.Tag + "/" + c101.Min));
        var c734 = SlotCost.Get(5000734, "s3");
        Check("cost 5000734 s3 = 5 金币(区间取下限)", c734 != null && c734.Min == 5 && c734.Tag.Contains("金币"), c734 == null ? "null" : (c734.Tag + "/" + c734.Min));
        var c132 = SlotCost.Get(5008132, "s3");
        Check("cost 5008132 s3 = 10 金币", c132 != null && c132.Min == 10 && c132.Tag.Contains("金币"), c132 == null ? "null" : (c132.Tag + "/" + c132.Min));
        var c178 = SlotCost.Get(5008178, "s3");
        Check("cost 5008178 s3 = 5 金币", c178 != null && c178.Min == 5 && c178.Tag.Contains("金币"), c178 == null ? "null" : (c178.Tag + "/" + c178.Min));
        var c501 = SlotCost.Get(5001501, "s2");
        Check("cost 5001501 s2 = 1 金币", c501 != null && c501.Min == 1 && c501.Tag.Contains("金币"), c501 == null ? "null" : (c501.Tag + "/" + c501.Min));
        Check("cost none 5001501 s1", SlotCost.Get(5001501, "s1") == null);
        Check("cost none 5000100 s1", SlotCost.Get(5000100, "s1") == null);

        // 6) 读书映射表完整性
        Check("BookRites count = 122", BookRites.BookToRite.Count == 122, BookRites.BookToRite.Count.ToString());
        Check("BookRites sample 2000203 -> 5000012", BookRites.BookToRite.TryGetValue(2000203, out int r12) && r12 == 5000012);
        bool allValid = true;
        foreach (var kv in BookRites.BookToRite) { if (kv.Key <= 0 || kv.Value <= 0) { allValid = false; break; } }
        Check("BookRites all positive ids", allValid);
        try { Directory.Delete(dir, true); } catch { }
        Console.WriteLine(_fail == 0 ? "ALL PASS" : (_fail + " FAILURES"));
        return _fail == 0 ? 0 : 1;
    }
}