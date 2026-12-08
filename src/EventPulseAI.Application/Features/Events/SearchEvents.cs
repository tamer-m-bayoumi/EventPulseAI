using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Pgvector.EntityFrameworkCore;

namespace EventPulseAI.Application.Features.Events
{
    public record EventSummaryDto(
    Guid Id,
    string Title,
    string Category,
    string? BannerUrl,
    DateTime StartTimeUtc,
    DateTime EndTimeUtc,
    string VenueName,
    string City,
    decimal StartingPrice,
    string Currency);

    public record SearchEventsQuery(
        string? Query,
        string? Category,
        string? City = null,
        bool UpcomingOnly = true) : IRequest<List<EventSummaryDto>>;

    public class SearchEventsHandler(IAppDbContext db, IAiEmbeddingService aiService)
        : IRequestHandler<SearchEventsQuery, List<EventSummaryDto>>
    {
        public async Task<List<EventSummaryDto>> Handle(SearchEventsQuery request, CancellationToken cancellationToken)
        {
            var queryable = db.Events
                .AsNoTracking()
                .Where(e => e.Status == EventStatus.Published);

            if (request.UpcomingOnly)
                queryable = queryable.Where(e => e.EndTimeUtc >= DateTime.UtcNow);

            if (!string.IsNullOrWhiteSpace(request.Category) && request.Category != "All")
                queryable = queryable.Where(e => e.Category == request.Category);

            if (!string.IsNullOrWhiteSpace(request.City))
                queryable = queryable.Where(e => EF.Functions.ILike(e.Venue.City, $"%{request.City}%"));

            // Hybrid AI Semantic Search + Keyword Match
            if (!string.IsNullOrWhiteSpace(request.Query))
            {
                var queryVector = await aiService.GenerateEmbeddingAsync(request.Query, cancellationToken);
                var term = $"%{request.Query}%";

                queryable = queryable
                    .Where(e => e.SearchEmbedding != null &&
                               (e.SearchEmbedding.CosineDistance(queryVector) < 0.65 ||
                                EF.Functions.ILike(e.Title, term) ||
                                EF.Functions.ILike(e.Description, term) ||
                                EF.Functions.ILike(e.Venue.City, term)))
                    .OrderBy(e => e.SearchEmbedding!.CosineDistance(queryVector))
                    .Take(12);
            }
            else
            {
                queryable = queryable.OrderBy(e => e.StartTimeUtc).Take(20);
            }

            return await queryable
                .Select(e => new EventSummaryDto(
                    e.Id,
                    e.Title,
                    e.Category,
                    e.BannerUrl,
                    e.StartTimeUtc,
                    e.EndTimeUtc,
                    e.Venue.Name,
                    e.Venue.City,
                    e.Seats.Any() ? e.Seats.Min(s => s.Price) : 0m,
                    e.Seats.Select(s => s.Currency).FirstOrDefault() ?? "AED"))
                .ToListAsync(cancellationToken);
        }
    }
}
