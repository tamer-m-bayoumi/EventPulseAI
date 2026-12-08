using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Common.Interfaces
{
    public interface ISeatNotificationService
    {
        Task NotifySeatStatusChangedAsync(Guid eventId, Guid seatId, string status, string? lockedByUserId);
    }
}
