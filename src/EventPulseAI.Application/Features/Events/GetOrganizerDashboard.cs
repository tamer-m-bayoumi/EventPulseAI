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

    public record OrganizerBookingDto(
        Guid BookingId,
        string EventTitle,
        string AttendeeName,
        string AttendeeEmail,
        string SeatsSummary,
        decimal TotalAmount,
        string Currency,
        string Status,
        bool HasCheckedInTickets,
        DateTime? ConfirmedAtUtc);

    public record OrganizerDashboardDto(
        decimal TotalGrossRevenue,
        decimal TotalNetPayout,
        int TotalTicketsSold,
        int TotalCheckedIn,
        List<EventPerformanceDto> Events,
        List<OrganizerBookingDto> RecentBookings);

    public record GetOrganizerDashboardQuery(string Auth0UserId) : IRequest<OrganizerDashboardDto>;

    public class GetOrganizerDashboardHandler(IAppDbContext db)
        : IRequestHandler<GetOrganizerDashboardQuery, OrganizerDashboardDto>
    {
        public async Task<OrganizerDashboardDto> Handle(GetOrganizerDashboardQuery request, CancellationToken cancellationToken)
        {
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
                    e.Id, e.Title, e.StartTimeUtc, e.TotalSeats,
                    e.SoldSeats, e.CheckedInSeats, e.GrossRevenue, e.GrossRevenue - e.PlatformFees))
                .ToList();

            // Load recent bookings for all events owned by this organizer
            var recentBookingsRaw = await db.Bookings
                .AsNoTracking()
                .Where(b => b.Event.Organizer.Auth0UserId == request.Auth0UserId &&
                            (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.Refunded))
                .OrderByDescending(b => b.ConfirmedAtUtc)
                .Take(25)
                .Select(b => new
                {
                    b.Id,
                    EventTitle = b.Event.Title,
                    b.AttendeeName,
                    b.AttendeeEmail,
                    SeatLabels = b.Tickets.Select(t => $"{t.Seat.Section} {t.Seat.Row}{t.Seat.Number}").ToList(),
                    b.TotalAmount,
                    b.Currency,
                    Status = b.Status.ToString(),
                    HasCheckedIn = b.Tickets.Any(t => t.Status == TicketStatus.CheckedIn),
                    b.ConfirmedAtUtc
                })
                .ToListAsync(cancellationToken);

            var recentBookings = recentBookingsRaw
                .Select(b => new OrganizerBookingDto(
                    b.Id,
                    b.EventTitle,
                    b.AttendeeName,
                    b.AttendeeEmail,
                    string.Join(", ", b.SeatLabels),
                    b.TotalAmount,
                    b.Currency,
                    b.Status,
                    b.HasCheckedIn,
                    b.ConfirmedAtUtc))
                .ToList();

            return new OrganizerDashboardDto(
                TotalGrossRevenue: eventStats.Sum(x => x.GrossRevenue),
                TotalNetPayout: eventStats.Sum(x => x.NetPayout),
                TotalTicketsSold: eventStats.Sum(x => x.SoldSeats),
                TotalCheckedIn: eventStats.Sum(x => x.CheckedInSeats),
                Events: eventStats,
                RecentBookings: recentBookings);
        }
    }
}
