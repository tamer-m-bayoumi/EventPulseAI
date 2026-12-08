using EventPulseAI.Application.Common.Interfaces;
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
    public record EventPerformanceDto(
    Guid EventId,
    string Title,
    DateTime StartTimeUtc,
    int TotalSeats,
    int SoldSeats,
    int CheckedInSeats,
    decimal GrossRevenue,
    decimal NetPayout);

    public record OrganizerDashboardDto(
        decimal TotalGrossRevenue,
        decimal TotalNetPayout,
        int TotalTicketsSold,
        int TotalCheckedIn,
        List<EventPerformanceDto> Events);

    public record GetOrganizerDashboardQuery(string Auth0UserId) : IRequest<OrganizerDashboardDto>;

    public class GetOrganizerDashboardHandler(IAppDbContext db)
        : IRequestHandler<GetOrganizerDashboardQuery, OrganizerDashboardDto>
    {
        public async Task<OrganizerDashboardDto> Handle(GetOrganizerDashboardQuery request, CancellationToken cancellationToken)
        {
            // Strictly scoped to events owned by the logged-in Organizer
            var ownedEvents = await db.Events
                .AsNoTracking()
                .Where(e => e.Organizer.Auth0UserId == request.Auth0UserId)
                .OrderByDescending(e => e.StartTimeUtc)
                .Select(e => new
                {
                    e.Id,
                    e.Title,
                    e.StartTimeUtc,
                    TotalSeats = e.Seats.Count,
                    SoldSeats = e.Seats.Count(s => s.Status == SeatStatus.Sold),
                    CheckedInSeats = db.Tickets.Count(t => t.EventId == e.Id && t.Status == TicketStatus.CheckedIn),
                    GrossRevenue = e.Bookings
                        .Where(b => b.Status == BookingStatus.Confirmed)
                        .Sum(b => (decimal?)b.TotalAmount) ?? 0m,
                    PlatformFees = e.Bookings
                        .Where(b => b.Status == BookingStatus.Confirmed)
                        .Sum(b => (decimal?)b.PlatformFeeAmount) ?? 0m
                })
                .ToListAsync(cancellationToken);

            var eventStats = ownedEvents
                .Select(e => new EventPerformanceDto(
                    e.Id,
                    e.Title,
                    e.StartTimeUtc,
                    e.TotalSeats,
                    e.SoldSeats,
                    e.CheckedInSeats,
                    e.GrossRevenue,
                    e.GrossRevenue - e.PlatformFees))
                .ToList();

            return new OrganizerDashboardDto(
                TotalGrossRevenue: eventStats.Sum(x => x.GrossRevenue),
                TotalNetPayout: eventStats.Sum(x => x.NetPayout),
                TotalTicketsSold: eventStats.Sum(x => x.SoldSeats),
                TotalCheckedIn: eventStats.Sum(x => x.CheckedInSeats),
                Events: eventStats);
        }
    }
}
