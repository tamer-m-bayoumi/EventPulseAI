using EventPulseAI.Application.Common.Interfaces;
using StackExchange.Redis;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Infrastructure.Caching
{
    public class RedisSeatLockService(IConnectionMultiplexer redis) : ISeatLockService
    {
        private readonly IDatabase _db = redis.GetDatabase();

        private static string GetSeatKey(Guid eventId, Guid seatId) => $"seatlock:{eventId}:{seatId}";
        private static string GetEventSetKey(Guid eventId) => $"eventlocks:{eventId}";

        public async Task<bool> TryLockSeatAsync(Guid eventId, Guid seatId, string userId, TimeSpan ttl)
        {
            var key = GetSeatKey(eventId, seatId);

            // Atomic Redis SET with NX (Only if Not Exists) and Expiry
            bool acquired = await _db.StringSetAsync(key, userId, ttl, When.NotExists);

            if (acquired)
            {
                // Track seatId in an event index set for fast lookup when loading the seat map
                await _db.SetAddAsync(GetEventSetKey(eventId), seatId.ToString());
                await _db.KeyExpireAsync(GetEventSetKey(eventId), TimeSpan.FromHours(6));
            }

            return acquired;
        }

        public async Task<bool> ReleaseSeatLockAsync(Guid eventId, Guid seatId, string userId)
        {
            var key = GetSeatKey(eventId, seatId);
            const string releaseScript = @"
                if redis.call('GET', KEYS[1]) == ARGV[1] then
                    redis.call('DEL', KEYS[1])
                    redis.call('SREM', KEYS[2], ARGV[2])
                    return 1
                end
                return 0";

            var result = await _db.ScriptEvaluateAsync(releaseScript,
                new RedisKey[] { key, GetEventSetKey(eventId) },
                new RedisValue[] { userId, seatId.ToString() });
            return (int)result == 1;
        }

        public async Task<Dictionary<Guid, string>> GetActiveLocksForEventAsync(Guid eventId)
        {
            var result = new Dictionary<Guid, string>();
            var setKey = GetEventSetKey(eventId);
            var seatMembers = await _db.SetMembersAsync(setKey);
            var staleMembers = new List<RedisValue>();

            var seatIds = seatMembers
                .Select(member => Guid.TryParse(member.ToString(), out var seatId) ? seatId : (Guid?)null)
                .Where(seatId => seatId.HasValue)
                .Select(seatId => seatId!.Value)
                .ToList();

            if (seatIds.Count == 0) return result;

            var keys = seatIds.Select(seatId => (RedisKey)GetSeatKey(eventId, seatId)).ToArray();
            var owners = await _db.StringGetAsync(keys);

            for (int i = 0; i < seatIds.Count; i++)
            {
                if (owners[i].HasValue)
                    result[seatIds[i]] = owners[i].ToString();
                else
                    staleMembers.Add(seatIds[i].ToString());
            }

            if (staleMembers.Count > 0)
            {
                var batch = _db.CreateBatch();
                foreach (var staleMember in staleMembers)
                    _ = batch.SetRemoveAsync(setKey, staleMember);
                batch.Execute();
            }

            return result;
        }
    }
}
