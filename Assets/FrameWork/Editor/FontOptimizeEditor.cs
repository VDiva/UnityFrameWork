using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace FrameWork.Editor
{
    public static class FontOptimizeEditor
    {
        private const int TargetAtlasSize = 2048;

        public static void OptimizeSelectedFont()
        {
            var fontAsset = Selection.activeObject as TMP_FontAsset;
            if (fontAsset == null || !AssetDatabase.Contains(fontAsset))
                throw new System.InvalidOperationException("请在 Project 窗口选中一个 TMP 字体资源。");
            string fontAssetPath = AssetDatabase.GetAssetPath(fontAsset);
            if (!fontAssetPath.StartsWith("Assets/", System.StringComparison.Ordinal) ||
                fontAsset.atlasPopulationMode != AtlasPopulationMode.Dynamic || fontAsset.sourceFontFile == null)
                throw new System.InvalidOperationException("请选择 Assets 目录下带源字体的动态 TMP 字体，避免清除静态字形。");
            if (!EditorUtility.DisplayDialog("清理动态字体图集",
                    $"清空 {fontAsset.name} 的动态字形，并将图集设为 {TargetAtlasSize}x{TargetAtlasSize}，启用多图集。", "清理", "取消"))
                throw new System.OperationCanceledException("已取消字体清理。");

            long beforeBytes = new FileInfo(fontAssetPath).Length;

            // 先清空旧的动态缓存与字形表（同时清理多余子图集）
            fontAsset.ClearFontAssetData(true);

            var so = new SerializedObject(fontAsset);
            var modeProp = so.FindProperty("m_AtlasPopulationMode");
            if (modeProp != null) modeProp.intValue = (int)AtlasPopulationMode.Dynamic;

            var multiProp = so.FindProperty("m_IsMultiAtlasTexturesEnabled");
            if (multiProp != null) multiProp.boolValue = true;

            var clearOnBuildProp = so.FindProperty("m_ClearDynamicDataOnBuild");
            if (clearOnBuildProp != null) clearOnBuildProp.boolValue = true;

            var widthProp = so.FindProperty("m_AtlasWidth");
            if (widthProp != null) widthProp.intValue = TargetAtlasSize;

            var heightProp = so.FindProperty("m_AtlasHeight");
            if (heightProp != null) heightProp.intValue = TargetAtlasSize;

            var creationSettings = so.FindProperty("m_CreationSettings");
            if (creationSettings != null)
            {
                var cw = creationSettings.FindPropertyRelative("atlasWidth");
                var ch = creationSettings.FindPropertyRelative("atlasHeight");
                if (cw != null) cw.intValue = TargetAtlasSize;
                if (ch != null) ch.intValue = TargetAtlasSize;
            }

            so.ApplyModifiedPropertiesWithoutUndo();

            // 同步更新字体主材质与同目录下关联预设材质上的图集尺寸参数
            UpdateMaterialAtlasSize(fontAsset.material, TargetAtlasSize);

            string fontDir = Path.GetDirectoryName(fontAssetPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(fontDir))
            {
                string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { fontDir });
                foreach (string guid in matGuids)
                {
                    string matPath = AssetDatabase.GUIDToAssetPath(guid);
                    var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (mat == null || mat == fontAsset.material)
                        continue;

                    if (mat.HasProperty(ShaderUtilities.ID_MainTex) &&
                        mat.GetTexture(ShaderUtilities.ID_MainTex) == fontAsset.atlasTexture)
                    {
                        UpdateMaterialAtlasSize(mat, TargetAtlasSize);
                    }
                }
            }

            // 按新的 2048x2048 规格重置空白动态图集
            fontAsset.ClearFontAssetData(true);
            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            long afterBytes = new FileInfo(fontAssetPath).Length;
            Debug.Log(
                $"[FontOptimize] {fontAsset.name} 清理完成：{beforeBytes / (1024f * 1024f):F2} MB -> {afterBytes / (1024f * 1024f):F2} MB" +
                $"（Dynamic / {TargetAtlasSize}x{TargetAtlasSize} / MultiAtlas=true）。请重新构建 YooAsset 资源包。");
        }

        private static void UpdateMaterialAtlasSize(Material mat, int atlasSize)
        {
            if (mat == null)
                return;

            bool changed = false;
            if (mat.HasProperty(ShaderUtilities.ID_TextureWidth))
            {
                mat.SetFloat(ShaderUtilities.ID_TextureWidth, atlasSize);
                changed = true;
            }
            if (mat.HasProperty(ShaderUtilities.ID_TextureHeight))
            {
                mat.SetFloat(ShaderUtilities.ID_TextureHeight, atlasSize);
                changed = true;
            }
            if (changed)
                EditorUtility.SetDirty(mat);
        }
    }
}
