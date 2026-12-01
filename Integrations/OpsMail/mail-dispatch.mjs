import crypto from 'node:crypto';
import { ObjectId } from 'mongodb';

function clampInt(value, fallback, min, max) {
  const number = Number.parseInt(value, 10);
  return Number.isFinite(number) ? Math.max(min, Math.min(max, number)) : fallback;
}

export function registerMailDispatch(app, { db, redisClient, authorize }) {
  if (typeof authorize !== 'function') throw new TypeError('Mail permission middleware is required');
  app.post('/api/emails', authorize, async (req, res, next) => {
    try {
      if (!req.session?.accountId && !req.session?.user) return res.sendStatus(401);
      if (!db) return res.status(503).json({ error: 'MongoDB is required for email dispatch' });
      const requestKey = req.get('Idempotency-Key');
      if (requestKey != null && !/^[a-f0-9]{32}$/.test(requestKey)) {
        return res.status(400).json({ error: '邮件请求标识无效' });
      }
      let userId = String(req.body?.userId || '').trim();
      let serverId = String(req.body?.serverId || '').trim();
      const scope = String(req.body?.scope || 'player').trim();
      const validDays = clampInt(req.body?.validDays, 30, 1, 3650);
      const emailTitle = String(req.body?.emailTitle || '').trim();
      const emailInfo = String(req.body?.emailInfo || '').trim();
      const legacyReward = req.body?.itemId
        ? [{ itemId: req.body.itemId, itemCount: req.body.itemCount }]
        : [];
      const rawRewards = Array.isArray(req.body?.rewards) ? req.body.rewards : legacyReward;

      if (!['player', 'server', 'all'].includes(scope)) return res.status(400).json({ error: 'Invalid email scope' });
      const targetServerId = serverId;
      if (scope !== 'player') userId = '__global__';
      if (scope === 'all') serverId = 'all';

      if (!userId || userId.length > 128) return res.status(400).json({ error: '请输入有效的玩家 ID' });
      if (!/^[A-Za-z0-9_-]{1,64}$/.test(serverId)) return res.status(400).json({ error: '请选择有效区服' });
      if (!emailTitle || emailTitle.length > 80) return res.status(400).json({ error: '邮件标题长度应为 1–80 个字符' });
      if (!emailInfo || emailInfo.length > 1000) return res.status(400).json({ error: '邮件内容长度应为 1–1000 个字符' });
      if (rawRewards.length > 20) {
        return res.status(400).json({ error: '单封邮件最多添加 20 种奖励' });
      }

      const itemDic = {};
      for (const reward of rawRewards) {
        const rewardItemId = String(reward?.itemId || '').trim();
        const rewardCount = clampInt(reward?.itemCount, 0, 0, 2_000_000_000);
        if (!/^[A-Za-z0-9_:-]{1,100}$/.test(rewardItemId) || rewardCount < 1) {
          return res.status(400).json({ error: '每项奖励都必须填写有效的道具 ID 和正整数数量' });
        }
        itemDic[rewardItemId] = (itemDic[rewardItemId] || 0) + rewardCount;
        if (itemDic[rewardItemId] > 2_000_000_000) {
          return res.status(400).json({ error: `道具 ${rewardItemId} 的合计数量过大` });
        }
      }

      const userFilter = {
        $or: [
          { UserAndServerId: `${serverId}:${userId}` },
          { UserId: userId, ServerId: serverId }
        ]
      };
      const userExists = scope !== 'player' ? true : await db.collection('UserData').findOne(userFilter, { projection: { _id: 1 }, maxTimeMS: 5000 });
      if (!userExists) return res.status(404).json({ error: `未在 ${serverId} 找到玩家 ${userId}` });

      const id = requestKey
        ? crypto.createHash('sha256').update(JSON.stringify([req.session.accountId || req.session.user, requestKey])).digest('hex').slice(0, 24)
        : new ObjectId().toHexString();
      const dispatchRequestHash = requestKey ? crypto.createHash('sha256').update(JSON.stringify([
        scope, serverId, userId, emailTitle, emailInfo, validDays, Object.entries(itemDic).sort()
      ])).digest('hex') : null;
      const now = Math.floor(Date.now() / 1000);
      const document = {
      _id: id,
        ItemId: rawRewards.length === 1 ? String(rawRewards[0].itemId).trim() : '',
        ItemCount: rawRewards.length === 1 ? Number(rawRewards[0].itemCount) : 0,
        State: 0,
        UserId: userId,
      EmailTitle: emailTitle,
      EmailInfo: emailInfo,
      ServerId: serverId,
      CreateTime: now,
      ItemDic: itemDic,
        Equips: []
      };

      const email = scope === 'player' ? document : {
          _id: id,
          Scope: scope === 'all' ? 'all' : 'server',
          ServerId: scope === 'all' ? '' : targetServerId,
          EmailTitle: emailTitle,
          EmailInfo: emailInfo,
          CreateTime: now,
          StartTime: now,
          ExpireTime: now + validDays * 86400,
          Enabled: true,
          ItemDic: itemDic
      };
      if (dispatchRequestHash) email.DispatchRequestHash = dispatchRequestHash;
      const collection = db.collection(scope === 'player' ? 'EmailData' : 'GlobalEmailData');
      let existing = null;
      try {
        await collection.insertOne(email);
      } catch (error) {
        if (!requestKey || error.code !== 11000) throw error;
        existing = await collection.findOne({ _id: id }, { projection: { DispatchRequestHash: 1 } });
        if (!existing) throw error;
      }
      if (existing) {
        if (existing.DispatchRequestHash !== dispatchRequestHash) {
          return res.status(409).json({ error: '同一邮件请求标识对应的内容已变化' });
        }
        return res.json({ ok: true, id, scope, message: '该次邮件已发送' });
      }

      let cacheCleared = false;
      if (scope === 'player' && redisClient?.isOpen) {
        try {
          cacheCleared = Boolean(await redisClient.del(`email:list:${serverId}:${userId}`));
        } catch (error) {
          console.warn(`Email cache clear failed: ${error.message}`);
        }
      }

      let notificationQueued = false;
      if (redisClient?.isReady) {
        try {
          const subscribers = await redisClient.publish('game:email:dispatched', JSON.stringify({
            scope,
            serverId: scope === 'all' ? null : targetServerId,
            userId: scope === 'player' ? userId : null
          }));
          notificationQueued = subscribers > 0;
        } catch (error) {
          console.warn(`Email dispatch notification failed: ${error.message}`);
        }
      }

      res.status(201).json({
        ok: true,
        id,
        cacheCleared,
        notificationQueued,
        rewardTypes: Object.keys(itemDic).length,
        scope,
        message: notificationQueued ? '邮件发送成功，已提交在线提醒' : '邮件已发送，在线提醒暂不可用'
      });
    } catch (error) { next(error); }
  });
}
