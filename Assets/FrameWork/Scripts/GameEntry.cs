using Cysharp.Threading.Tasks;
using FrameWork;
using UnityEngine;

namespace HotUpdate
{
    /// <summary>游戏业务入口，可由内置 AOT 代码或热更新程序集调用。</summary>
    [Obfuz.ObfuzIgnore]
    [UnityEngine.Scripting.Preserve]
    public static class GameEntry
    {
        [UnityEngine.Scripting.Preserve]
        public static async UniTask Start()
        {
            FrameworkLauncher.ReportStartupProgress(0.36f, "加载配置表");
            await Config.InitializeAsync();
            FrameworkLauncher.ReportStartupProgress(0.68f, "初始化界面");
            await UiManager.InitAsync(new UiRoot());
            if (UiManager.GetCamera() == null)
                throw new System.InvalidOperationException("UI 根节点缺少 Camera。");
            Debug.Log("HotUpdate.GameEntry.Start：YooAsset + HybridCLR 启动成功。");
            FrameworkLauncher.MarkHotUpdateStarted();
            // 在这里初始化业务服务、网络连接和首个游戏场景。

        }
    }
}
