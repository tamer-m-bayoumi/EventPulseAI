using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Common.Interfaces
{
    public interface ISeatLockService
    {
        Task<bool> TryLockSeatAsync(Guid eventId, Guid seatId, string userId, TimeSpan ttl);
        Task<bool> ReleaseSeatLockAsync(Guid eventId, Guid seatId, string userId);
        Task<Dictionary<Guid, string>> GetActiveLocksForEventAsync(Guid eventId);
    }
}
