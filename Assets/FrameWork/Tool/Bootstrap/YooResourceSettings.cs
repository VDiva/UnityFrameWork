using Sirenix.OdinInspector;
using UnityEngine;

namespace FrameWork
{
    public enum YooPlayerMode { Offline, Host }

    [CreateAssetMenu(fileName = "YooResourceSettings", menuName = "FrameWork/YooAsset 资源配置")]
    [UnityEngine.Scripting.APIUpdating.MovedFrom(true, null, "FrameWork.Runtime", null)]
    public sealed class YooResourceSettings : ScriptableObject
    {
        [LabelText("资源包名称")] public string packageName = "DefaultPackage";
        [LabelText("编辑器模拟模式")] public bool editorSimulate = true;
        [LabelText("运行模式")] public YooPlayerMode playerMode = YooPlayerMode.Offline;
        [Tooltip("可选。Host 模式下在加载资源前查询 /api/bootstrap/access。留空按 FRAMEWORK_TEST 选择资源环境。")]
        [LabelText("渠道查询地址")] public string playerAccessServerUrl = "";
        [Tooltip("正式环境资源完整 URL，支持 {platform}、{client}、{package}。")]
        [LabelText("正式资源地址")] public string remoteUrl = "";
        [LabelText("正式备用资源地址")] public string fallbackRemoteUrl = "";
        [Tooltip("体验服或 FRAMEWORK_TEST 使用的测试环境资源 URL，留空会报错。")]
        [LabelText("测试资源地址")] public string testRemoteUrl = "";
        [LabelText("测试备用资源地址")] public string testFallbackRemoteUrl = "";

        public static string EnvironmentName => PlayerAccessBootstrap.IsTrialServer ? "测试" : "正式";
        public string ActiveRemoteUrl => PlayerAccessBootstrap.IsTrialServer ? testRemoteUrl : remoteUrl;
        public string ActiveFallbackRemoteUrl => PlayerAccessBootstrap.IsTrialServer ? testFallbackRemoteUrl : fallbackRemoteUrl;
        [Tooltip("留空时向文件系统请求包版本。")]
        [LabelText("固定资源版本")] public string packageVersion = "";
        [LabelText("超时时间（秒）")] [Min(1)] public int timeoutSeconds = 60;
        [LabelText("并发下载数")] [Min(1)] public int downloadConcurrency = 8;
        [LabelText("下载重试次数")] [Min(0)] public int downloadRetryCount = 3;
    }
}
