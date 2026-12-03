extern alias GameAsm;
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using Il2CppTMPro;
using SudanAutoFill.Api;

namespace SudanAutoFill;

public sealed class SudanAutoFillMod : MelonMod
{
    internal static SudanAutoFillMod? Instance;

    private static readonly List<(int Frame, Action Action)> Tasks = new List<(int, Action)>();
    private static bool _pollErrorLogged;
    private static bool _debugOpened;
    private static bool _autoLoaded;
    private static int _inSettlement;
    private static bool _debugRan;
    private static bool _debugInjected;
    private static bool _ngDumped;
    private static int _playerSeenFrame = -1;
    private static int _btnDumpFrame = -1;
    private static int _frame;
    private float _lastFill = -99f;
    private string _status = "ready";

    internal static AutoFillConfig Cfg = new AutoFillConfig();

    public override void OnInitializeMelon()
    {
        Instance = this;
        Cfg = AutoFillConfig.Load(out string? cfgError);
        if (cfgError != null)
        {
            LoggerInstance.Warning("[自动填充] 配置读取失败，已用默认值：" + cfgError);
        }

        PatchMethod(typeof(GameAsm::Il2Cpp.GameController), "OnBeginRound", nameof(OnDayPostfix), "天亮后自动填充");
        PatchMethod(typeof(GameAsm::Il2Cpp.GameController), "OnDayEnter", nameof(OnDayPostfix), "天亮后自动填充（备用入口）");
        PatchMethod(typeof(GameAsm::Il2Cpp.GameController), "AddRite", nameof(OnAddRitePostfix), "新仪式出现时自动填充");
        PatchSettlementGuard();

        LoggerInstance.Msg("[自动填充] 已加载：F6=控制页（框架）、F7=试运行、F8=立即填充、F9=开关自动填充；设置里也有开关。");
        LoggerInstance.Msg("[自动填充] 配置文件：" + AutoFillConfig.FilePath);
    }

    private void PatchSettlementGuard()
    {
        try
        {
            MethodInfo? target = AccessTools.Method(typeof(GameAsm::Il2Cpp.GameController), "Settlement");
            if (target == null)
            {
                LoggerInstance.Warning("[自动填充] 找不到 GameController.Settlement，结算保护不可用。");
                return;
            }
            HarmonyMethod pre = new HarmonyMethod(typeof(SudanAutoFillMod), nameof(OnSettlementPrefix), null);
            HarmonyMethod post = new HarmonyMethod(typeof(SudanAutoFillMod), nameof(OnSettlementPostfix), null);
            HarmonyInstance.Patch(target, pre, post);
        }
        catch (Exception e)
        {
            LoggerInstance.Warning("[自动填充] 结算保护安装失败：" + e.Message);
        }
    }

    private static void OnSettlementPrefix()
    {
        _inSettlement++;
    }

    private static void OnSettlementPostfix()
    {
        if (_inSettlement > 0) _inSettlement--;
    }

    private void PatchMethod(Type type, string method, string postfix, string what)
    {
        try
        {
            MethodInfo? target = AccessTools.Method(type, method);
            if (target == null)
            {
                LoggerInstance.Warning($"[自动填充] 找不到 {type.Name}.{method}，{what} 不可用（可能游戏更新了）。");
                return;
            }
            HarmonyMethod patch = new HarmonyMethod(typeof(SudanAutoFillMod), postfix, null);
            HarmonyInstance.Patch(target, null, patch);
        }
        catch (Exception e)
        {
            LoggerInstance.Error($"[自动填充] 装补丁失败（{what}）：{e}");
        }
    }

    private static void OnDayPostfix()
    {
        if (!Cfg.Enabled) return;
        // 先自动俺寻思（金币/情报），让仪式出现后走 AddRite 钩子自动排人。
        if (Cfg.FillAtDayStart || Cfg.AutoThinkGold || Cfg.AutoThinkIntel)
        {
            Schedule(60, () => { if (Cfg.Enabled) AutoThink.RunDaily(Cfg); });
        }
        Schedule(90, () => { if (Cfg.Enabled) FollowerThink.RunDaily(Cfg); });
        // 【4】读书：等普通仪式都填完后，用手牌剩余的人读书（最多等到 420 帧）
        Schedule(420, () => { if (Cfg.Enabled) ReadingAutomation.Run(Cfg); });
        if (!Cfg.FillAtDayStart) return;
        // 等游戏把手牌/新仪式都布置好再填；「苏丹的密语」的自动安排也会在这段时间先动。
        // 特殊偏好仪式（浴场/家业/权力游戏）尽量在游戏自动开始前填好
        Schedule(90, () => Instance?.Fill(false, "偏好早填"));
        Schedule(240, () => Instance?.Fill(false, "天亮"));
    }

