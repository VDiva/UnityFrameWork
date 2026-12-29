using System;
using System.IO;
using System.Linq;
using System.Reflection;
using FrameWork.Sdk;
using HybridCLR.Settings;
using Sirenix.OdinInspector;
using UnityEditor;
using UnityEngine;

namespace FrameWork.Editor.ControlCenter
{
    /// <summary>
    /// 控制台共享状态与操作执行上下文。所有轻量状态按需缓存，绝不在 OnGUI 每帧访问磁盘或计算基线哈希。
    /// </summary>
    internal sealed class ControlCenterContext
    {
        public const string WeChatConfigPath = "Assets/WX-WASM-SDK-V2/Editor/MiniGameConfig.asset";
        public const string DouYinConfigPath = "Assets/Editor/StarkBuilderSetting.asset";

        public string Target { get; private set; } = string.Empty;
        public string Channel { get; private set; } = string.Empty;
        public bool IsDebug { get; private set; }
        public bool IsRelease { get; private set; }
        public bool IsWx { get; private set; }
        public bool IsDy { get; private set; }
        public bool IsNormal { get; private set; }
        public bool HybridClrEnabled { get; private set; }
        public string ClientBuildId { get; private set; } = "(未生成)";
        public string HotUpdateDllSummary { get; private set; } = "(空)";

        // 抖音打包配置摘要（轻量读取一次并缓存）
        public string DouYinAppId { get; private set; } = "(未配置)";
        public string DouYinAdUnitId { get; private set; } = SdkMrg.DouYinRewardedVideoAdUnitId;
        public string DouYinWasmMemory { get; private set; } = "-";
        public string DouYinCdn { get; private set; } = "-";

        // 基线检测状态（仅点击按钮时计算）
        public bool BaselineChecked { get; private set; }
        public bool BaselineReusable { get; private set; }
        public string BaselineReason { get; private set; } = string.Empty;
        public string BaselineCheckedAt { get; private set; } = string.Empty;

        // 底部全局状态提示
        public string StatusMessage { get; private set; } = string.Empty;
        public InfoMessageType StatusType { get; private set; } = InfoMessageType.Info;

        public Action RequestRepaint;

        public void Refresh(bool invalidateBaseline = false)
        {
            var activeTarget = EditorUserBuildSettings.activeBuildTarget;
            if (Target != activeTarget.ToString() || Channel != FrameworkHotUpdateLayout.GetActiveChannel()) invalidateBaseline = true;
            Target = activeTarget.ToString();
            Channel = FrameworkHotUpdateLayout.GetActiveChannel();

            string defines = PlayerSettings.GetScriptingDefineSymbolsForGroup(BuildPipeline.GetBuildTargetGroup(activeTarget)) ?? string.Empty;
            string[] list = defines.Split(';');
            IsDebug = Array.Exists(list, d => d == "Debug");
            IsRelease = Array.Exists(list, d => d == "Release");
            IsWx = Channel == FrameworkHotUpdateLayout.ChannelWeChat;
            IsDy = Channel == FrameworkHotUpdateLayout.ChannelDouYin;
            IsNormal = activeTarget == BuildTarget.WebGL && !IsWx && !IsDy;

            HybridClrEnabled = HybridCLRSettings.instance != null && HybridCLRSettings.instance.enable;
            var boot = AssetDatabase.LoadAssetAtPath<FrameworkBootSettings>(FrameworkIntegrationEditor.BootSettingsPath);
            ClientBuildId = boot != null && !string.IsNullOrEmpty(boot.clientBuildId) ? boot.clientBuildId : "(未生成)";
            HotUpdateDllSummary = boot != null && boot.hotUpdateDlls != null && boot.hotUpdateDlls.Length > 0
                ? string.Join(", ", boot.hotUpdateDlls)
                : "(空)";

            RefreshDouYinSummary();

            if (invalidateBaseline)
            {
                BaselineChecked = false;
                BaselineReusable = false;
                BaselineReason = string.Empty;
                BaselineCheckedAt = string.Empty;
            }
        }

        private void RefreshDouYinSummary()
        {
            DouYinAdUnitId = string.IsNullOrEmpty(SdkMrg.DouYinRewardedVideoAdUnitId) ? "(未配置)" : SdkMrg.DouYinRewardedVideoAdUnitId;
            DouYinAppId = "(未找到 StarkBuilderSetting)";
            DouYinWasmMemory = "-";
            DouYinCdn = "-";

            var obj = AssetDatabase.LoadAssetAtPath<ScriptableObject>(DouYinConfigPath);
            if (obj == null) return;

            var so = new SerializedObject(obj);
            var appIdProp = so.FindProperty("webGL._appId") ?? so.FindProperty("_appId");
            if (appIdProp != null && !string.IsNullOrEmpty(appIdProp.stringValue))
                DouYinAppId = appIdProp.stringValue;

            var memProp = so.FindProperty("webGL.wasmMemorySize") ?? so.FindProperty("wasmMemorySize");
            if (memProp != null)
                DouYinWasmMemory = memProp.intValue + " MB";

            var cdnProp = so.FindProperty("webGL.CDN") ?? so.FindProperty("CDN");
            if (cdnProp != null && !string.IsNullOrEmpty(cdnProp.stringValue))
                DouYinCdn = cdnProp.stringValue;
        }

