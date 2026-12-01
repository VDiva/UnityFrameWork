# 运营邮件接入

游戏服通过现有 Redis 连接订阅 `game:email:dispatched`。邮件写入同一套 MongoDB 后，运营站发布对应目标范围，游戏服向在线收件人推送 `UpdateEmail`。客户端可通过 `UiManager.TipsHandler` 显示提示。

## 运营站

在已有 Express 运营站中使用 `mail-dispatch.mjs` 注册接口。运营站需安装 `mongodb`、配置 JSON 请求解析，并提供检查登录状态和 `mail.send` 权限的中间件。中间件应将操作者信息写入 `req.session.accountId` 或 `req.session.user`。

```js
import { registerMailDispatch } from './mail-dispatch.mjs';

registerMailDispatch(app, { db, redisClient, authorize: requireMailPermission });
```

已有 `POST /api/emails` 的站点可以用此注册入口替换现有处理器。数据库和 Redis 应与游戏服使用同一套服务。

将 `post-mail.mjs` 放入运营站的静态资源目录，邮件表单可调用：

```js
import { postMailWithRetry } from './post-mail.mjs';

const { response, body } = await postMailWithRetry('/api/emails', {
  method: 'POST',
  headers: { 'Content-Type': 'application/json' },
  body: JSON.stringify(payload)
});
if (!response.ok) throw new Error(body.error || '邮件发送失败');
```

每次发送最多尝试三次。同次发送的请求标识在重试间保持一致，适用于指定玩家、区服和全服邮件。

## Unity 单机接入

`GameNet.ConnectHttp("https://game.example.com")` 建立单机会话。现有 `GameNet.Send` 和 `RequestAsync` 走单条 POST，`GameNet.SendHttpBatch` 上传一批存档或排行榜操作。客户端根据服务器会话能力启用安全重试，同一个会话的重复请求由服务端回放响应。

邮件、聊天等服务器消息沿用 `GameNet` 的事件分发。实时房间使用框架原有的联机传输。
