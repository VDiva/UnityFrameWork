using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace FrameWork.Editor
{
    /// <summary>切换 WebGL Player 是否使用微信小游戏专用 SDK 分支。</summary>
    public static class WeChatMiniGameDefineMenu
    {
        internal const string WeChatDefine = "WX_MINIGAME_BUILD";
        internal const string DouYinDefine = "Dy_MINIGAME_BUILD";
        internal const string NormalDefine = "Webgl_MINIGAME_BUILD";

        internal static bool IsPlatformEnabled(string defineSymbol) => IsEnabled(defineSymbol);

        private static bool IsEnabled(string pt)
        {
            string defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.WebGL);
            return Array.Exists(defines.Split(';'), value => value == pt);
        }

        internal static void SwitchToPlatform(string pt)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                throw new InvalidOperationException("请先在 Build Settings 中切换到 WebGL。");
            if (pt != WeChatDefine && pt != DouYinDefine && pt != NormalDefine)
                throw new ArgumentOutOfRangeException(nameof(pt));
            string previousChannel = FrameworkHotUpdateLayout.GetActiveChannel();
            FrameworkHotUpdateLayout.ValidatePlatform(pt == WeChatDefine
                ? FrameworkHotUpdateLayout.ChannelWeChat
                : pt == DouYinDefine ? FrameworkHotUpdateLayout.ChannelDouYin : FrameworkHotUpdateLayout.ChannelDefault);

            string defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.WebGL);
            var values = new List<string>(defines.Split(';'));
            values.RemoveAll(x => string.IsNullOrWhiteSpace(x) || x == WeChatDefine || x == DouYinDefine || x == NormalDefine);
            values.Add(pt);

            PlayerSettings.SetScriptingDefineSymbols(
                NamedBuildTarget.WebGL, string.Join(";", values));
            FrameworkIntegrationEditor.SyncHotUpdateAssemblyDefinitions();
            if (previousChannel != FrameworkHotUpdateLayout.GetActiveChannel())
                FrameworkReleaseEditor.TryRestoreChannelBootSettings();
            AssetDatabase.Refresh();
            Debug.Log("开启平台:" + pt + $"（当前热更渠道：{FrameworkHotUpdateLayout.GetActiveChannel()}）");
        }
    }
}
