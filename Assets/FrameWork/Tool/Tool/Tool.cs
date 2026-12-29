using System;
using Google.Protobuf;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Cysharp.Threading.Tasks;





using LitJson;
using UnityEngine;



namespace FrameWork
{
    public static class Tool
    {
        public static string GetAbName(string name)
        {
            return GetMd5AsString(name);
        }

        public static object ConversionType(string type, string value)
        {
            if (type == "int")
            {
                if (string.IsNullOrEmpty(value))
                {
                    return 0;
                }

                return int.Parse(value);
            }
            else if (type == "string")
            {
                if (string.IsNullOrEmpty(value))
                {
                    return "";
                }

                return value;
            }
            else if (type == "float")
            {
                if (string.IsNullOrEmpty(value))
                {
                    return 0f;
                }

                return float.Parse(value, CultureInfo.InvariantCulture);
            }
            else if (type == "long")
            {
                if (string.IsNullOrEmpty(value))
                {
                    return 0L;
                }

                return long.Parse(value);
            }
            else if (type == "double")
            {
                if (string.IsNullOrEmpty(value))
                {
                    return 0d;
                }

                return double.Parse(value, CultureInfo.InvariantCulture);
            }
            else if (type == "Vector3")
            {
                if (string.IsNullOrEmpty(value))
                {
                    return null;
                }

                var v = value.Split(',');
                return new Vector3(float.Parse(v[0], CultureInfo.InvariantCulture),
                    float.Parse(v[1], CultureInfo.InvariantCulture), float.Parse(v[2], CultureInfo.InvariantCulture));
            }
            else if (type == "Vector2")
            {
                if (string.IsNullOrEmpty(value))
                {
                    return null;
                }

                var v = value.Split(',');
                return new Vector2(float.Parse(v[0], CultureInfo.InvariantCulture),
                    float.Parse(v[1], CultureInfo.InvariantCulture));
            }
            else if (type == "string[]")
            {
                if (string.IsNullOrEmpty(value))
                    return new string[] { };
                else
                    return value.Split(',').Select((s =>s.Trim())).ToArray();
            }
            else if (type == "int[]")
            {
                if (string.IsNullOrEmpty(value))
                    return new int[] { };
                else
                    return value.Split(',').Select((s => int.Parse(s,CultureInfo.InvariantCulture))).ToArray();

            }
            else if (type == "float[]")
            {
                if (string.IsNullOrEmpty(value))
                    return new float[] { };
                else
                    return value.Split(',').Select((s => float.Parse(s, CultureInfo.InvariantCulture))).ToArray();
            }

            return value;
        }

        public static string GetMd5(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (MD5 md5 = MD5.Create())
            {
                byte[] md5Info = md5.ComputeHash(fs);

                StringBuilder sb = new StringBuilder(md5Info.Length * 2);
                for (int i = 0; i < md5Info.Length; i++)
                    sb.Append(md5Info[i].ToString("x2"));
                return sb.ToString();
            }
        }


        public static string GetMd5AsString(string key)
        {
            return GetShortIdentity(key);
        }

        public static string GetShortIdentity(string key)
        {
            using (var md5 = System.Security.Cryptography.MD5.Create())
            {
                byte[] hashBytes = md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(key));

                // 只取前 8 个字节 (64 bit)，兼容 long.MinValue 避免 OverflowException
                long lowPart = BitConverter.ToInt64(hashBytes, 0);
                ulong value = lowPart == long.MinValue
                    ? (ulong)long.MaxValue + 1UL
                    : (ulong)Math.Abs(lowPart);

                if (value == 0) return "0";

                // Base62 编码
                const string alphabet = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
                char[] chars = new char[11]; // 64位在Base62下最多11位
                int index = 0;
                while (value > 0)
                {
                    chars[index++] = alphabet[(int)(value % 62)];
                    value /= 62;
                }

                return new string(chars, 0, index);
            }
        }


        public static long ConvertDateTimep(DateTime time)
        {
            return ((time.ToUniversalTime().Ticks - 621355968000000000) / 10000000);
        }


