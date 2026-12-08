using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Application.Features.Bookings;
using EventPulseAI.Application.Features.Events;
using EventPulseAI.Application.Features.Venues;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace EventPulseAI.API.Endpoints
{
    public static class EventEndpoints
    {
        public static void MapEventEndpoints(this WebApplication app)
        {
            // Public AI Semantic Search & Event Listing (Powers Home.razor)
            app.MapGet("/api/events", async (string? query, string? category, IMediator mediator) =>
            {
                var results = await mediator.Send(new SearchEventsQuery(query, category));
                return Results.Ok(results);
            });

            // Public: Get Event Details & Live Seat Map
            app.MapGet("/api/events/{id:guid}", async (Guid id, IMediator mediator) =>
            {
                var details = await mediator.Send(new GetEventDetailsQuery(id));
                return details is not null ? Results.Ok(details) : Results.NotFound();
            });

            // Authenticated Attendee: Lock a Seat for 10 Minutes
            app.MapPost("/api/events/{eventId:guid}/seats/{seatId:guid}/lock",
                async (Guid eventId, Guid seatId, ClaimsPrincipal user, IMediator mediator) =>
                {
                    var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
                    var success = await mediator.Send(new ToggleSeatLockCommand(eventId, seatId, userId, Lock: true));
                    return success
                        ? Results.Ok(new { Message = "Seat locked for 10 minutes." })
                        : Results.Conflict(new { Message = "Seat was just taken by another user." });
                }).RequireAuthorization();

            // Authenticated Attendee: Release a Locked Seat
            app.MapDelete("/api/events/{eventId:guid}/seats/{seatId:guid}/lock",
                async (Guid eventId, Guid seatId, ClaimsPrincipal user, IMediator mediator) =>
                {
                    var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
                    await mediator.Send(new ToggleSeatLockCommand(eventId, seatId, userId, Lock: false));
                    return Results.Ok();
                }).RequireAuthorization();


            // Organizer: List My Venues
            app.MapGet("/api/organizer/venues", async (ClaimsPrincipal user, IAppDbContext db) =>
            {
                var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
                var venues = await db.Venues
                    .Where(v => v.Organizer.Auth0UserId == userId)
                    .Select(v => new { v.Id, v.Name, v.City, v.TotalCapacity, v.Address, v.Country, EventCount = v.Events.Count })
                    .ToListAsync();
                return Results.Ok(venues);
            }).RequireAuthorization("OrganizerOnly");

            // Organizer: Create Venue
            app.MapPost("/api/organizer/venues", async (CreateVenueDto dto, ClaimsPrincipal user, IMediator mediator) =>
            {
                var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
                var email = user.FindFirstValue(ClaimTypes.Email) ?? "organizer@eventpulse.com";

                var id = await mediator.Send(new CreateVenueCommand(
                    userId, email, dto.Name, dto.Address, dto.City, dto.Country, dto.TotalCapacity));
                return Results.Created($"/api/organizer/venues/{id}", new { Id = id });
            }).RequireAuthorization("OrganizerOnly");

            // Organizer: Create Event (Triggers Gemini AI Vector Embedding + Seat Generation)
            app.MapPost("/api/organizer/events", async (CreateEventDto dto, ClaimsPrincipal user, IMediator mediator) =>
            {
                var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
                var id = await mediator.Send(new CreateEventCommand(
                    userId, dto.VenueId, dto.Title, dto.Description, dto.Category,
                    dto.BannerUrl, dto.StartTimeUtc, dto.EndTimeUtc, dto.BaseTicketPrice, dto.Currency));
                return Results.Created($"/api/events/{id}", new { Id = id });
            }).RequireAuthorization("OrganizerOnly");

            // Organizer: Upload Event Banner to Cloudinary
            app.MapPost("/api/organizer/events/banner", async (IFormFile file, IImageStorageService storage) =>
            {
                if (file.Length == 0 || file.Length > 5 * 1024 * 1024)
                    return Results.BadRequest("Image must be between 1 byte and 5 MB.");

                await using var stream = file.OpenReadStream();
                var url = await storage.UploadEventBannerAsync(stream, file.FileName);
                return Results.Ok(new { Url = url });
            })
            .RequireAuthorization("OrganizerOnly")
            .DisableAntiforgery();

            // Organizer: Delete Venue (Only if no events are attached)
            app.MapDelete("/api/organizer/venues/{id:guid}", async (Guid id, ClaimsPrincipal user, IAppDbContext db) =>
            {
                var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
                var venue = await db.Venues
                    .Include(v => v.Events)
                    .FirstOrDefaultAsync(v => v.Id == id && v.Organizer.Auth0UserId == userId);

                if (venue is null) return Results.NotFound();
                if (venue.Events.Count > 0)
                    return Results.BadRequest(new { Message = "Cannot delete a venue that already has scheduled events." });

                db.Venues.Remove(venue);
                await db.SaveChangesAsync();
                return Results.NoContent();
            }).RequireAuthorization("OrganizerOnly");

        }

        public record CreateVenueDto(string Name, string Address, string City, string Country, int TotalCapacity);
        public record CreateEventDto(
            Guid VenueId, string Title, string Description, string Category,
            string? BannerUrl, DateTime StartTimeUtc, DateTime EndTimeUtc,
            decimal BaseTicketPrice, string Currency);
    }
}
