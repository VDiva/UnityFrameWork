using System;
using Sirenix.OdinInspector;
using UnityEditor;
using UnityEngine;

namespace FrameWork.Editor.ControlCenter
{
    /// <summary>热更新发布与客户端基线页。</summary>
    internal sealed class HotUpdatePublishPage
    {
        private readonly ControlCenterContext _ctx;

        public HotUpdatePublishPage(ControlCenterContext ctx)
        {
            _ctx = ctx;
            ReleaseVersion = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        }

        [TitleGroup("发布热更新版本", Subtitle = "编译热更 DLL + 构建 YooAsset 增量资源包至 Publish 目录")]
        [HorizontalGroup("发布热更新版本/Ver")]
        [LabelText("资源版本号"), LabelWidth(78)]
        [ShowInInspector]
        public string ReleaseVersion;

        [HorizontalGroup("发布热更新版本/Ver", Width = 96)]
        [Button("当前时间戳", Icon = SdfIconType.ArrowClockwise)]
        private void ResetTimestamp() => ReleaseVersion = DateTime.UtcNow.ToString("yyyyMMddHHmmss");

        [TitleGroup("发布热更新版本")]
        [PropertySpace(6)]
        [Button("立即发布热更新版本（编译 DLL + 构建资源）", ButtonSizes.Gigantic, Icon = SdfIconType.CloudArrowUpFill)]
        [GUIColor(0.55f, 0.90f, 0.65f)]
        private void PublishNow()
        {
            string version = string.IsNullOrWhiteSpace(ReleaseVersion)
                ? DateTime.UtcNow.ToString("yyyyMMddHHmmss")
                : ReleaseVersion.Trim();
            _ctx.RunAction($"发布热更新版本 {version}", () =>
            {
                var manifest = FrameworkReleaseEditor.Publish(version);
                ReleaseVersion = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
                _ctx.SetStatus(
                    $"发布完成：Publish/{manifest.platform}/{manifest.clientBuildId}/{manifest.packageName}（变更 {manifest.changedFiles.Count}/{manifest.files.Count} 个文件）",
                    InfoMessageType.Info);
            });
        }

        [TitleGroup("发布热更新版本")]
        [HorizontalGroup("发布热更新版本/Extra")]
        [Button("打开 Publish 目录", ButtonSizes.Medium, Icon = SdfIconType.Folder2Open)]
        private void OpenPublish() => _ctx.OpenPublishFolder();

        [HorizontalGroup("发布热更新版本/Extra")]
        [Button("打开独立发布窗口", ButtonSizes.Medium, Icon = SdfIconType.SendFill)]
        private void OpenLegacyWindow() => FrameworkReleaseEditor.OpenReleaseWindow();

        // ---------------- 客户端基线 ----------------

        [TitleGroup("客户端基线与 AOT", Subtitle = "每次重新生成基线都会分配全新 clientBuildId，防止影响线上旧包；切渠道自动恢复对应渠道基线")]
        [HorizontalGroup("客户端基线与 AOT/Row")]
        [Button("准备客户端基线（含 AOT）", ButtonSizes.Large, Icon = SdfIconType.CpuFill)]
        [GUIColor(0.68f, 0.85f, 1f)]
        private void PrepareClient() =>
            _ctx.RunAction("准备客户端基线（含 AOT）", FrameworkIntegrationEditor.PrepareClient);

        [HorizontalGroup("客户端基线与 AOT/Row")]
        [Button("强制重建基线（新 ClientBuildId）", ButtonSizes.Large, Icon = SdfIconType.ExclamationTriangleFill)]
        [GUIColor(1f, 0.78f, 0.62f)]
        private void ForcePrepareClient()
        {
            if (EditorUtility.DisplayDialog(
                    "确认强制重建基线",
                    "强制重建会重新生成 AOT 并分配全新的 clientBuildId（新 CDN 路径）。确定继续吗？",
                    "确定", "取消"))
            {
                _ctx.RunAction("强制重建客户端基线", FrameworkIntegrationEditor.ForcePrepareClient);
            }
        }

        [TitleGroup("客户端基线与 AOT")]
        [PropertySpace(4)]
        [HorizontalGroup("客户端基线与 AOT/Row2")]
        [Button("立即更换新 ClientBuildId（免重编 AOT）", ButtonSizes.Large, Icon = SdfIconType.ArrowClockwise)]
        [GUIColor(0.95f, 0.88f, 0.55f)]
        private void RotateClientId()
        {
            if (EditorUtility.DisplayDialog(
                    "确认更换新 ClientBuildId",
                    $"将为当前渠道（{_ctx.Channel}）立即分配一个新的 clientBuildId，并同步到当前渠道基线。\n\n变更后请重新打包客户端，并将热更资源发布到新 ID 目录。确定继续吗？",
                    "确定更换", "取消"))
            {
                _ctx.RunAction("更换新 ClientBuildId", () =>
                {
                    string newId = FrameworkReleaseEditor.RotateClientBuildId();
                    _ctx.SetStatus($"已更换新 ClientBuildId：{newId}（请重新导出安装包并发布热更到新目录）", InfoMessageType.Info);
                });
            }
        }

