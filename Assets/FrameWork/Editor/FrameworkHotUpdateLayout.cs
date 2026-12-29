using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HybridCLR;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Compilation;
using UnityEditorInternal;
using UnityEngine;

namespace FrameWork.Editor
{
    internal static class FrameworkHotUpdateLayout
    {
        internal const string HotUpdateAsmdefPath = "Assets/FrameWork/HotUpdate.asmdef";
        internal const string WeChatAsmdefPath = "Assets/FrameWork/Platform/WeChat/HotUpdate.WeChat.asmdef";
        internal const string DouYinAsmdefPath = "Assets/FrameWork/Platform/DouYin/HotUpdate.DouYin.asmdef";

        internal const string ChannelWeChat = "WeChat";
        internal const string ChannelDouYin = "DouYin";
        internal const string ChannelDefault = "Default";

        internal static readonly string[] KnownHotUpdateAssemblyNames =
        {
            "HotUpdate",
            "HotUpdate.WeChat",
            "HotUpdate.DouYin"
        };

        internal static string GetActiveChannel()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                return ChannelDefault;

            string defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.WebGL);
            if (string.IsNullOrEmpty(defines))
                return ChannelDefault;

            string[] parts = defines.Split(';');
            bool wx = parts.Contains(WeChatMiniGameDefineMenu.WeChatDefine);
            bool dy = parts.Contains(WeChatMiniGameDefineMenu.DouYinDefine);
            if (wx && !dy) return ChannelWeChat;
            if (dy && !wx) return ChannelDouYin;
            return ChannelDefault;
        }

        internal static string GetAotDirectoryName(string channel) =>
            $"Aot_{(string.IsNullOrWhiteSpace(channel) ? ChannelDefault : channel)}";

        internal static string GetAotAssetPrefix(string channel) =>
            $"Aot_{(string.IsNullOrWhiteSpace(channel) ? ChannelDefault : channel)}__";

        internal static string GetHotUpdateDllRelativePath(string dllFileName)
        {
            if (string.Equals(dllFileName, "HotUpdate.WeChat.dll", StringComparison.Ordinal))
                return "Platform_WeChat/HotUpdate.WeChat.dll.bytes";
            if (string.Equals(dllFileName, "HotUpdate.DouYin.dll", StringComparison.Ordinal))
                return "Platform_DouYin/HotUpdate.DouYin.dll.bytes";
            return dllFileName + ".bytes";
        }

        internal static string ResolveAotMetadataFilePath(string dllAddressOrName, string channel)
        {
            string normalized = dllAddressOrName.EndsWith(".bytes", StringComparison.OrdinalIgnoreCase)
                ? dllAddressOrName
                : dllAddressOrName + ".bytes";
            string prefix = GetAotAssetPrefix(channel);
            if (normalized.StartsWith(prefix, StringComparison.Ordinal))
                return Path.Combine(FrameworkIntegrationEditor.DllDirectory, GetAotDirectoryName(channel), normalized).Replace('\\', '/');

            // 兼容跨渠道前缀或历史根目录文件
            if (normalized.StartsWith("Aot_", StringComparison.Ordinal))
            {
                int sep = normalized.IndexOf("__", StringComparison.Ordinal);
                if (sep > 0)
                {
                    string dir = normalized.Substring(0, sep);
                    return Path.Combine(FrameworkIntegrationEditor.DllDirectory, dir, normalized).Replace('\\', '/');
                }
            }
            return Path.Combine(FrameworkIntegrationEditor.DllDirectory, normalized).Replace('\\', '/');
        }

        [Serializable]
        private sealed class Definition
        {
            public string[] references = Array.Empty<string>();
        }

        // 在修改 WebGL 宏之前检查 SDK，普通 WebGL 与桌面项目无需安装小游戏 SDK。
        internal static AssemblyDefinitionAsset ValidatePlatform(string channel)
        {
            if (channel == ChannelDefault) return null;
            string path = channel == ChannelWeChat ? WeChatAsmdefPath : DouYinAsmdefPath;
            var asset = AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(path);
            if (asset == null)
                throw new InvalidOperationException($"请先从 Integrations/MiniGame/Platform 安装 {channel} 适配器，缺少 {path}。");

            var sdk = channel == ChannelWeChat ? "Wx" : "com.bytedance.ttsdk.ref";
            const string bootstrapPath = "Assets/FrameWork/Tool/Bootstrap/FrameWork.Bootstrap.asmdef";
            var bootstrap = JsonUtility.FromJson<Definition>(File.ReadAllText(bootstrapPath));
            string sdkPath = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(sdk);
            if (string.IsNullOrEmpty(sdkPath))
                throw new InvalidOperationException($"请先安装 {channel} SDK，缺少程序集 {sdk}。");
            bool References(Definition definition, string name) =>
                definition.references.Any(reference => reference == name ||
                    (reference.StartsWith("GUID:", StringComparison.Ordinal) &&
                     AssetDatabase.GUIDToAssetPath(reference.Substring(5)) == sdkPath));
            if (!References(bootstrap, sdk) || !References(JsonUtility.FromJson<Definition>(asset.text), sdk))
                throw new InvalidOperationException($"请先在 FrameWork.Bootstrap 和 HotUpdate.{channel} 的 asmdef 中添加 {sdk} 引用。");
            if (channel == ChannelWeChat)
            {
                var runtime = Path.GetDirectoryName(sdkPath);
                if (!File.Exists(Path.Combine(runtime, "WXAdSkipCardBridge.cs")) ||
                    !File.Exists(Path.Combine(runtime, "Plugins/WXAdSkipCard.jslib")))
                    throw new InvalidOperationException("请将 Integrations/MiniGame/WX-WASM-SDK-V2/Runtime 中的畅玩卡桥接文件放入微信 SDK 的 Runtime 目录。");
            }
            if (channel == ChannelDouYin)
                foreach (string name in new[] { "TTLitJson", "TTWebGL" })
                    if (string.IsNullOrEmpty(CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(name)))
                        throw new InvalidOperationException($"抖音 SDK 不完整，缺少程序集 {name}。");
            return asset;
        }

        internal static AssemblyDefinitionAsset[] GetActiveHotUpdateAsmdefs()
        {
            var list = new List<AssemblyDefinitionAsset>(2);
            var main = AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(HotUpdateAsmdefPath);
            if (main == null)
                throw new InvalidOperationException("HotUpdate.asmdef 尚未导入，请等 Unity 编译完成。");
            list.Add(main);

            if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL &&
                WeChatMiniGameDefineMenu.IsPlatformEnabled(WeChatMiniGameDefineMenu.WeChatDefine) &&
                WeChatMiniGameDefineMenu.IsPlatformEnabled(WeChatMiniGameDefineMenu.DouYinDefine))
                throw new InvalidOperationException("微信和抖音的宏不能同时开启，请在控制台重新选择渠道。");
            var platform = ValidatePlatform(GetActiveChannel());
            if (platform != null) list.Add(platform);
            return list.ToArray();
        }

        internal static HashSet<string> AssemblyNames() => new HashSet<string>(
            SettingsUtil.HotUpdateAssemblyNamesExcludePreserved.Concat(KnownHotUpdateAssemblyNames),
            StringComparer.Ordinal);

        internal static HashSet<string> SourceFiles()
        {
            var names = AssemblyNames();
            var result = new HashSet<string>(CompilationPipeline.GetAssemblies(AssembliesType.Player)
                .Where(a => names.Contains(a.name)).SelectMany(a => a.sourceFiles)
                .Select(p => p.Replace('\\', '/')), StringComparer.Ordinal);

            // 非当前激活渠道的平台热更目录不会被 CompilationPipeline 编译，仍需明确排除在 AOT 基线之外。
            foreach (string dir in new[] { "Assets/FrameWork/Platform/WeChat", "Assets/FrameWork/Platform/DouYin" })
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string file in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    string normalized = file.Replace('\\', '/');
                    if (!normalized.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                        result.Add(normalized);
                }
            }
            return result;
        }

        internal static void ValidateBootScene()
        {
            var sources = SourceFiles();
            var businessDependencies = AssetDatabase.GetDependencies(FrameworkIntegrationEditor.BootScenePath, true)
                .Where(sources.Contains).ToArray();
            if (businessDependencies.Length != 0)
                throw new InvalidOperationException("启动场景或其预制体不能挂载热更新脚本，请在 DLL 加载后创建业务组件：\n" +
                    string.Join("\n", businessDependencies));
        }

        // 先加载被依赖程序集，不能依赖 HybridCLR 配置列表中的偶然顺序。
        internal static string[] OrderedDlls()
        {
            var assemblies = CompilationPipeline.GetAssemblies(AssembliesType.Player).ToDictionary(a => a.name);
            var names = new HashSet<string>(SettingsUtil.HotUpdateAssemblyNamesExcludePreserved, StringComparer.Ordinal);
            foreach (string name in names)
                if (KnownHotUpdateAssemblyNames.Contains(name) && !assemblies.ContainsKey(name))
                    throw new InvalidOperationException($"当前平台未编译 {name}，请检查渠道宏和 SDK 引用。");
            foreach (var assembly in assemblies.Values.Where(a => !names.Contains(a.name)))
                foreach (var reference in assembly.assemblyReferences)
                    if (names.Contains(reference.name))
                        throw new InvalidOperationException($"AOT 程序集 {assembly.name} 引用了热更新程序集 {reference.name}，请先调整依赖。");
            var result = new List<string>();
            var visited = new HashSet<string>();
            var visiting = new HashSet<string>();
            void Visit(string name)
            {
                if (visited.Contains(name)) return;
                if (!visiting.Add(name)) throw new InvalidOperationException("热更新程序集存在循环依赖：" + name);
                if (assemblies.TryGetValue(name, out var assembly))
                    foreach (var dependency in assembly.assemblyReferences.Where(a => names.Contains(a.name)).OrderBy(a => a.name))
                        Visit(dependency.name);
                visiting.Remove(name);
                visited.Add(name);
                result.Add(name + ".dll");
            }
            foreach (string name in names.OrderBy(n => n, StringComparer.Ordinal)) Visit(name);
            return result.ToArray();
        }
    }
}
