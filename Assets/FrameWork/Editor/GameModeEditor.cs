using System;
using System.Linq;
using UnityEditor;

namespace FrameWork.Editor
{
    public static class GameModeEditor
    {
        public static void Debug() => Select("Debug");
        public static void Release() => Select("Release");

        private static void Select(string mode)
        {
            var group = BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget);
            var previous = PlayerSettings.GetScriptingDefineSymbolsForGroup(group);
            var defines = previous.Split(';').Where(x => !string.IsNullOrWhiteSpace(x) && x != "Release" && x != "Debug");
            var next = string.Join(";", defines.Append(mode));
            if (!string.Equals(previous, next, StringComparison.Ordinal))
                PlayerSettings.SetScriptingDefineSymbolsForGroup(group, next);
        }
    }
}