        public void CheckBaselineNow()
        {
            Refresh(invalidateBaseline: false);
            if (!HybridClrEnabled)
            {
                SetStatus("当前未开启 HybridCLR，无需检测客户端基线。", InfoMessageType.Info);
                return;
            }

            try
            {
                EditorUtility.DisplayProgressBar("检测客户端基线", "正在计算当前渠道 AOT 基线指纹...", 0.5f);
                BaselineReusable = FrameworkReleaseEditor.CanReuseClientBaseline(out string reason);
                BaselineReason = reason;
                BaselineChecked = true;
                BaselineCheckedAt = DateTime.Now.ToString("HH:mm:ss");
                SetStatus(BaselineReusable ? "基线检测通过：" + reason : "基线不可复用：" + reason,
                    BaselineReusable ? InfoMessageType.Info : InfoMessageType.Warning);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                BaselineChecked = true;
                BaselineReusable = false;
                BaselineReason = ex.Message;
                BaselineCheckedAt = DateTime.Now.ToString("HH:mm:ss");
                SetStatus("基线检测失败：" + ex.Message, InfoMessageType.Error);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                RequestRepaint?.Invoke();
            }
        }

        public void RunAction(string title, Action action)
        {
            string before = StatusMessage;
            try
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating || BuildPipeline.isBuildingPlayer || EditorApplication.isPlayingOrWillChangePlaymode)
                    throw new InvalidOperationException("请先停止播放并等待编辑器编译、导入和构建任务结束。");
                action?.Invoke();
                if (StatusMessage == before)
                    SetStatus("已完成：" + title, InfoMessageType.Info);
            }
            catch (OperationCanceledException ex)
            {
                SetStatus(ex.Message, InfoMessageType.Info);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                SetStatus($"{title} 失败：{ex.Message}", InfoMessageType.Error);
            }
            finally
            {
                Refresh(invalidateBaseline: true);
                RequestRepaint?.Invoke();
            }
        }

        public void InvokeWeChatExport(bool buildWebGL)
        {
            RunAction(buildWebGL ? "导出微信小游戏（完整构建）" : "转换微信小游戏", () =>
            {
                var coreType = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("WeChatWASM.WXConvertCore", false))
                    .FirstOrDefault(t => t != null);
                var method = coreType?.GetMethod("DoExport", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(bool) }, null);
                if (method == null)
                    throw new InvalidOperationException("未找到 WeChatWASM.WXConvertCore.DoExport，请确认已切换到「微信小游戏」并完成编译。");
                object result = method.Invoke(null, new object[] { buildWebGL });
                SetStatus($"微信小游戏导出结果：{result}", InfoMessageType.Info);
            });
        }

        public void InvokeStaticMethodByName(string typeNameOrSuffix, string methodName, string title)
        {
            RunAction(title, () =>
            {
                Type targetType = AppDomain.CurrentDomain.GetAssemblies()
                    .SelectMany(a =>
                    {
                        try { return a.GetTypes(); }
                        catch { return Array.Empty<Type>(); }
                    })
                    .FirstOrDefault(t => t.FullName == typeNameOrSuffix || t.Name == typeNameOrSuffix);
                var method = targetType?.GetMethod(methodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (method == null)
                    throw new InvalidOperationException($"未找到方法 {typeNameOrSuffix}.{methodName}。");
                method.Invoke(null, null);
            });
        }

        public void OpenPublishFolder()
        {
            var boot = AssetDatabase.LoadAssetAtPath<FrameworkBootSettings>(FrameworkIntegrationEditor.BootSettingsPath);
            string target = EditorUserBuildSettings.activeBuildTarget.ToString();
            string path = boot != null && !string.IsNullOrEmpty(boot.clientBuildId)
                ? Path.Combine("Publish", target, boot.clientBuildId)
                : "Publish";
            if (!Directory.Exists(path))
                path = Directory.Exists("Publish") ? "Publish" : Directory.GetCurrentDirectory();
            EditorUtility.RevealInFinder(Path.GetFullPath(path));
        }

        public void PingAsset(string assetPath)
        {
            var obj = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(assetPath);
            if (obj == null)
            {
                SetStatus("未找到资源：" + assetPath, InfoMessageType.Warning);
                return;
            }
            Selection.activeObject = obj;
            EditorGUIUtility.PingObject(obj);
            SetStatus("已定位：" + assetPath, InfoMessageType.Info);
        }

        public void TryExecuteMenu(string menuPath, string failHint)
        {
            if (EditorApplication.ExecuteMenuItem(menuPath))
                SetStatus("已执行：" + menuPath, InfoMessageType.Info);
            else
                SetStatus($"{failHint}（菜单：{menuPath}）", InfoMessageType.Warning);
        }

        public void TryExecuteAnyMenu(string[] menuPaths, string failHint)
        {
            for (int i = 0; i < menuPaths.Length; i++)
            {
                if (EditorApplication.ExecuteMenuItem(menuPaths[i]))
                {
                    SetStatus("已执行：" + menuPaths[i], InfoMessageType.Info);
                    return;
                }
            }
            SetStatus(failHint, InfoMessageType.Warning);
        }

        public void SetStatus(string message, InfoMessageType type)
        {
            StatusMessage = $"[{DateTime.Now:HH:mm:ss}] {message}";
            StatusType = type;
            RequestRepaint?.Invoke();
        }
    }
}
