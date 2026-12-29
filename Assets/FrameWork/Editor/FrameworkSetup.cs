using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FrameWork.Editor
{
    public static class FrameworkSetup
    {
        [MenuItem("FrameWork/初始化抽离框架")]
        public static void Setup()
        {
            var group = EditorUserBuildSettings.selectedBuildTargetGroup;
            var defines = PlayerSettings.GetScriptingDefineSymbolsForGroup(group).Split(';')
                .Where(x => !string.IsNullOrWhiteSpace(x) && x != "ADDRESSABLESCN_INSTALLED").ToList();
            foreach (string symbol in new[] { "CECIL_INSTALLED", "YOOASSET_3" })
                if (!defines.Contains(symbol)) defines.Add(symbol);
            string next = string.Join(";", defines);
            if (PlayerSettings.GetScriptingDefineSymbolsForGroup(group) != next)
                PlayerSettings.SetScriptingDefineSymbolsForGroup(group, next);
            EditorBuildSettings.RemoveConfigObject("com.unity.addressableassets");
            Directory.CreateDirectory("Assets/FrameWork/Xlsx");
            Directory.CreateDirectory("Assets/FrameWork/Asset/Xlsx");
            Directory.CreateDirectory("Assets/FrameWork/Scripts/Xlsx");
            YooResourceEditor.Configure();
            FrameworkIntegrationEditor.Configure();
            AssetDatabase.SaveAssets();
            Debug.Log("框架初始化完成，已配置 YooAsset 和启动场景。");
        }

        public static void ValidateCompilation()
        {
            Setup();
            AssertLayout();
            Debug.Log("FRAMEWORK_COMPILE_OK");
            EditorApplication.Exit(0);
        }

        internal static void AssertLayout()
        {
            foreach (string required in new[] { "Assets/FrameWork/Tool/Bootstrap/FrameWork.Bootstrap.asmdef", "Assets/FrameWork/HotUpdate.asmdef", FrameworkIntegrationEditor.BootScenePath })
                if (!File.Exists(required)) throw new InvalidOperationException("框架文件缺失：" + required);
        }
    }
}
