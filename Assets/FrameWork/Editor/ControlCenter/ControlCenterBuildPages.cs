using Sirenix.OdinInspector;
using UnityEditor;
using UnityEngine;

namespace FrameWork.Editor.ControlCenter
{
    /// <summary>总览与环境切换页。</summary>
    internal sealed class OverviewPage
    {
        private readonly ControlCenterContext _ctx;

        public OverviewPage(ControlCenterContext ctx) => _ctx = ctx;

        [TitleGroup("当前环境概览", Subtitle = "所有状态已缓存，不占用编辑器帧率", Alignment = TitleAlignments.Split)]
        [HorizontalGroup("当前环境概览/Row1"), LabelText("构建平台"), LabelWidth(72)]
        [ShowInInspector, DisplayAsString]
        private string Target => _ctx.Target;

        [HorizontalGroup("当前环境概览/Row1"), LabelText("当前渠道"), LabelWidth(72)]
        [ShowInInspector, DisplayAsString]
        private string Channel => _ctx.Channel;

        [HorizontalGroup("当前环境概览/Row2"), LabelText("版本环境"), LabelWidth(72)]
        [ShowInInspector, DisplayAsString]
        private string BuildMode => _ctx.IsRelease ? "正式版 (Release)" : _ctx.IsDebug ? "调试版 (Debug)" : "默认（未设宏）";

        [HorizontalGroup("当前环境概览/Row2"), LabelText("HybridCLR"), LabelWidth(72)]
        [ShowInInspector, DisplayAsString]
        private string HybridClrState => _ctx.HybridClrEnabled ? "已开启" : "未开启";

        [TitleGroup("当前环境概览")]
        [HorizontalGroup("当前环境概览/ClientIdRow")]
        [LabelText("ClientBuildId"), LabelWidth(92)]
        [ShowInInspector, DisplayAsString]
        private string ClientBuildId => _ctx.ClientBuildId;

        [HorizontalGroup("当前环境概览/ClientIdRow", Width = 110)]
        [Button("更换新 ID", Icon = SdfIconType.ArrowClockwise)]
        [GUIColor(0.95f, 0.88f, 0.55f)]
        private void RotateClientIdQuick()
        {
            if (EditorUtility.DisplayDialog(
                    "确认更换新 ClientBuildId",
                    $"将为当前渠道（{_ctx.Channel}）立即分配全新的 clientBuildId，避免影响线上旧包。确定继续吗？",
                    "确定更换", "取消"))
            {
                _ctx.RunAction("更换新 ClientBuildId", () =>
                {
                    string newId = FrameworkReleaseEditor.RotateClientBuildId();
                    _ctx.SetStatus($"已更换新 ClientBuildId：{newId}", InfoMessageType.Info);
                });
            }
        }

        [TitleGroup("当前环境概览"), LabelText("热更程序集"), LabelWidth(92)]
        [ShowInInspector, DisplayAsString]
        private string HotUpdateDlls => _ctx.HotUpdateDllSummary;

        // ---------------- 渠道切换 ----------------

        [TitleGroup("小游戏渠道切换", Subtitle = "切换前请在 Build Settings 选择 WebGL，并按需安装 SDK 和 Integrations/MiniGame 中的适配器")]
        [HorizontalGroup("小游戏渠道切换/Channels")]
        [Button("微信小游戏", ButtonSizes.Large, Icon = SdfIconType.ChatDotsFill)]
        [GUIColor(nameof(GetWeChatColor))]
        private void SwitchWeChat() =>
            _ctx.RunAction("切换到微信小游戏", () => WeChatMiniGameDefineMenu.SwitchToPlatform(WeChatMiniGameDefineMenu.WeChatDefine));

        [HorizontalGroup("小游戏渠道切换/Channels")]
        [Button("抖音小游戏", ButtonSizes.Large, Icon = SdfIconType.MusicNoteBeamed)]
        [GUIColor(nameof(GetDouYinColor))]
        private void SwitchDouYin() =>
            _ctx.RunAction("切换到抖音小游戏", () => WeChatMiniGameDefineMenu.SwitchToPlatform(WeChatMiniGameDefineMenu.DouYinDefine));

        [HorizontalGroup("小游戏渠道切换/Channels")]
        [Button("普通 WebGL / 编辑器", ButtonSizes.Large, Icon = SdfIconType.Globe)]
        [GUIColor(nameof(GetNormalColor))]
        private void SwitchNormal() =>
            _ctx.RunAction("切换到普通 WebGL", () => WeChatMiniGameDefineMenu.SwitchToPlatform(WeChatMiniGameDefineMenu.NormalDefine));

