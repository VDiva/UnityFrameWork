using StackExchange.Redis;

namespace WebSocketDemo;

/// <summary>
/// 定时把在线玩家邮件从 MongoDB 刷新到 Redis。
/// 业务查询邮件只读 Redis，降低频繁查 MongoDB 的压力。
/// </summary>
public class EmailCacheRefreshService : BackgroundService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(RefreshInterval);
        ChannelMessageQueue? dispatchSubscription = null;

        while (!stoppingToken.IsCancellationRequested)
        {
            if (dispatchSubscription == null && RedisMrg.IsConnected)
            {
                try
                {
                    dispatchSubscription = await RedisMrg.SubscribeToEmailDispatchAsync();
                    dispatchSubscription.OnMessage(message => MsgMrg.NotifyDispatchedEmailAsync(message.Message.ToString()));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Email dispatch subscription failed: {ex.Message}");
                }
            }

            try
            {
                var refreshedCount = await GameDataMrg.RefreshOnlineEmailCaches();
                if (refreshedCount > 0)
                {
                    Console.WriteLine($"Email caches refreshed: {refreshedCount}");
                }

            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Email cache refresh failed: {ex.Message}");
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                    break;
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        if (dispatchSubscription != null)
        {
            try { await dispatchSubscription.UnsubscribeAsync(); }
            catch (RedisException ex) { Console.WriteLine($"Email dispatch unsubscribe failed: {ex.Message}"); }
        }
    }
}
