extern alias GameAsm;
using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Il2CppTMPro;
using MelonLoader;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SudanAutoFill;

/// <summary>
/// 把「仪式自动填充」开关加进游戏原生「设置 → 其他设置」页：克隆该页已有的开关行、
/// 说明文字和分割线，保持游戏原有样式，不在游戏画面上另挂任何界面。
///
/// 关键点：游戏每个设置行的文字由 TextTranslate 组件在 Start 里按语言键重新赋值，
/// 直接克隆会把文字刷回原键名（曾经导致显示成第二个「数据收集」）。所以克隆后要先把
/// 克隆体上的 TextTranslate/ImageTranslate 组件拆掉，再写入我们的文字。
/// </summary>
internal static class SettingsIntegration
{
    private const string RowName = "SudanAutoFill_Row";
    private const string TipsName = "SudanAutoFill_Tips";
    private const string DividerName = "SudanAutoFill_Line";
    private const string RowLabel = "仪式自动填充：";
    private const string TipsText = "F7 试运行（只看会放谁）· F8 立即填充 · F9 开关自动填充。默认只放人物卡，道具和主角卡不自动放。";

    private static readonly List<UnityAction<bool>> Listeners = new List<UnityAction<bool>>();
    private static bool _warned;
    private static bool _foundLogged;

    /// <summary>由 OnUpdate 定期调用：设置面板打开时把我们的开关注入进去（幂等）。</summary>
    internal static void Poll()
    {
        var all = Resources.FindObjectsOfTypeAll<GameAsm::Il2Cpp.SettingsController>();
        foreach (var panel in all)
        {
            if (panel == null) continue;
            GameObject? go = panel.gameObject;
            if (go == null || !go.activeInHierarchy) continue;
            if (!_foundLogged)
            {
                _foundLogged = true;
                MelonLogger.Msg("[自动填充] 检测到设置面板打开（" + go.name + "）。");
            }
            EnsureRow(panel);
            return;
        }
    }

    private static void EnsureRow(GameAsm::Il2Cpp.SettingsController panel)
    {
        try
        {
            if (panel == null) return;
            Transform? root = panel.transform;
            if (root == null) return;

            Transform? template = FindTemplate(root);
            if (template == null)
            {
                MelonLogger.Warning("[自动填充] 没找到设置面板里的模板行（DataCollect），设置项没加上。");
                return;
            }
            Transform parent = template.parent;
            if (parent == null) return;

            Transform? existing = FindChild(parent, RowName);
            Toggle? toggle;
            if (existing != null)
            {
                toggle = ToggleOf(existing);
                ApplyTexts(existing);
            }
            else
            {
                toggle = CreateRow(template, parent, PathOf(template));
            }
            if (toggle != null) toggle.SetIsOnWithoutNotify(SudanAutoFillMod.Cfg.Enabled);
        }
        catch (Exception e)
        {
            if (!_warned)
            {
                _warned = true;
                MelonLogger.Warning("[自动填充] 设置项注入失败（之后不再提示）：" + e);
            }
        }
    }

