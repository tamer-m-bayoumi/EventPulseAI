using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Domain.Entities;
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
    // 1. Command: Initiate Stripe Checkout for Locked Seats
    public record CreateCheckoutCommand(
        Guid EventId,
        string UserId,
        string AttendeeName,
        string AttendeeEmail,
        string? AttendeePhone,
        string WebBaseUrl) : IRequest<string>; // Returns Stripe Checkout URL

    public class CreateCheckoutHandler(
        IAppDbContext db,
        ISeatLockService lockService,
        IPaymentService paymentService) : IRequestHandler<CreateCheckoutCommand, string>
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
                Status = BookingStatus.PendingPayment
            };

            // Create placeholder tickets linked to the booking (activated upon webhook)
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

            return await paymentService.CreateCheckoutSessionAsync(
                booking.Id,
                ev.Title,
                request.AttendeeEmail,
                lineItems,
                successUrl: $"{request.WebBaseUrl}/my-tickets?bookingId={booking.Id}&success=true",
                cancelUrl: $"{request.WebBaseUrl}/events/{ev.Id}",
                cancellationToken);
        }
    }

    // 2. Command: Fulfill Booking Upon Verified Stripe Webhook
    public record FulfillBookingCommand(Guid BookingId, string StripePaymentIntentId) : IRequest<Unit>;

    public class FulfillBookingHandler(
        IAppDbContext db,
        ISeatLockService lockService,
        ISeatNotificationService seatNotifier,
        ITicketGeneratorService ticketGenerator,
        INotificationService notificationService) : IRequestHandler<FulfillBookingCommand, Unit>
    {
        public async Task<Unit> Handle(FulfillBookingCommand request, CancellationToken cancellationToken)
        {
            var booking = await db.Bookings
                .Include(b => b.Event)
                    .ThenInclude(e => e.Venue)
                .Include(b => b.Tickets)
                    .ThenInclude(t => t.Seat)
                .FirstOrDefaultAsync(b => b.Id == request.BookingId, cancellationToken);

            // Idempotency check: Ignore duplicate Stripe webhook deliveries
            if (booking is null || booking.Status == BookingStatus.Confirmed)
                return Unit.Value;

            booking.Status = BookingStatus.Confirmed;
            booking.StripePaymentIntentId = request.StripePaymentIntentId;
            booking.ConfirmedAtUtc = DateTime.UtcNow;

            foreach (var ticket in booking.Tickets)
            {
                // Permanently mark seat as Sold in Neon PostgreSQL
                ticket.Seat.Status = SeatStatus.Sold;
                ticket.QrCodePayload = ticketGenerator.GenerateSignedQrPayload(ticket.Id, booking.EventId);
            }

            await db.SaveChangesAsync(cancellationToken);

            // Release temporary Redis locks and broadcast "Sold" via SignalR
            foreach (var ticket in booking.Tickets)
            {
                await lockService.ReleaseSeatLockAsync(booking.EventId, ticket.SeatId, booking.AttendeeAuth0Id);
                await seatNotifier.NotifySeatStatusChangedAsync(booking.EventId, ticket.SeatId, "Sold", null);

                // Generate PDF Ticket and Email it via Resend
                var pdfBytes = ticketGenerator.GenerateTicketPdf(ticket, booking.Event, ticket.Seat, booking);
                await notificationService.SendTicketEmailAsync(
                    booking.AttendeeEmail,
                    booking.AttendeeName,
                    booking.Event.Title,
                    pdfBytes,
                    $"Ticket-{ticket.Seat.Row}{ticket.Seat.Number}.pdf");
            }

            // Send SMS confirmation via Twilio (if phone number provided)
            await notificationService.SendBookingSmsAsync(
                booking.AttendeePhone,
                booking.AttendeeName,
                booking.Event.Title,
                booking.Tickets.Count);

            return Unit.Value;
        }
    }
}