        [TitleGroup("版本宏切换", Subtitle = "Debug 与 Release 控制代码宏，资源地址由资源渠道配置和 FRAMEWORK_TEST 控制")]
        [HorizontalGroup("版本宏切换/Modes")]
        [Button("测试版 (Debug)", ButtonSizes.Medium, Icon = SdfIconType.BugFill)]
        [GUIColor(nameof(GetDebugColor))]
        private void SwitchDebug() => _ctx.RunAction("切换到测试版 (Debug)", GameModeEditor.Debug);

        [HorizontalGroup("版本宏切换/Modes")]
        [Button("正式版 (Release)", ButtonSizes.Medium, Icon = SdfIconType.CheckCircleFill)]
        [GUIColor(nameof(GetReleaseColor))]
        private void SwitchRelease() => _ctx.RunAction("切换到正式版 (Release)", GameModeEditor.Release);

        [TitleGroup("资源环境", Subtitle = "未配置玩家渠道查询服务时，使用 FRAMEWORK_TEST 选择测试或正式资源地址")]
        [HorizontalGroup("资源环境/Actions")]
        [Button("测试资源")]
        private void SelectTest() => _ctx.RunAction("切换至测试资源", FrameworkEnvironmentEditor.UseTest);

        [HorizontalGroup("资源环境/Actions")]
        [Button("正式资源")]
        private void SelectRelease() => _ctx.RunAction("切换至正式资源", FrameworkEnvironmentEditor.UseRelease);

        [HorizontalGroup("资源环境/Actions")]
        [Button("定位渠道配置")]
        private void SelectSettings() => FrameworkEnvironmentEditor.SelectSettings();

        // ---------------- 基线检测 ----------------

        [TitleGroup("客户端基线检测", Subtitle = "需扫描全工程文件哈希，仅点击下方按钮时按需执行")]
        [ShowIf(nameof(ShowBaselineNotChecked))]
        [InfoBox("尚未检测当前渠道基线。如需确认是否可直接发布热更新（复用当前底包），请点击「立即检测基线」。", InfoMessageType.None)]
        [ShowInInspector, HideLabel, DisplayAsString]
        private string BaselinePlaceholder => string.Empty;

        [TitleGroup("客户端基线检测")]
        [ShowIf(nameof(ShowBaselineOk))]
        [InfoBox("$BaselineStatusText", InfoMessageType.Info)]
        [ShowInInspector, HideLabel, DisplayAsString]
        private string BaselineOkAnchor => string.Empty;

        [TitleGroup("客户端基线检测")]
        [ShowIf(nameof(ShowBaselineWarn))]
        [InfoBox("$BaselineStatusText", InfoMessageType.Warning)]
        [ShowInInspector, HideLabel, DisplayAsString]
        private string BaselineWarnAnchor => string.Empty;

        [TitleGroup("客户端基线检测")]
        [HorizontalGroup("客户端基线检测/Actions")]
        [Button("立即检测当前渠道基线", ButtonSizes.Medium, Icon = SdfIconType.ShieldCheck)]
        [EnableIf(nameof(IsHybridClrEnabled))]
        private void CheckBaseline() => _ctx.CheckBaselineNow();

        [HorizontalGroup("客户端基线检测/Actions")]
        [Button("刷新环境状态", ButtonSizes.Medium, Icon = SdfIconType.ArrowClockwise)]
        private void RefreshStatus()
        {
            _ctx.Refresh(invalidateBaseline: true);
            _ctx.SetStatus("已刷新平台、渠道与配置缓存。", InfoMessageType.Info);
        }

        // ---------------- 常用快捷入口 ----------------

        [TitleGroup("常用快捷入口")]
        [HorizontalGroup("常用快捷入口/Row")]
        [Button("打开启动场景", ButtonSizes.Medium, Icon = SdfIconType.PlayFill)]
        private void OpenBootScene() => _ctx.RunAction("打开启动场景", FrameworkIntegrationEditor.OpenBootScene);

        [HorizontalGroup("常用快捷入口/Row")]
        [Button("打开 Publish 目录", ButtonSizes.Medium, Icon = SdfIconType.Folder2Open)]
        private void OpenPublish() => _ctx.OpenPublishFolder();

        [HorizontalGroup("常用快捷入口/Row")]
        [Button("定位 BootSettings", ButtonSizes.Medium, Icon = SdfIconType.GearFill)]
        private void PingBootSettings() => _ctx.PingAsset(FrameworkIntegrationEditor.BootSettingsPath);

