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
    public record PendingBookingDto(
    Guid BookingId,
    Guid EventId,
    string EventTitle,
    string SeatsSummary,
    decimal TotalAmount,
    string Currency,
    DateTime CreatedAtUtc,
    bool IsSeatHoldStillActive,
    string? CheckoutUrl);

    public record MyTicketsOverviewDto(
        List<ConfirmedTicketDto> ConfirmedTickets,
        List<PendingBookingDto> PendingBookings,
        int AutoReconciledCount);

    public record ConfirmedTicketDto(
        Guid Id,
        string EventTitle,
        DateTime EventStartUtc,
        string VenueName,
        string City,
        string Section,
        string Row,
        string SeatNumber,
        string QrCodePayload,
        string Status);

    // 1. Query: Reconciles Pending Bookings with Payment Gateway + Returns Confirmed & Pending Lists
    public record GetMyTicketsWithReconciliationQuery(string Auth0UserId) : IRequest<MyTicketsOverviewDto>;

    public class GetMyTicketsWithReconciliationHandler(
        IAppDbContext db,
        IPaymentGatewayFactory gatewayFactory,
        ISeatLockService lockService,
        IMediator mediator) : IRequestHandler<GetMyTicketsWithReconciliationQuery, MyTicketsOverviewDto>
    {
        public async Task<MyTicketsOverviewDto> Handle(GetMyTicketsWithReconciliationQuery request, CancellationToken cancellationToken)
        {
            // Step A: Find any bookings still marked PendingPayment for this user
            var pendingBookings = await db.Bookings
                .Include(b => b.Event)
                .Include(b => b.Tickets).ThenInclude(t => t.Seat)
                .Where(b => b.AttendeeAuth0Id == request.Auth0UserId && b.Status == BookingStatus.PendingPayment)
                .OrderByDescending(b => b.CreatedAtUtc)
                .ToListAsync(cancellationToken);

            int reconciledCount = 0;

            var activeCheckoutUrls = new Dictionary<Guid, string?>();

            foreach (var pending in pendingBookings)
            {
                if (string.IsNullOrEmpty(pending.PaymentIntentId))
                {
                    if (pending.CreatedAtUtc < DateTime.UtcNow.AddMinutes(-15))
                        pending.Status = BookingStatus.Cancelled;
                    continue;
                }

                var gateway = gatewayFactory.GetGateway(pending.PaymentProvider);
                var verification = await gateway.VerifyCheckoutSessionAsync(pending.PaymentIntentId, cancellationToken);

                if (verification.IsPaid &&
                    !string.IsNullOrEmpty(verification.ExternalTransactionId))
                {
                    await mediator.Send(
                        new FulfillBookingCommand(
                            pending.Id,
                            verification.ExternalTransactionId),
                        cancellationToken);

                    var fulfillmentStatus = await db.Bookings
                        .AsNoTracking()
                        .Where(b => b.Id == pending.Id)
                        .Select(b => b.Status)
                        .FirstOrDefaultAsync(cancellationToken);

                    pending.Status = fulfillmentStatus;

                    if (fulfillmentStatus is not (BookingStatus.Refunded or BookingStatus.RefundPending))
                        reconciledCount++;
                }
                else if (pending.CreatedAtUtc < DateTime.UtcNow.AddMinutes(-15))
                {
                    pending.Status = BookingStatus.Cancelled;
                }
                else
                {
                    activeCheckoutUrls[pending.Id] = verification.CheckoutUrl;
                }
            }

            await db.SaveChangesAsync(cancellationToken);

            // Step B: Load all Confirmed Tickets (including any just self-healed above)
            var confirmedTickets = await db.Tickets
                .AsNoTracking()
                .Where(t => t.Booking.AttendeeAuth0Id == request.Auth0UserId && t.Booking.Status == BookingStatus.Confirmed)
                .OrderByDescending(t => t.Booking.ConfirmedAtUtc)
                .Select(t => new ConfirmedTicketDto(
                    t.Id,
                    t.Event.Title,
                    t.Event.StartTimeUtc,
                    t.Event.Venue.Name,
                    t.Event.Venue.City,
                    t.Seat.Section,
                    t.Seat.Row,
                    t.Seat.Number,
                    t.QrCodePayload,
                    t.Status.ToString()))
                .ToListAsync(cancellationToken);

            // Step C: Build remaining active PendingPayment bookings (within the 10-min hold window)
            var remainingPendingDtos = new List<PendingBookingDto>();
            foreach (var b in pendingBookings.Where(x => x.Status == BookingStatus.PendingPayment))
            {
                var activeLocks = await lockService.GetActiveLocksForEventAsync(b.EventId);
                bool stillLockedByUser = b.Tickets.All(t =>
                    activeLocks.TryGetValue(t.SeatId, out var owner) && owner == request.Auth0UserId);

                remainingPendingDtos.Add(new PendingBookingDto(
                    b.Id,
                    b.EventId,
                    b.Event.Title,
                    string.Join(", ", b.Tickets.Select(t => $"{t.Seat.Section} {t.Seat.Row}{t.Seat.Number}")),
                    b.TotalAmount,
                    b.Currency,
                    b.CreatedAtUtc,
                    stillLockedByUser,
                    activeCheckoutUrls.GetValueOrDefault(b.Id)));
            }

            return new MyTicketsOverviewDto(confirmedTickets, remainingPendingDtos, reconciledCount);
        }
    }

    // 2. Command: Allow Attendee to Cancel an Unpaid Pending Booking & Release Redis Locks
    public record CancelPendingBookingCommand(Guid BookingId, string Auth0UserId) : IRequest<bool>;

    public class CancelPendingBookingHandler(
        IAppDbContext db,
        ISeatLockService lockService,
        ISeatNotificationService seatNotifier) : IRequestHandler<CancelPendingBookingCommand, bool>
    {
        public async Task<bool> Handle(CancelPendingBookingCommand request, CancellationToken cancellationToken)
        {
            var booking = await db.Bookings
                .Include(b => b.Tickets)
                .FirstOrDefaultAsync(b => b.Id == request.BookingId &&
                                          b.AttendeeAuth0Id == request.Auth0UserId &&
                                          b.Status == BookingStatus.PendingPayment, cancellationToken);

            if (booking is null) return false;

            booking.Status = BookingStatus.Cancelled;
            await db.SaveChangesAsync(cancellationToken);

            // Immediately free the held seats in Redis & broadcast via SignalR
            foreach (var ticket in booking.Tickets)
            {
                bool released = await lockService.ReleaseSeatLockAsync(booking.EventId, ticket.SeatId, request.Auth0UserId);
                if (released)
                {
                    await seatNotifier.NotifySeatStatusChangedAsync(booking.EventId, ticket.SeatId, "Available", null);
                }
            }

            return true;
        }
    }
}