        /// <summary>
        /// AES-ECB 加密（仅兼容历史密文，新业务请使用 <see cref="EncryptCbc"/>）。
        /// </summary>
        /// <param name="toEncryptArray">明文</param>
        /// <param name="key">Base64 密钥</param>
        /// <returns></returns>
        public static byte[] Encrypt(byte[] toEncryptArray, string key)
        {
            byte[] keyArray = Convert.FromBase64String(key);
            using (var rDel = Aes.Create())
            {
                rDel.Key = keyArray;
                rDel.Mode = CipherMode.ECB;
                rDel.Padding = PaddingMode.PKCS7;
                using (ICryptoTransform cTransform = rDel.CreateEncryptor())
                {
                    return cTransform.TransformFinalBlock(toEncryptArray, 0, toEncryptArray.Length);
                }
            }
        }

        /// <summary>
        /// AES-ECB 解密（仅兼容历史密文，新业务请使用 <see cref="DecryptCbc"/>）。
        /// </summary>
        /// <param name="toEncryptArray">密文</param>
        /// <param name="key">Base64 密钥</param>
        /// <returns></returns>
        public static byte[] Decrypt(byte[] toEncryptArray, string key)
        {
            byte[] keyArray = Convert.FromBase64String(key);
            using (var rDel = Aes.Create())
            {
                rDel.Key = keyArray;
                rDel.Mode = CipherMode.ECB;
                rDel.Padding = PaddingMode.PKCS7;
                using (ICryptoTransform cTransform = rDel.CreateDecryptor())
                {
                    return cTransform.TransformFinalBlock(toEncryptArray, 0, toEncryptArray.Length);
                }
            }
        }

        /// <summary>
        /// AES-CBC 加密（随机 16 字节 IV 拼接在密文头部，推荐用于新业务数据与存档加密）。
        /// </summary>
        public static byte[] EncryptCbc(byte[] plainBytes, string base64Key)
        {
            if (plainBytes == null) throw new ArgumentNullException(nameof(plainBytes));
            byte[] keyArray = Convert.FromBase64String(base64Key);
            using (var aes = Aes.Create())
            {
                aes.Key = keyArray;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                aes.GenerateIV();
                byte[] iv = aes.IV;
                using (ICryptoTransform encryptor = aes.CreateEncryptor(aes.Key, iv))
                {
                    byte[] cipher = encryptor.TransformFinalBlock(plainBytes, 0, plainBytes.Length);
                    byte[] output = new byte[iv.Length + cipher.Length];
                    Buffer.BlockCopy(iv, 0, output, 0, iv.Length);
                    Buffer.BlockCopy(cipher, 0, output, iv.Length, cipher.Length);
                    return output;
                }
            }
        }

        /// <summary>
        /// AES-CBC 解密（从密文头部读取 16 字节 IV 并解密）。
        /// </summary>
        public static byte[] DecryptCbc(byte[] cipherWithIv, string base64Key)
        {
            if (cipherWithIv == null) throw new ArgumentNullException(nameof(cipherWithIv));
            if (cipherWithIv.Length <= 16)
                throw new ArgumentException("无效的 CBC 密文长度。", nameof(cipherWithIv));
            byte[] keyArray = Convert.FromBase64String(base64Key);
            using (var aes = Aes.Create())
            {
                aes.Key = keyArray;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;
                byte[] iv = new byte[16];
                Buffer.BlockCopy(cipherWithIv, 0, iv, 0, 16);
                using (ICryptoTransform decryptor = aes.CreateDecryptor(aes.Key, iv))
                {
                    return decryptor.TransformFinalBlock(cipherWithIv, 16, cipherWithIv.Length - 16);
                }
            }
        }



        public static string GetPathMd5(string value)
        {
            var dir = Path.GetDirectoryName(value) ?? string.Empty;
            var fileName = GetMd5AsString(Path.GetFileName(value));

            var segments = dir.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            var sb = new StringBuilder();
            for (int i = 0; i < segments.Length; i++)
            {
                sb.Append('/').Append(GetMd5AsString(segments[i]));
            }

            sb.Append('/').Append(fileName);
            return sb.ToString();
        }

