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
            var currentOwner = await _db.StringGetAsync(key);

            // Only allow the user who holds the lock to release it
            if (currentOwner.HasValue && currentOwner == userId)
            {
                await _db.KeyDeleteAsync(key);
                await _db.SetRemoveAsync(GetEventSetKey(eventId), seatId.ToString());
                return true;
            }

            return false;
        }

        public async Task<Dictionary<Guid, string>> GetActiveLocksForEventAsync(Guid eventId)
        {
            var result = new Dictionary<Guid, string>();
            var setKey = GetEventSetKey(eventId);
            var seatMembers = await _db.SetMembersAsync(setKey);

            foreach (var member in seatMembers)
            {
                if (!Guid.TryParse(member.ToString(), out var seatId)) continue;

                var owner = await _db.StringGetAsync(GetSeatKey(eventId, seatId));
                if (owner.HasValue)
                {
                    result[seatId] = owner.ToString();
                }
                else
                {
                    // Clean up expired TTL seat ID from the tracking set lazily
                    await _db.SetRemoveAsync(setKey, member);
                }
            }

            return result;
        }
    }
}
