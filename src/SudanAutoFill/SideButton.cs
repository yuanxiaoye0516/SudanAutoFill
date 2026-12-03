using System;
using MelonLoader;
using UnityEngine;

namespace SudanAutoFill;

/// <summary>
/// 主界面右侧入口按钮框架（版本B：独立版）。
///
/// 计划（下一步实现，参考「苏丹的密语」AutoArrangeButton 的做法）：
///  - 游戏主界面就绪后，在右侧 UI 区域创建一个原生样式的圆形/矩形按钮（复用游戏字体与图标素材）；
///  - 点击调用 ControlPage.Toggle() 打开调控页面；
///  - 游戏里没有存档/不在对局时隐藏。
///
/// 当前阶段只搭接口，等具体交互需求确认后填实现。
/// </summary>
internal static class SideButton
{
    private static int _frame;
    private static bool _warned;

    internal static void Tick()
    {
        // 每 30 帧检查一次，避免每帧开销。
        if (++_frame % 30 != 0) return;
        try
        {
            // TODO: 找到主界面 Canvas 后创建按钮。目前先只检查游戏是否就绪。
            bool ready = Il2Cpp.Common.Player != null;
            if (!ready) return;
        }
        catch (Exception e)
        {
            if (!_warned)
            {
                _warned = true;
                MelonLogger.Warning("[自动填充] 侧边入口检查失败：" + e.Message);
            }
        }
    }
}