    private static Toggle? CreateRow(Transform template, Transform parent, string where)
    {
        UnityEngine.Object created = UnityEngine.Object.Instantiate(template.gameObject, parent);
        GameObject? clone = created.TryCast<GameObject>();
        if (clone == null) return null;
        clone.name = RowName;
        clone.transform.SetAsLastSibling();

        // 先拆掉翻译组件，否则它们的 Start() 会把文字刷回原来的语言键（显示成「数据收集」）。
        StripTranslations(clone.transform);

        TMP_Text? label = clone.GetComponent<TMP_Text>();
        if (label != null) label.text = RowLabel;

        Toggle? toggle = ToggleOf(clone.transform);
        if (toggle != null)
        {
            UnityAction<bool> listener = new Action<bool>(OnToggleChanged);
            Listeners.Add(listener);
            toggle.onValueChanged.AddListener(listener);
        }

        Transform? tipsTemplate = FindChild(parent, "DataCollectTips");
        if (tipsTemplate != null)
        {
            UnityEngine.Object tipsObj = UnityEngine.Object.Instantiate(tipsTemplate.gameObject, parent);
            GameObject? tips = tipsObj.TryCast<GameObject>();
            if (tips != null)
            {
                tips.name = TipsName;
                tips.transform.SetAsLastSibling();
                StripTranslations(tips.transform);
                TMP_Text? tipsText = tips.GetComponent<TMP_Text>();
                if (tipsText != null) tipsText.text = TipsText;
            }
        }

        Transform? lineTemplate = FindChild(parent, "Line");
        if (lineTemplate != null)
        {
            UnityEngine.Object lineObj = UnityEngine.Object.Instantiate(lineTemplate.gameObject, parent);
            GameObject? line = lineObj.TryCast<GameObject>();
            if (line != null)
            {
                line.name = DividerName;
                line.transform.SetAsLastSibling();
            }
        }

        MelonLogger.Msg("[自动填充] 设置面板里加上了「仪式自动填充」开关（挂在 " + where + " 同一组）。");
        return toggle;
    }

    /// <summary>重新写一遍我们这一行和说明文字（防止游戏在语言切换/重开面板时覆盖）。</summary>
    private static void ApplyTexts(Transform row)
    {
        TMP_Text? label = row.GetComponent<TMP_Text>();
        if (label != null) label.text = RowLabel;

        Transform? parent = row.parent;
        if (parent == null) return;
        Transform? tips = FindChild(parent, TipsName);
        if (tips != null)
        {
            TMP_Text? tipsText = tips.GetComponent<TMP_Text>();
            if (tipsText != null) tipsText.text = TipsText;
        }
    }

    private static Toggle? ToggleOf(Transform node)
    {
        Transform? toggleChild = FindChild(node, "Toggle");
        return toggleChild != null ? toggleChild.GetComponent<Toggle>() : null;
    }

    private static void StripTranslations(Transform root)
    {
        if (root == null) return;
        Il2Cpp.TextTranslate? tt = root.GetComponent<Il2Cpp.TextTranslate>();
        if (tt != null) UnityEngine.Object.Destroy(tt);
        Il2Cpp.ImageTranslate? it = root.GetComponent<Il2Cpp.ImageTranslate>();
        if (it != null) UnityEngine.Object.Destroy(it);
        int count = root.childCount;
        for (int i = 0; i < count; i++) StripTranslations(root.GetChild(i));
    }

    private static void OnToggleChanged(bool on)
    {
        SudanAutoFillMod.Cfg.Enabled = on;
        SudanAutoFillMod.Cfg.Save();
        MelonLogger.Msg("[自动填充] 自动填充：" + (on ? "开" : "关"));
    }

    private static string PathOf(Transform t)
    {
        string path = t.name;
        Transform parent = t.parent;
        int guard = 0;
        while (parent != null && guard++ < 8)
        {
            path = parent.name + "/" + path;
            parent = parent.parent;
        }
        return path;
    }

    private static Transform? FindTemplate(Transform root)
    {
        foreach (Transform t in Descendants(root, 0))
        {
            if (t.name != "DataCollect") continue;
            if (ToggleOf(t) != null) return t;
        }
        return null;
    }

    private static Transform? FindChild(Transform parent, string name)
    {
        int count = parent.childCount;
        for (int i = 0; i < count; i++)
        {
            Transform child = parent.GetChild(i);
            if (child != null && child.name == name) return child;
        }
        return null;
    }

    private static IEnumerable<Transform> Descendants(Transform root, int depth)
    {
        if (root == null || depth > 12) yield break;
        int count = root.childCount;
        for (int i = 0; i < count; i++)
        {
            Transform child = root.GetChild(i);
            if (child == null) continue;
            yield return child;
            foreach (Transform sub in Descendants(child, depth + 1)) yield return sub;
        }
    }
}
