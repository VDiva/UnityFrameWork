using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace WebSocketDemo;

/// <summary>在服务端使用抖音小游戏临时登录 code 换取可信 openid。</summary>
public static class DouYinLoginService
{
    private static readonly HttpClient HttpClient = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(2)
    })
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private static string _appId = string.Empty;
    private static string _appSecret = string.Empty;

    public static void Configure(IConfiguration configuration)
    {
        _appId = WeChatLoginService.ReadSetting(configuration, "DouYinMiniGame:AppId", "DOUYIN_MINIGAME_APP_ID");
        _appSecret = WeChatLoginService.ReadSetting(
            configuration, "DouYinMiniGame:AppSecret", "DOUYIN_MINIGAME_APP_SECRET");
    }

    public static async Task<WeChatLoginResult> ExchangeCodeAsync(string code)
    {
        if (string.IsNullOrWhiteSpace(_appId) || string.IsNullOrWhiteSpace(_appSecret))
            return Failure("DOUYIN_NOT_CONFIGURED", "服务端尚未配置抖音小游戏 AppID/AppSecret。");
        if (string.IsNullOrWhiteSpace(code) || code.Length > 256)
            return Failure("INVALID_DOUYIN_CODE", "抖音登录 code 无效。");

        string url = "https://minigame.zijieapi.com/mgplatform/api/apps/jscode2session" +
                     $"?appid={Uri.EscapeDataString(_appId)}" +
                     $"&secret={Uri.EscapeDataString(_appSecret)}" +
                     $"&code={Uri.EscapeDataString(code)}";
        try
        {
            DouYinCodeSessionResponse? response =
                await HttpClient.GetFromJsonAsync<DouYinCodeSessionResponse>(url);
            if (response == null)
                return Failure("DOUYIN_EMPTY_RESPONSE", "抖音登录服务没有返回数据。");

            int errCode = response.Error != 0 ? response.Error : response.ErrCode;
            if (errCode != 0 || string.IsNullOrWhiteSpace(response.OpenId))
            {
                Console.WriteLine($"DouYin code exchange failed: {errCode}");
                return Failure("DOUYIN_LOGIN_FAILED", "抖音登录凭证校验失败，请重新登录。");
            }

            return new WeChatLoginResult(true, response.OpenId, string.Empty, string.Empty);
        }
        catch (Exception exception)
        {
            Console.WriteLine($"DouYin code exchange request failed: {exception.GetType().Name}");
            return Failure("DOUYIN_SERVICE_UNAVAILABLE", "抖音登录服务暂时不可用。");
        }
    }

    private static WeChatLoginResult Failure(string code, string message) =>
        new(false, string.Empty, code, message);

    private sealed class DouYinCodeSessionResponse
    {
        [JsonPropertyName("openid")]
        public string OpenId { get; set; } = string.Empty;

        [JsonPropertyName("error")]
        public int Error { get; set; }

        [JsonPropertyName("errcode")]
        public int ErrCode { get; set; }
    }
}
