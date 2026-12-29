using MongoDB.Bson;
using MongoDB.Driver;

namespace WebSocketDemo;

internal readonly record struct PlayerAccess(bool IsWhitelisted, bool IsTrialServer, bool IsBlacklisted)
{
    // 老库可能未创建集合或缺少某个字段，仅显式的 BSON true 生效。
    internal static PlayerAccess Read(BsonDocument? document)
    {
        bool Flag(string key) => document != null && document.TryGetValue(key, out var value)
            && value.IsBoolean && value.AsBoolean;
        return new(Flag(nameof(IsWhitelisted)), Flag(nameof(IsTrialServer)), Flag(nameof(IsBlacklisted)));
    }

    // 区分无名单记录和数据库故障，避免连接故障时误放行。
    internal static async Task<PlayerAccess?> FindAsync(string userId)
    {
        if (!MongoDBMrg.IsConnected) return null;
        try
        {
            return Read(await MongoDBMrg.FindByIdAsync<BsonDocument>("PlayerAccess", userId));
        }
        catch (MongoCommandException ex) when (ex.Code == 26) // NamespaceNotFound
        {
            return new PlayerAccess();
        }
        catch (Exception ex) when (ex is MongoException or TimeoutException or OperationCanceledException)
        {
            Console.WriteLine($"PlayerAccess query failed: {ex.GetType().Name}");
            return null;
        }
    }
}