        public static string GetVideoPath(string videoName, bool isNor = true)
        {
            var path = Application.dataPath + "/";
// #if UNITY_EDITOR
//             if (isNor)
//                 path += "Video/"+videoName+".mp4";
//             else
//                 path += "Video/"+videoName+".mp4";
// #else
//             path = Application.streamingAssetsPath + "/";
//             if (isNor)
//                 path += $"StreamingAssets/{Tool.GetMd5AsString("Video")}/{GetPathMd5(videoName)}.Png";
//             else
//                 path += $"StreamingAssets/{Tool.GetMd5AsString("Video")}/{GetPathMd5(videoName)}.Png";
// #endif


            path = Application.streamingAssetsPath + "/";
            if (isNor)
                path += $"{GetMd5AsString("Video")}/{GetPathMd5(videoName)}.Png";
            else
                path += $"{GetMd5AsString("Video")}/{GetPathMd5(videoName)}.Png";

            return path;
        }


        public static string Encrypt(string toEncrypt)
        {
            return Encrypt(toEncrypt, Key);
        }

        public static string Decrypt(string toEncrypt)
        {
            return Decrypt(toEncrypt, Key);
        }

        public static string Key => "kljsdkkdlo4454GG00155sajuklmbkdl";


        public static string GetFileDecryptName(string fileName, string end = ".Png")
        {
            return Encrypt(fileName) + end;
        }




        // 加密方法
        public static string Encrypt(string plainText, string secretKey)
        {
            if (string.IsNullOrEmpty(plainText)) return "";
            if (string.IsNullOrEmpty(secretKey)) throw new ArgumentException("Key cannot be empty");

            // 1. 准备 Key 和 IV (为了简化，这里使用 Key 的 MD5 值同时作为 Key 和 IV)
            // 实际生产中建议 IV 随机生成并拼接到密文中，但为了保证只输出字母数字，固定 IV 比较好处理
            byte[] keyBytes = GetMD5Hash(secretKey);
            byte[] ivBytes = keyBytes; // 这里复用 Key 作为 IV，或者你可以指定另一个固定的 16字节数组

            byte[] encryptedBytes;

            using (Aes aes = Aes.Create())
            {
                aes.Key = keyBytes;
                aes.IV = ivBytes;
                aes.Mode = CipherMode.CBC; // CBC 模式比较安全
                aes.Padding = PaddingMode.PKCS7;

                ICryptoTransform encryptor = aes.CreateEncryptor(aes.Key, aes.IV);

                using (MemoryStream ms = new MemoryStream())
                {
                    using (CryptoStream cs = new CryptoStream(ms, encryptor, CryptoStreamMode.Write))
                    {
                        using (StreamWriter sw = new StreamWriter(cs))
                        {
                            sw.Write(plainText);
                        }

                        encryptedBytes = ms.ToArray();
                    }
                }
            }

            // 2. 将二进制转换为 16进制字符串 (只包含 0-9, A-F)
            return BytesToHexString(encryptedBytes);
        }

        // 解密方法
        public static string Decrypt(string encryptedHexString, string secretKey)
        {
            if (string.IsNullOrEmpty(encryptedHexString)) return "";
            if (string.IsNullOrEmpty(secretKey)) throw new ArgumentException("Key cannot be empty");

            try
            {
                // 1. 将 16进制字符串 转回 二进制
                byte[] cipherTextBytes = HexStringToBytes(encryptedHexString);

                // 2. 准备 Key 和 IV
                byte[] keyBytes = GetMD5Hash(secretKey);
                byte[] ivBytes = keyBytes;

                string plaintext = null;

                using (Aes aes = Aes.Create())
                {
                    aes.Key = keyBytes;
                    aes.IV = ivBytes;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;

                    ICryptoTransform decryptor = aes.CreateDecryptor(aes.Key, aes.IV);

                    using (MemoryStream ms = new MemoryStream(cipherTextBytes))
                    {
                        using (CryptoStream cs = new CryptoStream(ms, decryptor, CryptoStreamMode.Read))
                        {
                            using (StreamReader sr = new StreamReader(cs))
                            {
                                plaintext = sr.ReadToEnd();
                            }
                        }
                    }
                }

                return plaintext;
            }
            catch (Exception)
            {
                // 解密失败（通常是 Key 不对或者字符串被篡改）
                return "解密失败：Key 错误或密文损坏";
            }
        }