    private static readonly HashSet<int> PreferenceRiteIds = new HashSet<int> { 5001501, 5000001, 5001001 };

    private static void OnAddRitePostfix()
    {
        if (!Cfg.Enabled || !Cfg.FillOnNewRite) return;
        int delay = 60;
        try
        {
            Player? p = Common.Player;
            if (p?.rites != null && p.rites.Count > 0)
            {
                Rite? r = p.rites[p.rites.Count - 1];
                if (r != null && PreferenceRiteIds.Contains(r.id)) delay = 20;
            }
        }
        catch { }
        Schedule(delay, () => Instance?.Fill(false, "新仪式"));
    }

    internal static void ScheduleInternal(int delay, Action action) => Schedule(delay, action);

    private static void Schedule(int delay, Action action)
    {
        int due = _frame + Math.Max(1, delay);
        Tasks.Add((due, action));
    }

    public override void OnUpdate()
    {
        _frame++;
        try { if (_playerSeenFrame < 0 && Common.Player != null) _playerSeenFrame = _frame; } catch { }
        if (Tasks.Count > 0) RunTasks();
        HandleHotkeys();
        if (_frame % 30 == 0)
        {
            try { if (Cfg.InjectSettingsRow) SettingsIntegration.Poll(); } catch (Exception e) { if (!_pollErrorLogged) { _pollErrorLogged = true; LoggerInstance.Warning("[自动填充] 设置项轮询出错：" + e); } }
            try { SideButton.Tick(); } catch { }
        }
        try { ControlPage.Tick(); } catch (Exception e) { if (!_pollErrorLogged) { _pollErrorLogged = true; LoggerInstance.Warning("[自动填充] 控制页 Tick 出错：" + e); } }
        // ---- 调试用（玩家不会触发）：UserData\SudanAutoFill 下放 flag 文件 ----
        if (!_autoLoaded && !HasPlayerSafe() && _frame > 240 && _frame % 120 == 0)
        {
            try
            {
                string ngFlag = System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-newgame.flag");
                if (System.IO.File.Exists(ngFlag))
                {
                    var starts2 = Resources.FindObjectsOfTypeAll<GameAsm::Il2Cpp.StartController>();
                    foreach (var sc in starts2)
                    {
                        if (sc == null || sc.gameObject == null || !sc.gameObject.activeInHierarchy) continue;
                        MelonLogger.Msg("[自动填充] DEBUG：自动开新游戏（新局手牌便于验证功能）。");
                        sc.OnNewGameInternal();
                        _autoLoaded = true;
                        break;
                    }
                }
            }
            catch (Exception e) { MelonLogger.Warning("[自动填充] DEBUG 开新游戏出错：" + e.Message); }
        }
        if (!_autoLoaded && !HasPlayerSafe() && _frame > 240 && _frame % 120 == 0)
        {
            try
            {
                string loadFlag = System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-autoload.flag");
                if (System.IO.File.Exists(loadFlag))
                {
                    var starts = Resources.FindObjectsOfTypeAll<GameAsm::Il2Cpp.StartController>();
                    if (starts.Length > 0)
                    {
                        MelonLogger.Msg("[自动填充] DEBUG：找到 StartController x" + starts.Length + "，自动读档。");
                        foreach (var sc in starts)
                        {
                            if (sc == null || sc.gameObject == null || !sc.gameObject.activeInHierarchy) continue;
                            sc.OnLoadGameInternal();
                            _autoLoaded = true;
                            break;
                        }
                    }
                }
            }
            catch (Exception e) { MelonLogger.Warning("[自动填充] DEBUG 自动读档出错：" + e.Message); }
        }
        if (!HasPlayerSafe() && _frame % 90 == 0)
        {
            try
            {
                string ngFlag = System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-newgame.flag");
                if (System.IO.File.Exists(ngFlag))
                {
                    UnityEngine.UI.Button[] btns = Resources.FindObjectsOfTypeAll<UnityEngine.UI.Button>();
                    for (int i = 0; i < btns.Length; i++)
                    {
                        UnityEngine.UI.Button b = btns[i];
                        if (b == null || b.gameObject == null || !b.gameObject.activeInHierarchy) continue;
                        string label = "";
                        try
                        {
                            var tmp = b.gameObject.GetComponentsInChildren<Il2CppTMPro.TMP_Text>(true);
                            if (tmp != null && tmp.Length > 0) label = tmp[0].text ?? "";
                        }
                        catch { }
                        if (_frame - _btnDumpFrame > 240 && label.Length > 0)
                        {
                            _btnDumpFrame = _frame;
                            MelonLogger.Msg("[自动填充] DEBUG：界面按钮：" + b.gameObject.name + " | " + label);
                        }
                        if (label.Contains("开始") || label.Contains("确定") || label.Contains("确认") || label.Contains("下一步") || label.Contains("启程") || label.Contains("新的征途") || label.Contains("跳过") || label.Contains("好的") || label.Contains("不用"))
                        {
                            _ngDumped = true;
                            MelonLogger.Msg("[自动填充] DEBUG：点击新游戏向导按钮：" + label);
                            b.onClick.Invoke();
                            break;
                        }
                    }
                    if (!_ngDumped) _ngDumped = true;
                }
            }
            catch (Exception e) { MelonLogger.Warning("[自动填充] DEBUG 新游戏向导点击出错：" + e.Message); }
        }

        // 调试：dump 新游戏界面上的所有文本/按钮（用于自动化向导）
        if (_frame % 120 == 0)
        {
            try
            {
                string ngFlag2 = System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-newgame.flag");
                if (System.IO.File.Exists(ngFlag2))
                {
                    string state = "player=false";
                    try
                    {
                        if (Common.Player != null)
                        {
                            int rc = Common.Player.rites != null ? Common.Player.rites.Count : -1;
                            int hc = -1;
                            try { var hh = PlayerExtensions.GetHandCards(Common.Player); hc = hh != null ? hh.Count : -1; } catch { }
                            state = "player=true round=" + Common.Player.round + " rites=" + rc + " hand=" + hc;
                        }
                    }
                    catch { }
                    MelonLogger.Msg("[自动填充] DEBUG：状态 " + state + "，界面文本开始");
                    Il2CppTMPro.TMP_Text[] texts = Resources.FindObjectsOfTypeAll<Il2CppTMPro.TMP_Text>();
                    int logged = 0;
                    foreach (Il2CppTMPro.TMP_Text tx in texts)
                    {
                        if (tx == null || tx.gameObject == null || !tx.gameObject.activeInHierarchy) continue;
                        string s = tx.text ?? "";
                        if (s.Length == 0) continue;
                        MelonLogger.Msg("   TXT " + tx.gameObject.name + " | " + s.Replace("\n", " / "));
                        if (++logged >= 40) break;
                    }
                    UnityEngine.UI.Button[] bs = Resources.FindObjectsOfTypeAll<UnityEngine.UI.Button>();
                    foreach (UnityEngine.UI.Button b2 in bs)
                    {
                        if (b2 == null || b2.gameObject == null || !b2.gameObject.activeInHierarchy) continue;
                        MelonLogger.Msg("   BTN " + b2.gameObject.name);
                    }
                    MelonLogger.Msg("[自动填充] DEBUG：界面文本结束");
                }
            }
            catch (Exception e) { MelonLogger.Warning("[自动填充] DEBUG dump 界面出错：" + e.Message); }
        }

        bool debugPlayerReady = false;
        int debugHand = 0;
        try
        {
            if (Common.Player != null)
            {
                int rc = Common.Player.rites != null ? Common.Player.rites.Count : 0;
                try { var hh = PlayerExtensions.GetHandCards(Common.Player); debugHand = hh != null ? hh.Count : 0; } catch { }
                if (rc > 0 || debugHand >= 20) debugPlayerReady = true;
            }
        }
        catch { }
        if (!_debugRan && debugPlayerReady && _playerSeenFrame > 0 && _frame - _playerSeenFrame > 600)
        {
            try
            {
                string runFlag = System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-run.flag");
                if (System.IO.File.Exists(runFlag))
                {
                    _debugRan = true;
                    string injectFlag = System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-inject.flag");
                    if (!_debugInjected && System.IO.File.Exists(injectFlag))
                    {
                        _debugInjected = true;
                        DebugInject();
                    }
                    MelonLogger.Msg("[自动填充] DEBUG：手动跑一次自动俺寻思/追随者/读书。");
                    Counters.Set(7000115, 0);
                    Counters.Set(7000116, 0);
                    Cfg.AutoThinkFollowers = true; // 调试：强制打开追随者俺寻思
                    Cfg.LogDetails = true;
                    bool prefOnly = System.IO.File.Exists(System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-open-pref.flag"))
                        || System.IO.File.Exists(System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-open-power.flag"));
                    if (prefOnly)
                    {
                        MelonLogger.Msg("[自动填充] DEBUG：偏好测试模式（跳过俺寻思/追随者，只测偏好与读书）。");
                    }
                    else
                    {
                        AutoThink.RunDaily(Cfg);
                        FollowerThink.RunDaily(Cfg);
                    }
                    ReadingAutomation.Run(Cfg);
                    string openPowerFlag = System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-open-power.flag");
                    string openPrefFlag = System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-open-pref.flag");
                    if (System.IO.File.Exists(openPowerFlag))
                    {
                        MelonLogger.Msg("[自动填充] DEBUG：直接开权力游戏仪式 5001001 => " + OperationRunner.OpenRite(5001001));
                    }
                    else if (System.IO.File.Exists(openPrefFlag))
                    {
                        int[] prefRites = { 5001501, 5000001, 5001001 };
                        foreach (int rid in prefRites)
                        {
                            bool okOpen = OperationRunner.OpenRite(rid);
                            MelonLogger.Msg("[自动填充] DEBUG：直接开偏好仪式 " + rid + " => " + okOpen);
                        }
                    }
                    else
                    {
                        string openFlag = System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-open-rites.flag");
                        if (System.IO.File.Exists(openFlag))
                        {
                            int[] extraRites = { 5001501, 5000001, 5001001, 5000100, 5000734, 5008178, 5008132, 5000105 };
                            foreach (int rid in extraRites)
                            {
                                bool okOpen = OperationRunner.OpenRite(rid);
                                MelonLogger.Msg("[自动填充] DEBUG：直接开仪式 " + rid + " => " + okOpen);
                            }
                        }
                    }
                    string openExtraFlag = System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-open-extra.flag");
                    if (System.IO.File.Exists(openExtraFlag))
                    {
                        int[] exRites = { 5000105, 5008132 };
                        foreach (int rid in exRites)
                        {
                            bool okOpen = OperationRunner.OpenRite(rid);
                            MelonLogger.Msg("[自动填充] DEBUG：直接开额外仪式 " + rid + " => " + okOpen);
                        }
                    }
                    ScheduleInternal(600, DebugDumpAndFill);
                }
            }
            catch (Exception e) { MelonLogger.Warning("[自动填充] DEBUG 运行出错：" + e); }
        }        if (!_debugOpened && _frame > 420)
        {
            try
            {
                string flag = System.IO.Path.Combine(MelonEnvironment.UserDataDirectory, "SudanAutoFill", "debug-open.flag");
                if (System.IO.File.Exists(flag))
                {
                    _debugOpened = true;
                    MelonLogger.Msg("[自动填充] DEBUG：检测到 debug-open.flag，自动打开控制页。");
                    ControlPage.Open();
                }
            }
            catch { }
        }
    }
    private void RunTasks()
    {
        for (int i = Tasks.Count - 1; i >= 0; i--)
        {
            if (Tasks[i].Frame > _frame) continue;
            Action action = Tasks[i].Action;
            Tasks.RemoveAt(i);
            try
            {
                action();
            }
            catch (Exception e)
            {
                LoggerInstance.Error("[自动填充] 延迟任务出错：" + e);
            }
        }
    }

    private void HandleHotkeys()
    {
        try
        {
            Keyboard? kb = Keyboard.current;
            if (kb == null) return;
            if (kb.f6Key.wasPressedThisFrame)
            {
                ControlPage.Toggle();
            }
            if (kb.f7Key.wasPressedThisFrame)
            {
                Schedule(1, () => Instance?.Fill(true, "试运行", true));
            }
            if (kb.f8Key.wasPressedThisFrame)
            {
                Schedule(1, () => Instance?.Fill(true, "手动"));
            }
            if (kb.f9Key.wasPressedThisFrame)
            {
                Cfg.Enabled = !Cfg.Enabled;
                Cfg.Save();
                _status = Cfg.Enabled ? "auto ON" : "auto OFF";
                LoggerInstance.Msg("[自动填充] 自动填充：" + (Cfg.Enabled ? "开" : "关"));
            }
        }
        catch (Exception e)
        {
            LoggerInstance.Warning("[自动填充] 读取键盘失败，热键不可用：" + e.Message);
        }
    }

    internal void Fill(bool manual, string reason, bool dryRun = false)
    {
        if (!manual && !Cfg.Enabled) return;
        float now = Time.realtimeSinceStartup;
        if (!dryRun && now - _lastFill < 1.0f) return; // 防止补丁连续触发时重复填充
        if (!dryRun && _inSettlement > 0)
        {
            // 游戏正在结算仪式时绝不改 rite.cards，等结算结束再补。
            Schedule(180, () => Instance?.Fill(manual, reason));
            return;
        }
        if (!dryRun && RitePanelOpen())
        {
            // 玩家正在看/拖拽某个仪式时先不动，等面板关掉再补。
            Schedule(180, () => Instance?.Fill(manual, reason));
            return;
        }
        _lastFill = now;
        try
        {
            FillReport report = RiteAutoFiller.FillAll(Cfg, dryRun);
            _status = report.Placed > 0
                ? $"{report.Placed} cards / {report.RitesTouched} rites" + (dryRun ? " (dry)" : string.Empty)
                : "nothing to fill";
            if (report.Placed > 0)
            {
                LoggerInstance.Msg($"[自动填充] {reason}：{report.Summary}" + (Cfg.LogDetails || dryRun ? "；" + report.Details : string.Empty));
            }
            else if (manual)
            {
                LoggerInstance.Msg($"[自动填充] {reason}：{report.Details}");
            }
        }
        catch (Exception e)
        {
            _status = "error";
            LoggerInstance.Error("[自动填充] 填充出错：" + e);
        }
    }

    private static void DebugInject()
    {
        try
        {
            Player? player = Common.Player;
            if (player == null) return;
            int bagValue = -1, bagPosValue = 0;
            try
            {
                Il2CppSystem.Collections.Generic.List<Card>? h0 = PlayerExtensions.GetHandCards(player);
                if (h0 != null && h0.Count > 0 && h0[0] != null)
                {
                    bagValue = h0[0].bag;
                    bagPosValue = h0[0].bagpos;
                }
                MelonLogger.Msg("[自动填充] DEBUG：手牌样本 bag=" + bagValue + " bagpos=" + bagPosValue);
            }
            catch { }
            int injected = 0;
            int[] ids = { 2000022, 2000014, 2000352, 2000019, 2000460, 2000459, 2000123, 2000203, 2000205, 2000434, 2000032, 2000033, 2000413, 2001138, 2000168, 2000024, 2000461 };
            foreach (int id in ids)
            {
                // 走游戏自己的 Operations「获得卡」路径，才会真正进入手牌
                bool ok = OperationRunner.Run("{\"card\":" + id + "}");
                MelonLogger.Msg("[自动填充] DEBUG：发卡 " + id + " => " + (ok ? "ok" : "fail"));
            }            // 直接塞进手牌：新局手牌 bag=0 + bagpos，AddCard 后手动摆位
            try
            {
                Il2CppSystem.Collections.Generic.List<Card>? handDirect = PlayerExtensions.GetHandCards(player);
                int nextPos = 500;
                int nextUid = 100000;
                if (player.cards != null)
                {
                    for (int i = 0; i < player.cards.Count; i++)
                    {
                        Card? hc = player.cards[i];
                        if (hc != null && hc.uid >= nextUid) nextUid = hc.uid + 1;
                    }
                }
                foreach (int id in ids)
                {
                    bool already = false;
                    if (handDirect != null)
                    {
                        for (int i = 0; i < handDirect.Count; i++)
                        {
                            Card? h = handDirect[i];
                            if (h != null && h.id == id) { already = true; break; }
                        }
                    }
                    if (already) continue;
                    Card? c = PlayerExtensions.AddCard(player, id, false, false);
                    bool usedFallback = false;
                    if (c == null)
                    {
                        c = OperationRunner.NewCard(id, nextUid++);
                        usedFallback = true;
                        if (c != null)
                        {
                            try { if (player.cards != null) player.cards.Add(c); } catch { }
                            try { GameAsm::Il2Cpp.GameController.Inst?.AddCard(c, true); } catch { }
                        }
                    }
                    MelonLogger.Msg("[自动填充] DEBUG：补卡 " + id + " => " + (c == null ? "null" : ("uid=" + c.uid + (usedFallback ? " (json)" : " (api)"))));
                    if (c == null) continue;
                    c.bag = 0;
                    c.bagpos = nextPos++;
                    bool inPc = false;
                    if (player.cards != null)
                    {
                        for (int i = 0; i < player.cards.Count; i++)
                        {
                            Card? h = player.cards[i];
                            if (h != null && h.uid == c.uid) { inPc = true; break; }
                        }
                        if (!inPc) player.cards.Add(c);
                    }
                    try { GameAsm::Il2Cpp.GameController.Inst?.AddCard(c, true); } catch { }
                }
                Cards.RefreshHand();
                int found = 0;
                Il2CppSystem.Collections.Generic.List<Card>? h2 = PlayerExtensions.GetHandCards(player);
                if (h2 != null)
                {
                    for (int i = 0; i < h2.Count; i++)
                    {
                        Card? h = h2[i];
                        if (h == null) continue;
                        if (Array.IndexOf(ids, h.id) >= 0) found++;
                    }
                }
                string hitIds = "";
                if (h2 != null) { for (int i = 0; i < h2.Count; i++) { Card? h = h2[i]; if (h != null && Array.IndexOf(ids, h.id) >= 0) hitIds += " " + h.id; } }
                MelonLogger.Msg("[自动填充] DEBUG：直接手牌注入完成，手牌命中目标卡 " + found + "/" + ids.Length + "：" + hitIds);
            }
            catch (Exception e) { MelonLogger.Warning("[自动填充] DEBUG 直接手牌注入失败：" + e.Message); }

            // 给热娜/哈桑加灵感，方便测阈值触发
            Il2CppSystem.Collections.Generic.List<Card>? handForTags = PlayerExtensions.GetHandCards(player);
            if (handForTags != null)
            {
                for (int i = 0; i < handForTags.Count; i++)
                {
                    Card? c = handForTags[i];
                    if (c == null) continue;
                    if (c.id == 2000019 || c.id == 2000460)
                    {
                        try { CardExtensions.AddTag(c, "inspiration", 12); } catch { }
                    }
                }
            }
            Cards.RefreshHand();
            int ownedCount = player.cards != null ? player.cards.Count : 0;
            int handCount = 0;
            try { Il2CppSystem.Collections.Generic.List<Card>? hh = PlayerExtensions.GetHandCards(player); handCount = hh != null ? hh.Count : 0; } catch { }
            MelonLogger.Msg("[自动填充] DEBUG：已注入测试卡（拜铃耶/哈比卜/玛希尔/热娜/哈桑/马尔基娜/鲁梅拉/两本书），owned=" + ownedCount + "，GetHandCards=" + handCount + "。");
        }
        catch (Exception e) { MelonLogger.Warning("[自动填充] DEBUG 注入失败：" + e); }
    }

    private static void DebugDumpAndFill()
    {
        try
        {
            Player? player = Common.Player;
            if (player?.rites == null) return;
            MelonLogger.Msg("[自动填充] DEBUG：场上仪式 " + player.rites.Count + " 个：");
            for (int i = 0; i < player.rites.Count; i++)
            {
                Rite? r = player.rites[i];
                if (r != null) MelonLogger.Msg("   - " + RiteAutoFiller.RiteName(r) + " (" + r.id + ") start=" + r.start);
            }
            Instance?.Fill(true, "DEBUG");
        }
        catch (Exception e) { MelonLogger.Warning("[自动填充] DEBUG dump/fill 出错：" + e); }
    }
    private static bool HasPlayerSafe()
    {
        try { return Common.Player != null; } catch { return false; }
    }

    private static bool RitePanelOpen()
    {
        try
        {
            foreach (GameAsm::Il2Cpp.RitePanelShowController panel in Resources.FindObjectsOfTypeAll<GameAsm::Il2Cpp.RitePanelShowController>())
            {
                if (panel != null && panel.isActiveAndEnabled) return true;
            }
        }
        catch
        {
            // 检查失败就当作没打开，继续填充。
        }
        return false;
    }
}
