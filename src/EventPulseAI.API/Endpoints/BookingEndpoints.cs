using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Application.Features.Bookings;
using EventPulseAI.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Stripe.Checkout;
using System.Security.Claims;

namespace EventPulseAI.API.Endpoints
{
    public static class BookingEndpoints
    {
        public static void MapBookingEndpoints(this WebApplication app)
        {
            // 1. Authenticated Buyer: Start Stripe Checkout
            app.MapPost("/api/bookings/checkout", async (CheckoutRequestDto dto, ClaimsPrincipal user, IMediator mediator) =>
            {
                var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
                var name = user.Identity?.Name ?? dto.AttendeeName;
                var email = user.FindFirstValue(ClaimTypes.Email) ?? dto.AttendeeEmail;

                var checkoutUrl = await mediator.Send(new CreateCheckoutCommand(
                    dto.EventId, userId, name, email, dto.AttendeePhone, dto.WebBaseUrl));

                return Results.Ok(new { CheckoutUrl = checkoutUrl });
            }).RequireAuthorization();

            // 2. Stripe Webhook Listener (Anonymous — Verified via Stripe-Signature Header)
            app.MapPost("/api/webhooks/stripe", async (HttpRequest request, IConfiguration config, IMediator mediator) =>
            {
                var json = await new StreamReader(request.Body).ReadToEndAsync();
                var stripeSignature = request.Headers["Stripe-Signature"];
                var webhookSecret = config["Stripe:WebhookSecret"];

                Event stripeEvent;
                try
                {
                    stripeEvent = EventUtility.ConstructEvent(json, stripeSignature, webhookSecret, throwOnApiVersionMismatch: false);
                }
                catch (StripeException ex)
                {
                    return Results.BadRequest($"Webhook signature verification failed: {ex.Message}");
                }

                if (stripeEvent.Type == EventTypes.CheckoutSessionCompleted)
                {
                    var session = stripeEvent.Data.Object as Session;
                    if (session?.Metadata != null &&
                        session.Metadata.TryGetValue("booking_id", out var bookingIdStr) &&
                        Guid.TryParse(bookingIdStr, out var bookingId))
                    {
                        await mediator.Send(new FulfillBookingCommand(bookingId, session.PaymentIntentId ?? session.Id));
                    }
                }

                return Results.Ok();
            });

            // 3. Authenticated Buyer: List My Confirmed Tickets
            app.MapGet("/api/my-tickets", async (ClaimsPrincipal user, IAppDbContext db) =>
            {
                var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
                var tickets = await db.Tickets
                    .AsNoTracking()
                    .Where(t => t.Booking.AttendeeAuth0Id == userId && t.Booking.Status == BookingStatus.Confirmed)
                    .OrderByDescending(t => t.Booking.ConfirmedAtUtc)
                    .Select(t => new
                    {
                        t.Id,
                        EventTitle = t.Event.Title,
                        EventStartUtc = t.Event.StartTimeUtc,
                        VenueName = t.Event.Venue.Name,
                        City = t.Event.Venue.City,
                        t.Seat.Section,
                        t.Seat.Row,
                        SeatNumber = t.Seat.Number,
                        t.QrCodePayload,
                        Status = t.Status.ToString()
                    })
                    .ToListAsync();

                return Results.Ok(tickets);
            }).RequireAuthorization();

            // 4. Authenticated Buyer: Download Ticket PDF
            app.MapGet("/api/tickets/{ticketId:guid}/pdf", async (
                Guid ticketId, ClaimsPrincipal user, IAppDbContext db, ITicketGeneratorService pdfService) =>
            {
                var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
                var ticket = await db.Tickets
                    .Include(t => t.Booking)
                    .Include(t => t.Event).ThenInclude(e => e.Venue)
                    .Include(t => t.Seat)
                    .FirstOrDefaultAsync(t => t.Id == ticketId && t.Booking.AttendeeAuth0Id == userId);

                if (ticket is null) return Results.NotFound();

                var pdfBytes = pdfService.GenerateTicketPdf(ticket, ticket.Event, ticket.Seat, ticket.Booking);
                return Results.File(pdfBytes, "application/pdf", $"EventPulse-Ticket-{ticket.Seat.Row}{ticket.Seat.Number}.pdf");
            }).RequireAuthorization();
        }

        public record CheckoutRequestDto(Guid EventId, string AttendeeName, string AttendeeEmail, string? AttendeePhone, string WebBaseUrl);
    }
}
