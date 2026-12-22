using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Features.Bookings
{
    // 1. Command: Initiate a Refund via the Exact Gateway That Processed the Booking
    public record RefundBookingCommand(Guid BookingId, string RequestedByAuth0UserId, bool IsAdmin = false) : IRequest<bool>;

    public class RefundBookingHandler(
        IAppDbContext db,
        IPaymentGatewayFactory gatewayFactory) : IRequestHandler<RefundBookingCommand, bool>
    {
        public async Task<bool> Handle(RefundBookingCommand request, CancellationToken cancellationToken)
        {
            var booking = await db.Bookings
                .Include(b => b.Event)
                    .ThenInclude(e => e.Organizer)
                .Include(b => b.Tickets)
                .FirstOrDefaultAsync(b => b.Id == request.BookingId, cancellationToken);

            if (booking is null)
                return false;

            if (booking.Status is not (BookingStatus.Confirmed or BookingStatus.RefundPending) ||
                string.IsNullOrWhiteSpace(booking.PaymentIntentId))
            {
                return false;
            }

            // Verify ownership unless caller is PlatformAdmin
            if (!request.IsAdmin && booking.Event.Organizer.Auth0UserId != request.RequestedByAuth0UserId)
                throw new UnauthorizedAccessException("You do not own this event.");

            // Prevent refunding tickets already scanned at the venue gate
            if (booking.Tickets.Any(t => t.Status == TicketStatus.CheckedIn))
                throw new InvalidOperationException("Cannot refund a booking after tickets have been checked in.");

            // Prevent duplicate refund requests and retain an auditable state during provider initiation
            if (booking.Status == BookingStatus.RefundPending)
                return true;

            booking.Status = BookingStatus.RefundPending;
            await db.SaveChangesAsync(cancellationToken);

            try
            {
                var gateway = gatewayFactory.GetGateway(booking.PaymentProvider);
                await gateway.RefundPaymentAsync(booking.PaymentIntentId, cancellationToken);
                return true;
            }
            catch
            {
                booking.Status = BookingStatus.Confirmed;
                await db.SaveChangesAsync(cancellationToken);
                throw;
            }
        }
    }

    // 2. Command: Finalize Database & SignalR State Upon Verified Refund Webhook
    public record ProcessChargeRefundedCommand(string ExternalTransactionId) : IRequest<Unit>;

    public class ProcessChargeRefundedHandler(
        IAppDbContext db,
        ISeatNotificationService seatNotifier) : IRequestHandler<ProcessChargeRefundedCommand, Unit>
    {
        public async Task<Unit> Handle(ProcessChargeRefundedCommand request, CancellationToken cancellationToken)
        {
            var booking = await db.Bookings
                .Include(b => b.Tickets)
                    .ThenInclude(t => t.Seat)
                .FirstOrDefaultAsync(b => b.PaymentIntentId == request.ExternalTransactionId, cancellationToken);

            // Idempotency check
            if (booking is null || booking.Status == BookingStatus.Refunded)
                return Unit.Value;

            booking.Status = BookingStatus.Refunded;

            var releasedSeatIds = new List<Guid>();
            foreach (var ticket in booking.Tickets)
            {
                ticket.Status = TicketStatus.Revoked;
                ticket.Seat.Status = SeatStatus.Available;
                releasedSeatIds.Add(ticket.SeatId);
            }

            await db.SaveChangesAsync(cancellationToken);

            // Broadcast "Available" in real time via SignalR
            foreach (var seatId in releasedSeatIds)
            {
                await seatNotifier.NotifySeatStatusChangedAsync(booking.EventId, seatId, "Available", null);
            }

            return Unit.Value;
        }
    }
}