        // 辅助：计算 MD5 (用于将任意长度的 Key 变成固定的 16字节数组)
        private static byte[] GetMD5Hash(string input)
        {
            using (MD5 md5 = MD5.Create())
            {
                return md5.ComputeHash(Encoding.UTF8.GetBytes(input));
            }
        }

        // 辅助：字节数组转 16进制字符串 (结果类似 "4A12B...")
        private static string BytesToHexString(byte[] bytes)
        {
            StringBuilder sb = new StringBuilder();
            foreach (byte b in bytes)
            {
                sb.Append(b.ToString("X2")); // X2 表示两位大写十六进制
            }

            return sb.ToString();
        }

        // 辅助：16进制字符串转字节数组
        private static byte[] HexStringToBytes(string hex)
        {
            if (hex.Length % 2 != 0) throw new ArgumentException("Hex string length must be even.");

            byte[] bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i++)
            {
                bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            }

            return bytes;
        }

        public static bool InCircle(int x, int y, Vector2Int circleCenter, int r)
        {
            return Mathf.Pow(x - circleCenter.x, 2) + Mathf.Pow(y - circleCenter.y, 2) < Mathf.Pow(r, 2);
        }

        public static bool IsInSquare(int x, int y, int width, int height, int curX, int curY)
        {
            return curX >= x - width / 2 && curX <= x + width / 2 && curY >= y - height / 2 && curY <= y + height / 2;
        }

        public static Vector2 GetTargetLocalLoc(RectTransform target, Vector3 pos,Camera camera=null)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(target, pos, camera, out var position);
            return position;
        }

        public static bool IsAndroid()
        {
            return CheckPlatform(RuntimePlatform.Android);
        }

        public static bool IsWindows()
        {
            return CheckPlatform(RuntimePlatform.WindowsEditor) || CheckPlatform(RuntimePlatform.WindowsPlayer);
        }

        public static bool CheckPlatform(RuntimePlatform runtimePlatform)
        {
            return Application.platform == runtimePlatform;
        }


        public static Type ByClassNameGetType(string className)
        {
            var assembly = Assembly.GetExecutingAssembly();
            var type = assembly.GetType($"FrameWork.{className}.{className}");
            return type;
        }

        public static void HideAllChild(Transform transform)
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                transform.GetChild(i).SetActive(false);
            }
        }
        
        public static string GetTime(long time)
        {
            DateTime dt = DateTimeOffset.FromUnixTimeMilliseconds(time).LocalDateTime;
            return dt.ToString("yyyy/MM/dd HH:mm");
        }

        public static ByteString ToByteString(this object obj)
        {
            return ByteString.CopyFromUtf8(JsonMapper.ToJson(obj));
        }

        public static T ToObject<T>(this ByteString bytes)
        {
            return JsonMapper.ToObject<T>(bytes.ToStringUtf8());
        }


        /// <summary>
        /// 获取转向一个物体的角度默认自己朝上
        /// </summary>
        /// <param name="self"></param>
        /// <param name="target"></param>
        /// <returns></returns>
        public static Vector3 ToTargetAngel(this Vector3 self, Vector3 target)
        {
            // 计算从自身指向目标的方向向量
            Vector2 directionToTarget = (target - self).normalized;
            // 计算当前朝上方向与目标方向的夹角（带符号）
            float angle = Vector2.SignedAngle(Vector2.up, directionToTarget);
            return new Vector3(0, 0, angle);
        }

        /// <summary>
        /// 设置自己朝向一个物体
        /// </summary>
        /// <param name="self"></param>
        /// <param name="target"></param>
        public static void ToTargetAngel(this Transform self, Transform target)
        {
            var angle=self.localPosition.ToTargetAngel(target.localPosition);
            self.eulerAngles = angle;
        }


        public static string FormatChinese(this float number, int decimalPlaces=1)
        {
            return FormatChinese((decimal)number, decimalPlaces);
        }
        
        public static string FormatChinese(this double number, int decimalPlaces=1)
        {
            return FormatChinese((decimal)number, decimalPlaces);
        }
        
        public static string FormatChinese(this int number, int decimalPlaces=1)
        {
            return FormatChinese((decimal)number, decimalPlaces);
        }
        
        public static string FormatChinese(this long number, int decimalPlaces=1)
        {
            return FormatChinese((decimal)number, decimalPlaces);
        }
        
        public static string FormatChinese(this decimal number, int decimalPlaces=1)
        {
            if (number < 0)
                return "-" + FormatChinese(-number, decimalPlaces);

            // 万亿（10^12）
            if (number >= 1000000000000m)
            {
                decimal result = number / 1000000000000m;
                return result.ToString("F" + decimalPlaces) + "万亿";
            }
            // 亿（10^8）
            else if (number >= 100000000m)
            {
                decimal result = number / 100000000m;
                return result.ToString("F" + decimalPlaces) + "亿";
            }
            // 万（10^4）
            else if (number >= 10000m)
            {
                decimal result = number / 10000m;
                return result.ToString("F" + decimalPlaces) + "万";
            }
            else
            {
                // 小于1万直接显示，如果是整数则不显示小数
                if (number == Math.Floor(number))
                    return ((long)number).ToString();
                else
                    return number.ToString("F" + decimalPlaces);
            }
        }
        
        /// <summary>
        ///使用示例 var list = new List<int> { 1, 2, 3, 4, 5, 6 }; var result1 = list.GetListRange(2..5);  // 返回 [3, 4, 5] var result2 = list.GetListRange(^3..^1); // 返回 [4, 5]（从倒数第3到倒数第1）
        /// </summary>
        /// <param name="list"></param>
        /// <param name="range"></param>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        /// <exception cref="ArgumentNullException"></exception>
        public static List<T> GetListRange<T>(this IList<T> list, Range range)
        {
            if (list == null)
                throw new ArgumentNullException(nameof(list));

            // Range.GetOffsetAndLength 会在范围超过集合边界时抛出异常，
            // 这里将两端裁剪到有效边界，使短列表也能安全取值。
            int start = range.Start.IsFromEnd
                ? list.Count - range.Start.Value
                : range.Start.Value;
            int end = range.End.IsFromEnd
                ? list.Count - range.End.Value
                : range.End.Value;

            start = Math.Max(0, Math.Min(start, list.Count));
            end = Math.Max(0, Math.Min(end, list.Count));
            int length = Math.Max(0, end - start);
            var result = new List<T>(length);

            for (int i = 0; i < length; i++)
            {
                result.Add(list[start + i]);
            }

            return result;
        }
        
        public static T ToEnum<T>(this int value)
        {
            return (T)Enum.ToObject(typeof(T), value);
        }

        public static void CheckAdd(this Dictionary<string, int> dict, string key, int value)
        {
            dict.TryGetValue(key, out int existing);
            dict[key] = existing + value;
        }
        
        
        
        public static void CheckAdd(this Dictionary<string, string> dict, string key, string value)
        {
            dict[key] = value;
        }
        
        
        
        
        public static DateTime StartDate { get; set; } = DateTimeOffset.UtcNow.ToOffset(ServerTime.GameTimeZoneOffset).Date;
        private static DateTime _startDate => StartDate;
        /// <summary>
        /// 获取从起始日期到今天的累计天数和周数
        /// </summary>
        public static void GetAccumulatedDaysAndWeeks(out int totalDays, out int totalWeeks)
        {
            DateTime today = ServerTime.GameNow;
        
            // 计算累计天数
            TimeSpan diff = today - _startDate;
            totalDays = diff.Days; // 总天数（不包括今天）或 +1 包括今天
        
            // 计算累计周数（向下取整）
            totalWeeks = totalDays / 7;
        
            // 如果需要包括今天，取消注释下一行
            // totalDays += 1;
        }

        public static int GetDay()
        {
            DateTime today = ServerTime.GameNow;
        
            // 计算累计天数
            TimeSpan diff = today - _startDate;
            return diff.Days; // 总天数（不包括今天）或 +1 包括今天
        }
        
        public static int GetWeek()
        {
            DateTime today = ServerTime.GameNow;
            // 计算累计天数
            TimeSpan diff = today - _startDate;
            return diff.Days / 7; // 总天数（不包括今天）或 +1 包括今天
        }
    
        public static T GetListIndex<T>(this List<T> list, int index)
        {
            if (list == null || list.Count == 0) return default(T);
            if (index < 0) return list[0];
            return index >= list.Count ? list[list.Count - 1] : list[index];
        }
        
        public static T GetListIndex<T>(this T[] list, int index)
        {
            if (list == null || list.Length <= 0) return default(T);
            if (index < 0) return list[0];
            return index >= list.Length ? list[list.Length - 1] : list[index];
        }

        public static string ToBfb(this float v,bool e=true)
        {
            if (e)
            {
                return (v * 100)+ "%";
            }
            else
            {
                return v + "";
            }
            
        }


        /// <summary>在调用 LoadAllXlsx 前添加需要延迟加载的 ScriptableObject 表地址，默认全部预加载。</summary>
        public static readonly HashSet<string> DeferredXlsxAssets = new HashSet<string>(StringComparer.Ordinal);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetDeferredXlsxAssets() => DeferredXlsxAssets.Clear();

        public static async UniTask LoadAllXlsx()
        {
            await ABMrg.Init();
            await UniTask.WhenAll(
                PreloadXlsxManifestAsync<ScriptableObject>("AllXlsxAssets", DeferredXlsxAssets),
                PreloadXlsxManifestAsync<TextAsset>("AllXlsx", null));
        }

        private static async UniTask PreloadXlsxManifestAsync<T>(string manifestName, HashSet<string> deferred)
        {
            if (!ABMrg.Package.IsLocationValid(manifestName)) return;
            var manifest = await ABMrg.LoadAsync<TextAsset>(manifestName);
            List<string> addresses;
            try { addresses = JsonMapper.ToObject<List<string>>(manifest.text); }
            finally { ABMrg.ReleaseAsset<TextAsset>(manifestName); }
            if (addresses == null || addresses.Count == 0) return;
            addresses.RemoveAll(address => string.IsNullOrEmpty(address) ||
                (deferred != null && deferred.Contains(address)) || ABMrg.TryGetLoaded<T>(address, out _));
            await ABMrg.PreloadAsync<T>(addresses);
        }

        public static async UniTask EnsureXlsxAssetLoadedAsync(string address)
        {
            if (string.IsNullOrWhiteSpace(address) || ABMrg.TryGetLoaded<ScriptableObject>(address, out _)) return;
            await ABMrg.Init();
            if (ABMrg.HasAsset<ScriptableObject>(address))
                await ABMrg.LoadAsync<ScriptableObject>(address);
        }

        public static async UniTask LoadDeferredXlsxAsync()
        {
            if (DeferredXlsxAssets.Count == 0) return;
            await ABMrg.Init();
            var pending = DeferredXlsxAssets.Where(address => ABMrg.HasAsset<ScriptableObject>(address) &&
                !ABMrg.TryGetLoaded<ScriptableObject>(address, out _));
            await ABMrg.PreloadAsync<ScriptableObject>(pending);
        }

        public static T LoadXlsxAsset<T>(string address) where T : ScriptableObject
        {
            if (ABMrg.TryGetLoaded<ScriptableObject>(address, out var asset) && asset is T table)
                return table;
            throw new InvalidOperationException($"配置表 {address} 不可用或类型不匹配，请检查资源包并先 await Tool.LoadAllXlsx()。");
        }
        
        public static string LoadXlsx(string key)
        {
            if (ABMrg.TryGetLoaded<TextAsset>(key, out var cached)) return cached.text;
            var asset = ABMrg.Load<TextAsset>(key);
            if (asset == null)
                throw new InvalidOperationException("配置表 " + key + " 不可用，请先 await Tool.LoadAllXlsx()。");
            return asset.text;
        }

    }
}
