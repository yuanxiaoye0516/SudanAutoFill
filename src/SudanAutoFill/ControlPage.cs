using System;
using MelonLoader;
using SudanAutoFill.UI;

namespace SudanAutoFill;

/// <summary>控制页：F6 打开，用原生风格窗口列出所有功能开关（行定义在 ControlRows）。</summary>
internal static class ControlPage
{
    private static bool _openedOnce;

    internal static bool Visible => WindowKit.IsOpen;

    internal static void Toggle()
    {
        if (WindowKit.IsOpen) Close();
        else Open();
    }

    internal static void Open()
    {
        try
        {
            if (!_openedOnce)
            {
                _openedOnce = true;
                MelonLogger.Msg("[自动填充] 控制页框架已就位：将列出所有功能开关。");
            }
            WindowKit.Open("仪式自动填充 · 控制页", ControlRows.Build(SudanAutoFillMod.Cfg, () => { }));
        }
        catch (Exception e)
        {
            MelonLogger.Warning("[自动填充] 打开控制页失败：" + e);
        }
    }

    internal static void Close()
    {
        try { WindowKit.Close(); } catch { }
    }

    internal static void Tick() => WindowKit.Tick();
}