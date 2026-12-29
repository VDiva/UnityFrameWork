using System.Reflection;
using System.Text.Json;
using GameData;
using MongoDB.Bson;
using WebSocketDemo;
using static WebSocketDemo.SinglePlayerHttpApi;

// 测试进程忽略宿主机凭据，确保只走本地校验，不会发出平台登录请求。
foreach (var platform in new[] { "WECHAT", "DOUYIN" })
{
    Environment.SetEnvironmentVariable(platform + "_MINIGAME_APP_ID", null);
    Environment.SetEnvironmentVariable(platform + "_MINIGAME_APP_SECRET", null);
}

int passed = 0;
void Check(bool pass, string name)
{
    if (!pass) throw new Exception("Failed: " + name);
    Console.WriteLine("PASS " + name);
    passed++;
}
var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
config["Authentication:AllowInsecureDevelopmentLogin"] = "false";
WeChatLoginService.Configure(config);
DouYinLoginService.Configure(config);
var hidden = BindingFlags.Static | BindingFlags.NonPublic;
var sign = typeof(WeChatLoginService).GetMethod("CreateSessionToken", hidden)!;
var id = "sample";
var wx = WeChatLoginService.CreateSessionToken(id);
var dy = (string)sign.Invoke(null, [id,true])!;
Check(WeChatLoginService.ValidateSessionToken(wx,id).Success, "old WeChat session");
Check(!WeChatLoginService.ValidateSessionToken(dy,id).Success, "WeChat rejects DouYin session");
var api = typeof(SinglePlayerHttpApi).GetMethod("BootstrapAccessAsync",hidden)!;
async Task<int?> Access(string? provider, bool dev=false, string credential = "sample")
{
    var res = await (Task<IResult>)api.Invoke(null,[new BootstrapAccessRequest(credential,dev,provider)])!;
    return ((IStatusCodeHttpResult)res).StatusCode;
}
Check(await Access("douyin") == 401,"bootstrap rejects unconfigured DouYin");
Check(await Access(null) == 401,"bootstrap defaults to WeChat");
Check(await Access("invalid") == 400,"bootstrap rejects unknown provider");
Check(await Access(null,true) == 401,"bootstrap rejects disabled development");
Check(await Access(null,false,"") == 400,"bootstrap rejects empty credential");
var model=typeof(SinglePlayerHttpApi).Assembly.GetType("WebSocketDemo.PlayerAccess")!;
var read=model.GetMethod("Read",hidden)!;
void CheckAccess(BsonDocument? doc, bool white, bool trial, bool black, string name)
{
    var data=read.Invoke(null,[doc])!;
    var flags=JsonSerializer.SerializeToElement(data,new JsonSerializerOptions(JsonSerializerDefaults.Web));
    Check(flags.GetProperty("isWhitelisted").GetBoolean()==white && flags.GetProperty("isTrialServer").GetBoolean()==trial &&
        flags.GetProperty("isBlacklisted").GetBoolean()==black,name);
}
CheckAccess(null,false,false,false,"missing access record");
CheckAccess(new(),false,false,false,"missing fields");
CheckAccess(new(){{"IsTrialServer",true},{"IsBlacklisted","true"}},false,true,false,"only real booleans count");
CheckAccess(new(){{"IsWhitelisted",true},{"IsBlacklisted",true}},true,false,true,"white and black flags independent");
async Task<string> Login(string? provider,string? token = null)
{
    var socket = new HttpSessionSocket();
    using var player = new PlayerSession(Guid.NewGuid().ToString("N"),socket);
    var msg = new Msg {MsgType=ProtobufMsgType.Game,GameMsgType=GameMsgType.Login,Id=id,ServerId="1"};
    msg.DataDic["__web_request_id"]="a";
    if(provider != null) msg.DataDic["__login_provider"]=provider;
    if(token!=null) msg.DataDic[WeChatLoginService.SessionTokenKey]=token;
    await MsgMrg.Received(msg,player);
    var res=Msg.Parser.ParseFrom(Convert.FromBase64String(socket.Drain().Single()));
    return res.DataDic["__web_response_error_code"];
}
Check(await Login("wechat") == "WECHAT_NOT_CONFIGURED","legacy WeChat routing");
Check(await Login("douyin") == "DOUYIN_NOT_CONFIGURED","DouYin routing");
Check(await Login("douyin",wx) == "DOUYIN_SESSION_EXPIRED","DouYin rejects WeChat token");
Check(await Login("douyin",dy) == "DATABASE_UNAVAILABLE","valid DouYin session reaches DB guard");
Check(await Login("wechat",wx) == "DATABASE_UNAVAILABLE","legacy WeChat token reaches DB guard");
Check(await Login(null) == "AUTHENTICATION_REQUIRED","development disabled");
config["Authentication:AllowInsecureDevelopmentLogin"]="true";
WeChatLoginService.Configure(config);
Check(await Login(null) == "DATABASE_UNAVAILABLE","development explicit opt-in");
Check(await Access(null,true)==503,"development bootstrap distinguishes unavailable database from missing record");
var b=WebApplication.CreateBuilder(Array.Empty<string>());
await using var app = b.Build();
SinglePlayerHttpApi.Map(app);
Check(((IEndpointRouteBuilder)app).DataSources.SelectMany(x=>x.Endpoints).OfType<RouteEndpoint>().Any(x=>x.RoutePattern.RawText=="/api/bootstrap/access"),"bootstrap route registered");
Console.WriteLine(passed+" passed, no external requests.");
