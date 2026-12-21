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

            // 2. Stripe Webhook Listener (Handles Checkout Completed & Charge Refunded)
            app.MapPost("/api/webhooks/payments/{provider}",
                async (string provider, HttpRequest request, IPaymentGatewayFactory gatewayFactory, IMediator mediator) =>
                {
                    var rawBody = await new StreamReader(request.Body).ReadToEndAsync();
                    var headers = request.Headers.ToDictionary(
                        h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase);

                    PaymentWebhookResult webhookResult;
                    try
                    {
                        var gateway = gatewayFactory.GetGateway(provider);
                        webhookResult = gateway.ParseWebhook(rawBody, headers);
                    }
                    catch (Exception ex)
                    {
                        return Results.BadRequest($"Webhook verification failed: {ex.Message}");
                    }

                    switch (webhookResult.Action)
                    {
                        case WebhookAction.PaymentSucceeded when webhookResult.BookingId.HasValue:
                            await mediator.Send(new FulfillBookingCommand(
                                webhookResult.BookingId.Value, webhookResult.ExternalTransactionId!));
                            break;

                        case WebhookAction.PaymentRefunded when !string.IsNullOrEmpty(webhookResult.ExternalTransactionId):
                            await mediator.Send(new ProcessChargeRefundedCommand(webhookResult.ExternalTransactionId));
                            break;
                    }

                    return Results.Ok();
                });

            // 5. Organizer / Admin: Issue Full Refund for a Confirmed Booking
            app.MapPost("/api/organizer/bookings/{bookingId:guid}/refund",
                async (Guid bookingId, ClaimsPrincipal user, IMediator mediator) =>
                {
                    var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
                    var isAdmin = user.IsInRole("PlatformAdmin");

                    var refunded = await mediator.Send(new RefundBookingCommand(bookingId, userId, isAdmin));
                    return refunded
                        ? Results.Ok(new { Message = "Refund initiated with Stripe. Seats will reopen automatically." })
                        : Results.BadRequest(new { Message = "Booking is not eligible for a refund." });
                }).RequireAuthorization("OrganizerOnly");


            // 3. Authenticated Buyer: List My Confirmed Tickets
            //app.MapGet("/api/my-tickets", async (ClaimsPrincipal user, IAppDbContext db) =>
            //{
            //    var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            //    var tickets = await db.Tickets
            //        .AsNoTracking()
            //        .Where(t => t.Booking.AttendeeAuth0Id == userId && t.Booking.Status == BookingStatus.Confirmed)
            //        .OrderByDescending(t => t.Booking.ConfirmedAtUtc)
            //        .Select(t => new
            //        {
            //            t.Id,
            //            EventTitle = t.Event.Title,
            //            EventStartUtc = t.Event.StartTimeUtc,
            //            VenueName = t.Event.Venue.Name,
            //            t.Event.Venue.City,
            //            t.Seat.Section,
            //            t.Seat.Row,
            //            SeatNumber = t.Seat.Number,
            //            t.QrCodePayload,
            //            Status = t.Status.ToString()
            //        })
            //        .ToListAsync();

            //    return Results.Ok(tickets);
            //}).RequireAuthorization();

            // 3. Authenticated Buyer: Reconcile Pending Payments & Get My Tickets
            app.MapGet("/api/my-tickets", async (ClaimsPrincipal user, IMediator mediator) =>
            {
                var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
                var overview = await mediator.Send(new GetMyTicketsWithReconciliationQuery(userId));
                return Results.Ok(overview);
            }).RequireAuthorization();

            // 4. Authenticated Buyer: Cancel Unpaid Pending Booking & Release Seats
            app.MapDelete("/api/bookings/{bookingId:guid}/pending",
                async (Guid bookingId, ClaimsPrincipal user, IMediator mediator) =>
                {
                    var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
                    var cancelled = await mediator.Send(new CancelPendingBookingCommand(bookingId, userId));
                    return cancelled ? Results.NoContent() : Results.NotFound();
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
