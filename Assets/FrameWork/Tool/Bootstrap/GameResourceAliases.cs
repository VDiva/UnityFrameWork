using System;
using System.Collections.Generic;
using UnityEngine;

namespace FrameWork
{
    [Serializable]
    public sealed class GameResourceAliases
    {
        public const string AssetPath = "Assets/FrameWork/Asset/Base/GameResourceAliasTable.json";

        [Serializable]
        public sealed class Entry
        {
            public string name;
            public string type;
            public string location;
        }

        public Entry[] entries = Array.Empty<Entry>();
        private static Dictionary<(string name, string typeFullName), string> _lookup;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => _lookup = null;

        internal static void LoadFromJson(string json)
        {
            var table = JsonUtility.FromJson<GameResourceAliases>(json)
                ?? throw new InvalidOperationException("资源别名表内容无效：" + AssetPath);
            var entries = table.entries;
            if (entries == null || entries.Length == 0)
            {
                _lookup = null;
                return;
            }

            var map = new Dictionary<(string, string), string>(entries.Length);
            for (int i = 0; i < entries.Length; i++)
            {
                var entry = entries[i];
                if (entry == null || string.IsNullOrEmpty(entry.name) || string.IsNullOrEmpty(entry.type))
                    continue;
                // 保持与原 FirstOrDefault 一致：重复键以首条为准。
                var key = (entry.name, entry.type);
                if (!map.ContainsKey(key))
                    map[key] = entry.location;
            }
            _lookup = map;
        }

        public static string Resolve(string name, Type type)
        {
            var map = _lookup;
            if (map == null || string.IsNullOrEmpty(name) || type == null)
                return name;
            return map.TryGetValue((name, type.FullName), out string location) && !string.IsNullOrEmpty(location)
                ? location
                : name;
        }
    }
}
