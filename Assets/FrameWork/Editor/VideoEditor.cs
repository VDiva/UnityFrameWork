using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FrameWork.Editor
{
    // 使用与播放器相同的目录和文件命名规则，视频内容保持原样。
    public static class VideoEditor
    {
        public static void CopyVideo() => CopyFolder("Nor");
        public static void CopyVideo4k() => CopyFolder("High");

        private static void CopyFolder(string quality)
        {
            var root = Path.Combine(Application.dataPath, "Video");
            var input = Path.Combine(root, quality);
            if (!Directory.Exists(input))
                throw new DirectoryNotFoundException("请先创建视频源目录：" + input);

            int count = 0;
            foreach (var file in Directory.EnumerateFiles(input, "*.mp4", SearchOption.AllDirectories))
            {
                var relative = Path.ChangeExtension(file.Substring(root.Length + 1), null).Replace('\\', '/');
                var target = Tool.GetVideoPath(relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, true);
                count++;
            }
            AssetDatabase.Refresh();
            Debug.Log($"[Video] 已将 {count} 个 {quality} 视频打包到 StreamingAssets。");
        }
    }
}
