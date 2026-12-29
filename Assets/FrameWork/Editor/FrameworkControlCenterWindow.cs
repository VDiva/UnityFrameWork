using FrameWork.Editor.ControlCenter;
using Sirenix.OdinInspector;
using Sirenix.OdinInspector.Editor;
using Sirenix.Utilities;
using Sirenix.Utilities.Editor;
using UnityEditor;
using UnityEngine;

namespace FrameWork.Editor
{
    /// <summary>
    /// FrameWork 统一控制台（Odin 左侧树形导航 + 右侧分组面板 + 配置直编）。
    /// </summary>
    public sealed class FrameworkControlCenterWindow : OdinMenuEditorWindow
    {
        private ControlCenterContext _ctx;

        [MenuItem("FrameWork/框架控制台（工具与双端打包）", false, 0)]
        public static void OpenWindow()
        {
            var win = GetWindow<FrameworkControlCenterWindow>("FrameWork 控制台");
            win.minSize = new Vector2(820f, 560f);
            win.position = GUIHelper.GetEditorWindowRect().AlignCenter(960f, 660f);
            win.Show();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            EnsureContext();
            _ctx.Refresh(invalidateBaseline: false);
            MenuWidth = 215f;
            WindowPadding = new Vector4(16f, 12f, 16f, 12f);
        }

        private void OnFocus()
        {
            if (_ctx != null)
                _ctx.Refresh(invalidateBaseline: false);
        }

        private void EnsureContext()
        {
            if (_ctx != null) return;
            _ctx = new ControlCenterContext
            {
                RequestRepaint = () =>
                {
                    if (this != null) Repaint();
                }
            };
        }

        protected override OdinMenuTree BuildMenuTree()
        {
            EnsureContext();
            _ctx.Refresh(invalidateBaseline: false);

            var tree = new OdinMenuTree(supportsMultiSelect: false)
            {
                DefaultMenuStyle = new OdinMenuStyle
                {
                    Height = 30,
                    IconSize = 16f,
                    IconPadding = 4f,
                    Borders = false,
                    DrawFoldoutTriangle = true
                }
            };
            tree.Config.DrawSearchToolbar = true;
            tree.Config.AutoScrollOnSelectionChanged = true;
            tree.Config.UseCachedExpandedStates = false;

            tree.Add("总览与环境", new OverviewPage(_ctx), SdfIconType.Speedometer2);

            tree.Add("渠道打包/微信小游戏", new WeChatBuildPage(_ctx), SdfIconType.ChatDotsFill);
            tree.Add("渠道打包/抖音小游戏", new DouYinBuildPage(_ctx), SdfIconType.MusicNoteBeamed);
            tree.Add("渠道打包/Steam 平台", new SteamBuildPage(_ctx), SdfIconType.Controller);

            tree.Add("热更与发布/发布热更新", new HotUpdatePublishPage(_ctx), SdfIconType.CloudArrowUpFill);
            tree.Add("热更与发布/单步构建工具", new BuildStepsPage(_ctx), SdfIconType.CpuFill);

            AddConfigAsset(tree, "项目配置/启动配置 (BootSettings)", FrameworkIntegrationEditor.BootSettingsPath, SdfIconType.GearFill);
            AddConfigAsset(tree, "项目配置/资源渠道 (YooSettings)", YooResourceEditor.SettingsPath, SdfIconType.Globe);
            AddConfigAsset(tree, "项目配置/微信配置 (MiniGameConfig)", ControlCenterContext.WeChatConfigPath, SdfIconType.Sliders);
            AddConfigAsset(tree, "项目配置/抖音配置 (StarkBuilderSetting)", ControlCenterContext.DouYinConfigPath, SdfIconType.Sliders);

            tree.Add("校验与诊断", new ValidationPage(_ctx), SdfIconType.ShieldCheck);
            tree.Add("开发工具", new DevToolsPage(_ctx), SdfIconType.Tools);

            // 分组父节点默认展开，且点击整行任意位置即可展开/收起（不再要求精确点右侧小三角，也不会选中空白页）
            foreach (var item in tree.EnumerateTree())
            {
                if (item.Value == null && item.ChildMenuItems.Count > 0)
                {
                    item.Toggled = true;
                    item.OnDrawItem += HandleFolderClick;
                }
            }

            return tree;
        }

        private static void HandleFolderClick(OdinMenuItem menuItem)
        {
            var e = Event.current;
            if (e == null || e.button != 0 || !menuItem.Rect.Contains(e.mousePosition))
                return;

            if (e.type == EventType.MouseDown)
            {
                menuItem.Toggled = !menuItem.Toggled;
                e.Use();
            }
            else if (e.type == EventType.MouseUp)
            {
                e.Use();
            }
        }

        private static void AddConfigAsset(OdinMenuTree tree, string menuPath, string assetPath, SdfIconType icon)
        {
            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(assetPath);
            if (asset != null)
                tree.Add(menuPath, asset, icon);
        }

        protected override void OnBeginDrawEditors()
        {
            if (_ctx == null) return;

            SirenixEditorGUI.BeginHorizontalToolbar(28f);
            {
                string modeTag = _ctx.IsRelease ? "Release" : _ctx.IsDebug ? "Debug" : "默认";
                GUILayout.Label(
                    $"  {_ctx.Target}  ·  {_ctx.Channel}  ·  {modeTag}  ·  BuildId: {_ctx.ClientBuildId}",
                    SirenixGUIStyles.LeftAlignedCenteredLabel);
                GUILayout.FlexibleSpace();
                if (SirenixEditorGUI.ToolbarButton(new GUIContent(" 刷新状态")))
                {
                    _ctx.Refresh(invalidateBaseline: true);
                    ForceMenuTreeRebuild();
                    _ctx.SetStatus("已刷新控制台状态与配置树。", InfoMessageType.Info);
                }
            }
            SirenixEditorGUI.EndHorizontalToolbar();
        }

        protected override void OnEndDrawEditors()
        {
            if (_ctx == null || string.IsNullOrEmpty(_ctx.StatusMessage)) return;

            GUILayout.Space(4f);
            switch (_ctx.StatusType)
            {
                case InfoMessageType.Error:
                    SirenixEditorGUI.ErrorMessageBox(_ctx.StatusMessage);
                    break;
                case InfoMessageType.Warning:
                    SirenixEditorGUI.WarningMessageBox(_ctx.StatusMessage);
                    break;
                default:
                    SirenixEditorGUI.InfoMessageBox(_ctx.StatusMessage);
                    break;
            }
        }
    }
}
