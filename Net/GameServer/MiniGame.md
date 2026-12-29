# 小游戏登录和资源渠道查询

微信沿用现有服务端配置。启用抖音时，在服务端设置环境变量 `DOUYIN_MINIGAME_APP_ID` 和 `DOUYIN_MINIGAME_APP_SECRET`，或提供 `DouYinMiniGame:AppId` 和 `DouYinMiniGame:AppSecret`。密钥只在服务端配置。未配置抖音时，原微信和开发登录流程可继续使用。

登录请求在 `DataDic["__login_provider"]` 填写 `wechat` 或 `douyin`，首次登录将平台临时 code 放在 `Id`。续登携带该渠道的 openid 和原字段 `__wechat_session`。两种渠道的会话不能互用。未带平台的开发账号仍需显式启用 `Authentication:AllowInsecureDevelopmentLogin`。

客户端在 YooResourceSettings 选填玩家渠道查询服务根地址。启用后，通过 HTTPS 向 `POST /api/bootstrap/access` 提交 JSON 字段 `credential`（新的临时 code）、`provider` 和 `development`。开发模式将 `development` 设为 true，`credential` 填开发账号，同样受开发登录开关限制。查询与后续登录各自使用新 code。

服务使用原 MongoDB，按 `PlayerAccess` 集合的字符串 `_id` 查询 openid 或开发账号。`IsWhitelisted`、`IsTrialServer`、`IsBlacklisted` 对应响应中的 `isWhitelisted`、`isTrialServer`、`isBlacklisted`。无需预建集合。缺少集合、记录或字段时，相应标志为 false。只有 BSON 布尔值 true 生效。黑名单账号登录返回 `ACCOUNT_BANNED`。数据库不可用时查询返回 503，不会当作空名单。
