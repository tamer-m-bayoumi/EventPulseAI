using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Application.Features.CheckIn;
using EventPulseAI.Application.Features.Events;
using MediatR;
using System.Security.Claims;

namespace EventPulseAI.API.Endpoints
{
    public static class OperationsEndpoints
    {
        public static void MapOperationsEndpoints(this WebApplication app)
        {
            // 1. Gate Scanner Staff: Validate QR Code & Check In Attendee
            app.MapPost("/api/checkin/scan", async (ScanRequestDto dto, ClaimsPrincipal user, IMediator mediator) =>
            {
                var staffId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
                var result = await mediator.Send(new ValidateTicketCheckInCommand(dto.QrPayload, staffId));
                return Results.Ok(result);
            }).RequireAuthorization("ScannerAccess");

            // 2. Organizer: Get Owned Events Analytics & Revenue Dashboard
            app.MapGet("/api/organizer/dashboard", async (ClaimsPrincipal user, IMediator mediator) =>
            {
                var userId = user.FindFirstValue(ClaimTypes.NameIdentifier)!;
                var dashboard = await mediator.Send(new GetOrganizerDashboardQuery(userId));
                return Results.Ok(dashboard);
            }).RequireAuthorization("OrganizerOnly");

            // 3. Organizer: AI Co-Pilot (Generates Title, Description & Pricing Recommendation)
            app.MapPost("/api/organizer/ai-copilot", async (CopilotRequestDto dto, IAiCopilotService copilot) =>
            {
                var suggestion = await copilot.GenerateEventPlanAsync(
                    dto.RoughIdea, dto.Category, dto.City, dto.VenueCapacity);
                return Results.Ok(suggestion);
            }).RequireAuthorization("OrganizerOnly");
        }

        public record ScanRequestDto(string QrPayload);
        public record CopilotRequestDto(string RoughIdea, string Category, string City, int VenueCapacity);
    }
}
