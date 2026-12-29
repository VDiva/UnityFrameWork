using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using YooAsset.Editor;

namespace FrameWork.Editor
{
    [DisplayName("当前渠道的 DLL 与 AOT 元数据")]
    public sealed class ActiveChannelDllFilter : IAssetFilterRule
    {
        public string FindAssetType => EAssetFilterType.All.ToString();
        public bool IsCollectAsset(AssetFilterRuleData data) =>
            Includes(data.AssetPath, FrameworkHotUpdateLayout.GetActiveChannel());

        internal static bool Includes(string path, string channel)
        {
            const string root = FrameworkIntegrationEditor.DllDirectory + "/";
            if (!path.StartsWith(root, StringComparison.Ordinal)) return true;
            string relative = path.Substring(root.Length);
            if (relative.StartsWith("Platform_", StringComparison.Ordinal))
                return relative.StartsWith("Platform_" + channel + "/", StringComparison.Ordinal);
            if (relative.StartsWith("Aot_", StringComparison.Ordinal))
                return relative.StartsWith(FrameworkHotUpdateLayout.GetAotDirectoryName(channel) + "/", StringComparison.Ordinal);
            return true; // 兼容旧版根目录 DLL
        }
    }

    // Keep short addresses for existing calls, while duplicate decorative assets use full paths.
    public sealed class GameResourceAddressRule : IAddressRule
    {
        private static Dictionary<string, string> _primary;
        public static void Reset() => _primary = null;

        private static IEnumerable<string> GetResourcePaths()
        {
            string channel = FrameworkHotUpdateLayout.GetActiveChannel();
            return AssetDatabase.FindAssets("", new[] { ABEditor.abAssetPath })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => path != GameResourceAliases.AssetPath && !AssetDatabase.IsValidFolder(path)
                    && ActiveChannelDllFilter.Includes(path, channel));
        }

        public static void WriteAliases()
        {
            var paths = GetResourcePaths().OrderBy(p => p, StringComparer.Ordinal);
            var entries = new List<GameResourceAliases.Entry>();
            foreach (var group in paths.GroupBy(Path.GetFileNameWithoutExtension).Where(g => g.Count() > 1))
            {
                foreach (string asset in group)
                {
                    var type = AssetDatabase.GetMainAssetTypeAtPath(asset);
                    if (type == null) continue;
                    entries.Add(new GameResourceAliases.Entry { name = group.Key, type = type.FullName, location = asset });
                    if (type == typeof(UnityEngine.Texture2D) && AssetImporter.GetAtPath(asset) is TextureImporter texture && texture.spriteImportMode != SpriteImportMode.None)
                        entries.Add(new GameResourceAliases.Entry { name = group.Key, type = typeof(UnityEngine.Sprite).FullName, location = asset });
                }
            }
            const string output = GameResourceAliases.AssetPath;
            string json = UnityEngine.JsonUtility.ToJson(new GameResourceAliases { entries = entries.ToArray() }, true);
            if (File.Exists(output) && File.ReadAllText(output) == json) return;
            File.WriteAllText(output, json);
            AssetDatabase.ImportAsset(output);
        }

        public string GetAssetAddress(AddressRuleData data)
        {
            if (_primary == null)
            {
                _primary = GetResourcePaths()
                    .OrderBy(p => p.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .ThenBy(p => p, StringComparer.Ordinal)
                    .GroupBy(Path.GetFileNameWithoutExtension, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            }
            string name = Path.GetFileNameWithoutExtension(data.AssetPath);
            return _primary.TryGetValue(name, out string primary) && primary == data.AssetPath
                ? name : "GameResource/" + data.AssetPath.Substring("Assets/".Length);
        }
    }
}
