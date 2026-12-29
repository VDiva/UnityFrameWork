using System;
using System.IO;
using System.Linq;
using HybridCLR;
using HybridCLR.Commands;
using UnityEditor;
using UnityEngine;

namespace FrameWork.Editor
{
    public static class PlayerScriptValidation
    {
        private const string Request = "Library/FrameWork/ValidatePlayerScripts.request";
        private const string Report = "Library/FrameWork/PlayerScriptValidation.json";

        [InitializeOnLoadMethod]
        private static void Schedule()
        {
            if (File.Exists(Request)) EditorApplication.delayCall += RunRequested;
        }

        private static void RunRequested()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += RunRequested; return; }
            if (!File.Exists(Request)) return;
            File.Delete(Request);
            Validate();
        }

        public static void Validate()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Report));
            bool success = false;
            try
            {
                FrameworkIntegrationEditor.SyncHotUpdateAssemblyDefinitions();
                var target = EditorUserBuildSettings.activeBuildTarget;
                Debug.Log("Validating Player script assembly references for " + target);
                string output = "Library/FrameWork/PlayerScriptValidation/" + target;
                CompileDllCommand.CompileDll(output, target, EditorUserBuildSettings.development);
                foreach (string assembly in SettingsUtil.HotUpdateAssemblyNamesIncludePreserved)
                    if (!File.Exists(Path.Combine(output, assembly + ".dll"))) throw new FileNotFoundException("Missing freshly compiled hot update DLL: " + assembly);
                File.WriteAllText(Report, "{\"success\":true,\"target\":\"" + target + "\"}");
                Debug.Log("FRAMEWORK_PLAYER_SCRIPTS_OK: " + target);
                success = true;
            }
            catch (Exception error)
            {
                File.WriteAllText(Report, "{\"success\":false}");
                if (!Application.isBatchMode) throw;
                Debug.LogException(error);
            }
            finally { if (Application.isBatchMode) EditorApplication.Exit(success ? 0 : 1); }
        }
    }
}