        [HorizontalGroup("客户端基线与 AOT/Row2")]
        [Button("无热更模式：换新 ID 并构建资源", ButtonSizes.Large)]
        private void PrepareNonHotUpdateClient() =>
            _ctx.RunAction("准备无热更客户端", FrameworkReleaseEditor.RegenerateClientBuildId);
    }

    /// <summary>HybridCLR 与 YooAsset 单步构建页。</summary>
    internal sealed class BuildStepsPage
    {
        private readonly ControlCenterContext _ctx;

        public BuildStepsPage(ControlCenterContext ctx) => _ctx = ctx;

        [TitleGroup("HybridCLR 单步工具", Subtitle = "通常用于排查或单独重编热更代码")]
        [HorizontalGroup("HybridCLR 单步工具/Row")]
        [Button("配置热更程序集与启动场景", ButtonSizes.Large, Icon = SdfIconType.GearFill)]
        private void ConfigureHybridClr() =>
            _ctx.RunAction("配置热更新程序集和启动场景", FrameworkIntegrationEditor.Configure);

        [HorizontalGroup("HybridCLR 单步工具/Row")]
        [Button("安装本地解释器", ButtonSizes.Large, Icon = SdfIconType.CpuFill)]
        private void InstallNative() =>
            _ctx.RunAction("安装项目本地解释器", FrameworkIntegrationEditor.InstallNative);

        [HorizontalGroup("HybridCLR 单步工具/Row")]
        [Button("编译并复制热更 DLL", ButtonSizes.Large, Icon = SdfIconType.FileEarmarkCodeFill)]
        [GUIColor(0.65f, 0.90f, 0.72f)]
        private void CompileHotUpdate() =>
            _ctx.RunAction("编译并复制热更新 DLL", FrameworkIntegrationEditor.CompileHotUpdate);

        [TitleGroup("YooAsset 资源单步工具", Subtitle = "资源索引、收集规则、构建与首包清理")]
        [HorizontalGroup("YooAsset 资源单步工具/Row1")]
        [Button("刷新资源索引", ButtonSizes.Large, Icon = SdfIconType.ArrowClockwise)]
        private void RefreshIndex() =>
            _ctx.RunAction("刷新资源索引", YooResourceEditor.RefreshResourceIndex);

        [HorizontalGroup("YooAsset 资源单步工具/Row1")]
        [Button("配置资源收集", ButtonSizes.Large, Icon = SdfIconType.Sliders)]
        private void ConfigureCollector() =>
            _ctx.RunAction("配置资源收集", YooResourceEditor.Configure);

        [TitleGroup("YooAsset 资源单步工具")]
        [HorizontalGroup("YooAsset 资源单步工具/Row2")]
        [Button("构建当前平台资源", ButtonSizes.Large, Icon = SdfIconType.Boxes)]
        [GUIColor(0.68f, 0.85f, 1f)]
        private void BuildResources() =>
            _ctx.RunAction("构建当前平台资源", YooResourceEditor.BuildResources);

        [HorizontalGroup("YooAsset 资源单步工具/Row2")]
        [Button("清理构建临时首包", ButtonSizes.Large, Icon = SdfIconType.Wrench)]
        private void CleanupBuiltin() =>
            _ctx.RunAction("清理构建临时首包", YooBuiltinBuildProcessor.Cleanup);
    }

    /// <summary>校验与诊断页。</summary>
    internal sealed class ValidationPage
    {
        private readonly ControlCenterContext _ctx;

        public ValidationPage(ControlCenterContext ctx) => _ctx = ctx;

        [TitleGroup("项目健康与热更边界检查", Subtitle = "发包与提审前推荐逐项跑一遍")]
        [Button("检查项目资源（Prefab 缺失脚本 / 重复地址 / 场景收集）", ButtonSizes.Large, Icon = SdfIconType.ShieldCheck)]
        private void ValidateResources() =>
            _ctx.RunAction("检查项目资源", FrameworkHotUpdateValidation.ValidateResources);

