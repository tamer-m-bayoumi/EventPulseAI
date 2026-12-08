using EventPulseAI.Application.Common.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace EventPulseAI.API.Hubs
{
    public class SignalRSeatNotificationService(IHubContext<SeatHub> hubContext) : ISeatNotificationService
    {
        public async Task NotifySeatStatusChangedAsync(Guid eventId, Guid seatId, string status, string? lockedByUserId)
        {
            await hubContext.Clients
                .Group($"event-{eventId}")
                .SendAsync("SeatStatusChanged", new
                {
                    SeatId = seatId,
                    Status = status,
                    LockedByUserId = lockedByUserId
                });
        }
    }
}
