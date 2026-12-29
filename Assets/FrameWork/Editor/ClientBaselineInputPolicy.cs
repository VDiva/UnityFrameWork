using System;
using System.Collections.Generic;
using System.IO;

namespace FrameWork.Editor
{
    // 无 Unity 状态依赖，供指纹计算和发布边界回归检查共用。
    internal static class ClientBaselineInputPolicy
    {
        internal static bool Includes(string path, HashSet<string> hotSources, HashSet<string> hotDlls) =>
            Includes(path, hotSources, hotDlls, FrameworkHotUpdateLayout.GetActiveChannel());

        internal static bool Includes(string path, HashSet<string> hotSources, HashSet<string> hotDlls, string activeChannel)
        {
            const string dllRoot = "Assets/FrameWork/Asset/Dll/";
            path = path.Replace('\\', '/');
            if (path.Contains("/Editor/") || path.Contains("/Data~/") || path.Contains("/Samples~/")) return false;
            string asset = path.EndsWith(".meta", StringComparison.Ordinal) ? path.Substring(0, path.Length - 5) : path;
            if (hotSources.Contains(asset)) return false;

            // 微信/抖音热更新插件目录属于热更产物，不参与任何渠道的 AOT 客户端基线。
            if (asset.StartsWith("Assets/FrameWork/Platform/WeChat/", StringComparison.Ordinal) ||
                asset.StartsWith("Assets/FrameWork/Platform/DouYin/", StringComparison.Ordinal))
                return false;

            if (asset.StartsWith(dllRoot, StringComparison.Ordinal))
            {
                string relative = asset.Substring(dllRoot.Length);
                string fileName = Path.GetFileName(asset);
                // 所有热更新 DLL（主热更及各平台热更薄层）不参与 AOT 指纹。
                if (fileName.EndsWith(".dll.bytes", StringComparison.Ordinal) &&
                    hotDlls.Contains(fileName.Substring(0, fileName.Length - ".dll.bytes".Length)))
                    return false;
                if (relative.StartsWith("Platform_", StringComparison.Ordinal))
                    return false;

                // 分渠道 AOT 元数据目录：仅当前激活渠道的 Aot_<channel> 参与当前渠道基线，避免微信与抖音互相影响。
                if (relative.StartsWith("Aot_", StringComparison.Ordinal))
                {
                    string activePrefix = FrameworkHotUpdateLayout.GetAotDirectoryName(activeChannel) + "/";
                    if (!relative.StartsWith(activePrefix, StringComparison.Ordinal))
                        return false;
                }
            }

            string extension = Path.GetExtension(path);
            string assetExtension = Path.GetExtension(asset);
            bool native = path.Contains("/Plugins/") &&
                (assetExtension == ".jslib" || assetExtension == ".a" || assetExtension == ".so" ||
                 assetExtension == ".dylib" || assetExtension == ".cpp" || assetExtension == ".c" ||
                 assetExtension == ".h" || assetExtension == ".mm");
            return extension == ".cs" || extension == ".asmdef" || extension == ".dll" ||
                path.Contains("/Resources/") || path.StartsWith(dllRoot, StringComparison.Ordinal) || native ||
                path.EndsWith(".cs.meta", StringComparison.Ordinal) || path.EndsWith(".asmdef.meta", StringComparison.Ordinal) ||
                path.EndsWith(".dll.meta", StringComparison.Ordinal);
        }
    }
}