        private bool IsHybridClrEnabled => _ctx.HybridClrEnabled;
        private bool ShowBaselineNotChecked => _ctx.HybridClrEnabled && !_ctx.BaselineChecked;
        private bool ShowBaselineOk => _ctx.HybridClrEnabled && _ctx.BaselineChecked && _ctx.BaselineReusable;
        private bool ShowBaselineWarn => _ctx.HybridClrEnabled && _ctx.BaselineChecked && !_ctx.BaselineReusable;
        private string BaselineStatusText => _ctx.BaselineReusable
            ? $"[{_ctx.BaselineCheckedAt}] 基线正常，可直接发布热更：{_ctx.BaselineReason}"
            : $"[{_ctx.BaselineCheckedAt}] 基线不可复用（需准备新基线）：{_ctx.BaselineReason}";

        private static readonly Color ActiveGreen = new Color(0.55f, 0.90f, 0.65f);
        private Color GetWeChatColor() => _ctx.IsWx ? ActiveGreen : Color.white;
        private Color GetDouYinColor() => _ctx.IsDy ? ActiveGreen : Color.white;
        private Color GetNormalColor() => _ctx.IsNormal ? ActiveGreen : Color.white;
        private Color GetDebugColor() => _ctx.IsDebug ? ActiveGreen : Color.white;
        private Color GetReleaseColor() => _ctx.IsRelease ? ActiveGreen : Color.white;
    }

    /// <summary>微信小游戏打包页。</summary>
    internal sealed class WeChatBuildPage
    {
        private readonly ControlCenterContext _ctx;

        public WeChatBuildPage(ControlCenterContext ctx) => _ctx = ctx;

        [ShowIf(nameof(NotWeChatMode))]
        [InfoBox("当前未处于「微信小游戏」宏环境。请先一键切换并等待编译完成，再执行微信打包导出。", InfoMessageType.Warning)]
        [Button("一键切换到微信小游戏环境", ButtonSizes.Large, Icon = SdfIconType.ChatDotsFill)]
        [GUIColor(1f, 0.88f, 0.55f)]
        private void QuickSwitchWeChat() =>
            _ctx.RunAction("切换到微信小游戏", () => WeChatMiniGameDefineMenu.SwitchToPlatform(WeChatMiniGameDefineMenu.WeChatDefine));

        [TitleGroup("一键导出微信小游戏", Subtitle = "基于 WX-WASM-SDK-V2")]
        [EnableIf(nameof(IsWeChatMode))]
        [Button("生成并导出微信小游戏（完整 WebGL 构建）", ButtonSizes.Gigantic, Icon = SdfIconType.BoxSeam)]
        [GUIColor(0.58f, 0.92f, 0.68f)]
        private void ExportFull() => _ctx.InvokeWeChatExport(buildWebGL: true);

        [TitleGroup("一键导出微信小游戏")]
        [EnableIf(nameof(IsWeChatMode))]
        [PropertySpace(6)]
        [Button("仅转换微信小游戏（跳过 WebGL 重编）", ButtonSizes.Large, Icon = SdfIconType.LightningChargeFill)]
        private void ExportConvertOnly() => _ctx.InvokeWeChatExport(buildWebGL: false);

        [TitleGroup("微信工具与配置")]
        [HorizontalGroup("微信工具与配置/Row")]
        [Button("打开微信转换面板", ButtonSizes.Medium, Icon = SdfIconType.Sliders)]
        private void OpenWeChatPanel() =>
            _ctx.TryExecuteMenu("微信小游戏 / 转换小游戏", "请先切换到「微信小游戏」并等待编译完成。");

        [HorizontalGroup("微信工具与配置/Row")]
        [Button("定位 MiniGameConfig", ButtonSizes.Medium, Icon = SdfIconType.GearFill)]
        private void PingConfig() => _ctx.PingAsset(ControlCenterContext.WeChatConfigPath);

        [HorizontalGroup("微信工具与配置/Row")]
        [Button("微信多包融合工具", ButtonSizes.Medium, Icon = SdfIconType.LayersFill)]
        private void OpenMultiPackage() =>
            _ctx.TryExecuteMenu("微信小游戏 / 多包融合工具", "请先切换到「微信小游戏」环境。");

        private bool IsWeChatMode => _ctx.IsWx;
        private bool NotWeChatMode => !_ctx.IsWx;
    }

    /// <summary>抖音小游戏打包页。</summary>
    internal sealed class DouYinBuildPage
    {
        private readonly ControlCenterContext _ctx;

        public DouYinBuildPage(ControlCenterContext ctx) => _ctx = ctx;