        [TitleGroup("项目健康与热更边界检查")]
        [Button("检查热更新边界（AOT 与 HotUpdate 依赖隔离）", ButtonSizes.Large, Icon = SdfIconType.LayersFill)]
        private void ValidateBoundary() =>
            _ctx.RunAction("检查热更新边界", FrameworkHotUpdateValidation.Run);

        [TitleGroup("项目健康与热更边界检查")]
        [HorizontalGroup("项目健康与热更边界检查/Row")]
        [Button("运行资源与启动检查", ButtonSizes.Large, Icon = SdfIconType.PlayFill)]
        private void ValidateStartup() =>
            _ctx.RunAction("运行资源与启动检查", FrameworkValidation.Run);

        [HorizontalGroup("项目健康与热更边界检查/Row")]
        [Button("快速验编当前平台 Player 脚本", ButtonSizes.Large, Icon = SdfIconType.TerminalFill)]
        [GUIColor(0.68f, 0.88f, 1f)]
        private void CompilePlayerScripts() =>
            _ctx.RunAction("编译当前平台 Player 脚本", PlayerScriptValidation.Validate);

        [TitleGroup("项目健康与热更边界检查")]
        [Button("运行寻路正确性与性能基准测试", ButtonSizes.Medium, Icon = SdfIconType.Speedometer2)]
        private void RunPathfindingBenchmark() =>
            _ctx.InvokeStaticMethodByName("PathfindingBenchmarkMenu", "RunVerificationAndBenchmark", "运行寻路基准测试");

        [TitleGroup("框架维护")]
        [HorizontalGroup("框架维护/Row")]
        [Button("初始化抽离框架", ButtonSizes.Medium, Icon = SdfIconType.Wrench)]
        private void SetupFramework() => _ctx.RunAction("初始化抽离框架", FrameworkSetup.Setup);

        [HorizontalGroup("框架维护/Row")]
        [Button("更新资源收集", ButtonSizes.Medium, Icon = SdfIconType.Boxes)]
        private void UpdateResource() => _ctx.RunAction("更新资源", YooResourceEditor.Configure);

        [HorizontalGroup("框架维护/Row")]
        [Button("刷新代码（重新编译）", ButtonSizes.Medium, Icon = SdfIconType.ArrowClockwise)]
        private void Recompile() => _ctx.RunAction("刷新代码", ABEditor.UpdateScript);
    }

    /// <summary>日常开发与辅助工具页。</summary>
    internal sealed class DevToolsPage
    {
        private readonly ControlCenterContext _ctx;

        public DevToolsPage(ControlCenterContext ctx) => _ctx = ctx;

        [TitleGroup("配置表与存档")]
        [HorizontalGroup("配置表与存档/Row")]
        [Button("生成所有配置表代码", ButtonSizes.Large, Icon = SdfIconType.FileEarmarkCodeFill)]
        [GUIColor(0.65f, 0.90f, 0.72f)]
        private void GenExcelCode() =>
            _ctx.RunAction("生成所有配置表代码", XlsxAssetPostprocessor.SpawnAllXlsx);

        [HorizontalGroup("配置表与存档/Row")]
        [Button("存档编辑 (PlayerPrefs)", ButtonSizes.Large, Icon = SdfIconType.Sliders)]
        private void OpenPlayerPrefs() =>
            _ctx.RunAction("打开存档编辑", PlayerPrefsEdidtor.OpenWindow);

        [TitleGroup("性能优化")]
        [HorizontalGroup("性能优化/Row")]
        [Button("打开资源优化面板", ButtonSizes.Large, Icon = SdfIconType.Speedometer2)]
        private void OpenAssetOptimizer() =>
            _ctx.RunAction("打开资源优化面板", AssetOptimizer.AssetOptimizeWindow.OpenWindow);

        [HorizontalGroup("性能优化/Row")]
        [Button("清理选中 TMP 字体动态缓存", ButtonSizes.Large, Icon = SdfIconType.Wrench)]
        private void ClearFontCache() =>
            _ctx.RunAction("清理选中 TMP 字体动态缓存", FontOptimizeEditor.OptimizeSelectedFont);

        [TitleGroup("视频打包工具")]
        [HorizontalGroup("视频打包工具/Row")]
        [Button("打包视频文件（普通目录）", ButtonSizes.Medium, Icon = SdfIconType.Film)]
        private void PackNormalVideo() =>
            _ctx.RunAction("打包视频文件（普通目录）", VideoEditor.CopyVideo);

        [HorizontalGroup("视频打包工具/Row")]
        [Button("打包视频文件（4K 目录）", ButtonSizes.Medium, Icon = SdfIconType.Film)]
        private void Pack4KVideo() =>
            _ctx.RunAction("打包视频文件（4K 目录）", VideoEditor.CopyVideo4k);
    }
}
