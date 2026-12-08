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

namespace EventPulseAI.Application.Features.Events
{
    public record CreateEventCommand(
    string Auth0UserId,
    Guid VenueId,
    string Title,
    string Description,
    string Category,
    string? BannerUrl,
    DateTime StartTimeUtc,
    DateTime EndTimeUtc,
    decimal BaseTicketPrice,
    string Currency = "AED") : IRequest<Guid>;

    public class CreateEventHandler(IAppDbContext db, IAiEmbeddingService aiService)
        : IRequestHandler<CreateEventCommand, Guid>
    {
        public async Task<Guid> Handle(CreateEventCommand request, CancellationToken cancellationToken)
        {
            var venue = await db.Venues
                .Include(v => v.Organizer)
                .FirstOrDefaultAsync(v => v.Id == request.VenueId && v.Organizer.Auth0UserId == request.Auth0UserId, cancellationToken)
                ?? throw new UnauthorizedAccessException("Venue not found or does not belong to you.");

            // 1. Generate 768-dim Gemini Embedding for AI Semantic Search
            var textToEmbed = $"Title: {request.Title}. Category: {request.Category}. City: {venue.City}. Description: {request.Description}";
            var embedding = await aiService.GenerateEmbeddingAsync(textToEmbed, cancellationToken);

            var newEvent = new Event
            {
                OrganizerId = venue.OrganizerId,
                VenueId = venue.Id,
                Title = request.Title,
                Description = request.Description,
                Category = request.Category,
                BannerUrl = request.BannerUrl,
                StartTimeUtc = DateTime.SpecifyKind(request.StartTimeUtc, DateTimeKind.Utc),
                EndTimeUtc = DateTime.SpecifyKind(request.EndTimeUtc, DateTimeKind.Utc),
                Status = EventStatus.Published,
                SearchEmbedding = embedding
            };

            // 2. Auto-generate numbered seats based on Venue Capacity (up to 100 for fast demo)
            int seatsToGenerate = Math.Min(venue.TotalCapacity, 100);
            for (int i = 1; i <= seatsToGenerate; i++)
            {
                newEvent.Seats.Add(new Seat
                {
                    Section = i <= 20 ? "VIP" : "Standard",
                    Row = ((char)('A' + (i - 1) / 10)).ToString(),
                    Number = ((i - 1) % 10 + 1).ToString(),
                    Price = i <= 20 ? request.BaseTicketPrice * 1.5m : request.BaseTicketPrice,
                    Currency = request.Currency,
                    Status = SeatStatus.Available
                });
            }

            db.Events.Add(newEvent);
            await db.SaveChangesAsync(cancellationToken);
            return newEvent.Id;
        }
    }
}