        [ShowIf(nameof(NotDouYinMode))]
        [InfoBox("当前未处于「抖音小游戏」宏环境。请先一键切换并等待编译完成，再执行抖音打包导出。", InfoMessageType.Warning)]
        [Button("一键切换到抖音小游戏环境", ButtonSizes.Large, Icon = SdfIconType.MusicNoteBeamed)]
        [GUIColor(1f, 0.88f, 0.55f)]
        private void QuickSwitchDouYin() =>
            _ctx.RunAction("切换到抖音小游戏", () => WeChatMiniGameDefineMenu.SwitchToPlatform(WeChatMiniGameDefineMenu.DouYinDefine));

        [TitleGroup("抖音打包配置摘要", Subtitle = "可在左侧「项目配置 / 抖音配置」直接编辑 StarkBuilderSetting")]
        [LabelText("AppID"), LabelWidth(96), ShowInInspector, DisplayAsString]
        private string AppId => _ctx.DouYinAppId;

        [TitleGroup("抖音打包配置摘要")]
        [LabelText("激励广告 ID"), LabelWidth(96), ShowInInspector, DisplayAsString]
        private string AdId => _ctx.DouYinAdUnitId;

        [TitleGroup("抖音打包配置摘要")]
        [LabelText("Wasm 内存"), LabelWidth(96), ShowInInspector, DisplayAsString]
        private string WasmMemory => _ctx.DouYinWasmMemory;

        [TitleGroup("抖音打包配置摘要")]
        [LabelText("CDN 地址"), LabelWidth(96), ShowInInspector, DisplayAsString]
        private string CdnUrl => _ctx.DouYinCdn;

        [TitleGroup("抖音构建与转换工具", Subtitle = "基于 ByteGame / TTSDK")]
        [Button("打开抖音 Build Tool（打包主面板）", ButtonSizes.Gigantic, Icon = SdfIconType.BoxSeam)]
        [GUIColor(0.58f, 0.85f, 1f)]
        private void OpenBuildTool() =>
            _ctx.TryExecuteAnyMenu(
                new[] { "ByteGame/TTSDK Tools/Build Tool", "ByteGame/ByteGame Develop Tools" },
                "未找到抖音构建菜单，请先切换到「抖音小游戏」并等待编译完成。");

        [TitleGroup("抖音构建与转换工具")]
        [PropertySpace(6)]
        [HorizontalGroup("抖音构建与转换工具/Row1")]
        [Button("ByteGame Develop Tools", ButtonSizes.Medium, Icon = SdfIconType.Sliders)]
        private void OpenDevelopTools() =>
            _ctx.TryExecuteMenu("ByteGame/ByteGame Develop Tools", "未找到 ByteGame Develop Tools 菜单。");

        [HorizontalGroup("抖音构建与转换工具/Row1")]
        [Button("定位 StarkBuilderSetting", ButtonSizes.Medium, Icon = SdfIconType.GearFill)]
        private void PingConfig() => _ctx.PingAsset(ControlCenterContext.DouYinConfigPath);

        [TitleGroup("抖音构建与转换工具")]
        [HorizontalGroup("抖音构建与转换工具/Row2")]
        [Button("抖音多包融合工具", ButtonSizes.Medium, Icon = SdfIconType.LayersFill)]
        private void OpenMultiPackage() =>
            _ctx.TryExecuteMenu("ByteGame/TTSDK Tools/多包融合工具", "请先切换到「抖音小游戏」环境。");

        [HorizontalGroup("抖音构建与转换工具/Row2")]
        [Button("TTSDK API UPDATE", ButtonSizes.Medium, Icon = SdfIconType.ArrowClockwise)]
        private void RunApiUpdate() =>
            _ctx.TryExecuteMenu("ByteGame/TTSDK API UPDATE", "请先切换到「抖音小游戏」环境。");

        private bool NotDouYinMode => !_ctx.IsDy;
    }

    /// <summary>Steam 平台打包页。</summary>
    internal sealed class SteamBuildPage
    {
        private readonly ControlCenterContext _ctx;

        public SteamBuildPage(ControlCenterContext ctx) => _ctx = ctx;

        [TitleGroup("Steam 打包与上传")]
        [InfoBox("用于 PC / Steam 版本的打包构建与上传到 Steamworks。", InfoMessageType.Info)]
        [Button("打开 Steam 打包上传面板", ButtonSizes.Gigantic, Icon = SdfIconType.Controller)]
        [GUIColor(0.68f, 0.82f, 1f)]
        private void OpenSteamWindow() =>
            _ctx.RunAction("打开 Steam 打包上传面板", SteamDeploy.SteamDeployWindow.OpenWindow);
    }
}
