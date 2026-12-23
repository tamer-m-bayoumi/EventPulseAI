using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Domain.Entities;
using EventPulseAI.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Features.Bookings
{
    // 1. Command: Initiate Checkout via Selected or Default Payment Gateway
    public record CreateCheckoutCommand(
        Guid EventId,
        string UserId,
        string AttendeeName,
        string AttendeeEmail,
        string? AttendeePhone,
        string WebBaseUrl,
        string? PaymentProvider = null) : IRequest<string>; // Returns hosted Checkout URL

    public class CreateCheckoutHandler(
        IAppDbContext db,
        ISeatLockService lockService,
        IPaymentGatewayFactory gatewayFactory) : IRequestHandler<CreateCheckoutCommand, string>
    {
        public async Task<string> Handle(CreateCheckoutCommand request, CancellationToken cancellationToken)
        {
            var ev = await db.Events
                .Include(e => e.Seats)
                .FirstOrDefaultAsync(e => e.Id == request.EventId, cancellationToken)
                ?? throw new InvalidOperationException("Event not found.");

            // Find all seats currently locked by this user in Redis
            var activeLocks = await lockService.GetActiveLocksForEventAsync(request.EventId);
            var myLockedSeatIds = activeLocks
                .Where(kv => kv.Value == request.UserId)
                .Select(kv => kv.Key)
                .ToHashSet();

            var selectedSeats = ev.Seats
                .Where(s => myLockedSeatIds.Contains(s.Id) && s.Status == SeatStatus.Available)
                .ToList();

            if (selectedSeats.Count == 0)
                throw new InvalidOperationException("Your seat hold has expired or no seats are selected.");

            // Resolve requested payment gateway (e.g., "Stripe", "PayTabs", "Tabby") or default
            var gateway = gatewayFactory.GetGateway(request.PaymentProvider);

            var totalAmount = selectedSeats.Sum(s => s.Price);
            var platformFee = Math.Round(totalAmount * 0.05m, 2); // 5% platform commission
            var currency = selectedSeats.First().Currency;

            var booking = new Booking
            {
                EventId = ev.Id,
                AttendeeAuth0Id = request.UserId,
                AttendeeName = request.AttendeeName,
                AttendeeEmail = request.AttendeeEmail,
                AttendeePhone = request.AttendeePhone,
                TotalAmount = totalAmount,
                PlatformFeeAmount = platformFee,
                Currency = currency,
                PaymentProvider = gateway.ProviderName,
                Status = BookingStatus.PendingPayment
            };

            // Create placeholder tickets linked to the booking (activated upon webhook or reconciliation)
            foreach (var seat in selectedSeats)
            {
                booking.Tickets.Add(new Ticket
                {
                    BookingId = booking.Id,
                    EventId = ev.Id,
                    SeatId = seat.Id,
                    QrCodePayload = $"PENDING-{Guid.NewGuid()}"
                });
            }

            db.Bookings.Add(booking);
            await db.SaveChangesAsync(cancellationToken);

            var lineItems = selectedSeats
                .Select(s => new CheckoutLineItem($"{ev.Title} ({s.Section} - {s.Row}{s.Number})", s.Price, s.Currency))
                .ToList();

            try
            {
                var checkoutSession = await gateway.CreateCheckoutSessionAsync(
                    booking.Id,
                    ev.Title,
                    request.AttendeeEmail,
                    lineItems,
                    successUrl: $"{request.WebBaseUrl}/my-tickets?bookingId={booking.Id}&success=true",
                    cancelUrl: $"{request.WebBaseUrl}/events/{ev.Id}",
                    cancellationToken);

                booking.PaymentIntentId = checkoutSession.ExternalSessionId;
                await db.SaveChangesAsync(cancellationToken);

                return checkoutSession.CheckoutUrl;
            }
            catch
            {
                booking.Status = BookingStatus.Cancelled;
                await db.SaveChangesAsync(cancellationToken);

                foreach (var ticket in booking.Tickets)
                    await lockService.ReleaseSeatLockAsync(request.EventId, ticket.SeatId, request.UserId);

                throw;
            }
        }
    }

    // 2. Command: Fulfill Booking Upon Verified Payment Webhook or Active Reconciliation
    public record FulfillBookingCommand(Guid BookingId, string ExternalTransactionId) : IRequest<Unit>;

    public class FulfillBookingHandler(
        IAppDbContext db,
        ISeatLockService lockService,
        ISeatNotificationService seatNotifier,
        ITicketGeneratorService ticketGenerator,
        IPaymentGatewayFactory gatewayFactory,
        ILogger<FulfillBookingHandler> logger) : IRequestHandler<FulfillBookingCommand, Unit>
    {
        public async Task<Unit> Handle(FulfillBookingCommand request, CancellationToken cancellationToken)
        {
            Booking? booking = null;
            bool confirmationPersisted = false;

            try
            {
                booking = await db.Bookings
                    .Include(b => b.Event)
                        .ThenInclude(e => e.Venue)
                    .Include(b => b.Tickets)
                        .ThenInclude(t => t.Seat)
                    .FirstOrDefaultAsync(b => b.Id == request.BookingId, cancellationToken);

                // Idempotency check: Ignore duplicate confirmed/refunded orders.
                if (booking is null || booking.Status == BookingStatus.Confirmed || booking.Status == BookingStatus.Refunded || booking.Status == BookingStatus.RefundPending)
                    return Unit.Value;

                // Compensating Transaction: refund if another buyer purchased any seat mid-checkout.
                bool anySeatAlreadySold = booking.Tickets.Any(t => t.Seat.Status == SeatStatus.Sold);
                if (anySeatAlreadySold)
                {
                    booking.Status = BookingStatus.RefundPending;
                    booking.PaymentIntentId = request.ExternalTransactionId;
                    await db.SaveChangesAsync(cancellationToken);

                    var gateway = gatewayFactory.GetGateway(booking.PaymentProvider);
                    await gateway.RefundPaymentAsync(request.ExternalTransactionId, cancellationToken);

                    booking.Status = BookingStatus.Refunded;
                    await db.SaveChangesAsync(cancellationToken);
                    return Unit.Value;
                }

                booking.Status = BookingStatus.Confirmed;
                booking.PaymentIntentId = request.ExternalTransactionId;
                booking.ConfirmedAtUtc = DateTime.UtcNow;

                foreach (var ticket in booking.Tickets)
                {
                    ticket.Seat.Status = SeatStatus.Sold;
                    ticket.QrCodePayload = ticketGenerator.GenerateSignedQrPayload(ticket.Id, booking.EventId);
                }

                await db.SaveChangesAsync(cancellationToken);
                confirmationPersisted = true;

                foreach (var ticket in booking.Tickets)
                {
                    await lockService.ReleaseSeatLockAsync(booking.EventId, ticket.SeatId, booking.AttendeeAuth0Id);
                    await seatNotifier.NotifySeatStatusChangedAsync(booking.EventId, ticket.SeatId, "Sold", null);

                    db.OutboxMessages.Add(new OutboxMessage
                    {
                        BookingId = booking.Id,
                        TicketId = ticket.Id,
                        MessageType = "SendTicketEmail",
                        Payload = ticket.Id.ToString()
                    });
                }

                db.OutboxMessages.Add(new OutboxMessage
                {
                    BookingId = booking.Id,
                    MessageType = "SendBookingSms",
                    Payload = booking.Id.ToString()
                });

                await db.SaveChangesAsync(cancellationToken);
                return Unit.Value;
            }
            catch (Exception ex)
            {
                logger.LogError(ex,
                    "Failed to fulfill booking {BookingId} for external transaction {ExternalTransactionId}",
                    request.BookingId,
                    request.ExternalTransactionId);

                if (booking is not null && booking.Status == BookingStatus.RefundPending)
                {
                    booking.Status = BookingStatus.PendingPayment;

                    try
                    {
                        await db.SaveChangesAsync(cancellationToken);
                    }
                    catch (Exception rollbackException)
                    {
                        logger.LogCritical(rollbackException,
                            "Failed to roll back refund-pending booking {BookingId} after refund initiation failure",
                            request.BookingId);
                    }
                }

                if (booking is not null && !confirmationPersisted && booking.Status == BookingStatus.Confirmed)
                {
                    booking.Status = BookingStatus.PendingPayment;

                    foreach (var ticket in booking.Tickets)
                        ticket.Seat.Status = SeatStatus.Available;

                    try
                    {
                        await db.SaveChangesAsync(cancellationToken);
                    }
                    catch (Exception rollbackException)
                    {
                        logger.LogCritical(rollbackException,
                            "Failed to roll back booking {BookingId} after fulfillment failure",
                            request.BookingId);
                    }
                }

                throw;
            }
        }
    }
}
