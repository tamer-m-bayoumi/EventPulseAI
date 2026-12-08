using Microsoft.AspNetCore.SignalR;
using System.Text.RegularExpressions;

namespace EventPulseAI.API.Hubs
{
    public class SeatHub : Hub
    {
        public async Task JoinEventRoom(string eventId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"event-{eventId}");
        }

        public async Task LeaveEventRoom(string eventId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"event-{eventId}");
        }
    }
}
