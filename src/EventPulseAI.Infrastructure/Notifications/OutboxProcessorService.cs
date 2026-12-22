using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Domain.Enums;
using EventPulseAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EventPulseAI.Infrastructure.Notifications
{
    public class OutboxProcessorService(IServiceScopeFactory scopeFactory) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessPendingMessagesAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    // The next loop retry is handled by the persisted next-attempt timestamp.
                }

                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
        }

        private async Task ProcessPendingMessagesAsync(CancellationToken cancellationToken)
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var ticketGenerator = scope.ServiceProvider.GetRequiredService<ITicketGeneratorService>();
            var notifications = scope.ServiceProvider.GetRequiredService<INotificationService>();

            var messages = await db.OutboxMessages
                .Where(m => m.Status != OutboxStatus.Completed && m.NextAttemptUtc <= DateTime.UtcNow)
                .OrderBy(m => m.CreatedAtUtc)
                .Take(25)
                .ToListAsync(cancellationToken);

            foreach (var message in messages)
            {
                message.Status = OutboxStatus.Processing;
                message.AttemptCount++;
                await db.SaveChangesAsync(cancellationToken);

                try
                {
                    if (message.MessageType == "SendTicketEmail" && message.TicketId.HasValue)
                    {
                        var ticket = await db.Tickets
                            .Include(t => t.Booking)
                            .Include(t => t.Event).ThenInclude(e => e.Venue)
                            .Include(t => t.Seat)
                            .FirstAsync(t => t.Id == message.TicketId.Value, cancellationToken);

                        var pdf = ticketGenerator.GenerateTicketPdf(ticket, ticket.Event, ticket.Seat, ticket.Booking);
                        await notifications.SendTicketEmailAsync(
                            ticket.Booking.AttendeeEmail,
                            ticket.Booking.AttendeeName,
                            ticket.Event.Title,
                            pdf,
                            $"Ticket-{ticket.Seat.Row}{ticket.Seat.Number}.pdf");
                    }
                    else if (message.MessageType == "SendBookingSms" && message.BookingId.HasValue)
                    {
                        var booking = await db.Bookings
                            .Include(b => b.Event)
                            .Include(b => b.Tickets)
                            .FirstAsync(b => b.Id == message.BookingId.Value, cancellationToken);

                        await notifications.SendBookingSmsAsync(
                            booking.AttendeePhone,
                            booking.AttendeeName,
                            booking.Event.Title,
                            booking.Tickets.Count);
                    }

                    message.Status = OutboxStatus.Completed;
                    message.ProcessedAtUtc = DateTime.UtcNow;
                    message.Error = null;
                }
                catch (Exception ex)
                {
                    message.Status = OutboxStatus.Failed;
                    message.Error = ex.Message;
                    message.NextAttemptUtc = DateTime.UtcNow.AddMinutes(Math.Min(30, Math.Pow(2, message.AttemptCount)));
                }

                await db.SaveChangesAsync(cancellationToken);
            }
        }
    }
}
