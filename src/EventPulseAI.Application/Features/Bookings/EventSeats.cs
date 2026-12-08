using EventPulseAI.Application.Common.Interfaces;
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
    public record SeatDto(
    Guid Id,
    string Section,
    string Row,
    string Number,
    decimal Price,
    string Currency,
    string Status,          // "Available", "Locked", "Sold"
    string? LockedByUserId);

    public record EventDetailsDto(
        Guid Id,
        string Title,
        string Description,
        string Category,
        string? BannerUrl,
        DateTime StartTimeUtc,
        DateTime EndTimeUtc,
        string VenueName,
        string VenueAddress,
        string City,
        List<SeatDto> Seats);

    public record GetEventDetailsQuery(Guid EventId) : IRequest<EventDetailsDto?>;

    public class GetEventDetailsHandler(IAppDbContext db, ISeatLockService lockService)
        : IRequestHandler<GetEventDetailsQuery, EventDetailsDto?>
    {
        public async Task<EventDetailsDto?> Handle(GetEventDetailsQuery request, CancellationToken cancellationToken)
        {
            var ev = await db.Events
                .AsNoTracking()
                .Include(e => e.Venue)
                .Include(e => e.Seats)
                .FirstOrDefaultAsync(e => e.Id == request.EventId, cancellationToken);

            if (ev is null) return null;

            // Merge live Redis locks on top of Neon Postgres permanent statuses
            var activeLocks = await lockService.GetActiveLocksForEventAsync(ev.Id);

            var seatDtos = ev.Seats
                .OrderBy(s => s.Section)
                .ThenBy(s => s.Row)
                .ThenBy(s => int.TryParse(s.Number, out var n) ? n : 0)
                .Select(s =>
                {
                    if (s.Status == SeatStatus.Sold)
                        return new SeatDto(s.Id, s.Section, s.Row, s.Number, s.Price, s.Currency, "Sold", null);

                    if (activeLocks.TryGetValue(s.Id, out var lockerId))
                        return new SeatDto(s.Id, s.Section, s.Row, s.Number, s.Price, s.Currency, "Locked", lockerId);

                    return new SeatDto(s.Id, s.Section, s.Row, s.Number, s.Price, s.Currency, "Available", null);
                })
                .ToList();

            return new EventDetailsDto(
                ev.Id, ev.Title, ev.Description, ev.Category, ev.BannerUrl,
                ev.StartTimeUtc, ev.EndTimeUtc, ev.Venue.Name, ev.Venue.Address, ev.Venue.City, seatDtos);
        }
    }

    // Command: Toggle Lock / Unlock on a Seat
    public record ToggleSeatLockCommand(Guid EventId, Guid SeatId, string UserId, bool Lock) : IRequest<bool>;

    public class ToggleSeatLockHandler(
        IAppDbContext db,
        ISeatLockService lockService,
        ISeatNotificationService notifier) : IRequestHandler<ToggleSeatLockCommand, bool>
    {
        public async Task<bool> Handle(ToggleSeatLockCommand request, CancellationToken cancellationToken)
        {
            var seat = await db.Seats
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == request.SeatId && s.EventId == request.EventId, cancellationToken);

            if (seat is null || seat.Status == SeatStatus.Sold)
                return false;

            if (request.Lock)
            {
                // Atomic 10-minute Redis lock
                var acquired = await lockService.TryLockSeatAsync(
                    request.EventId, request.SeatId, request.UserId, TimeSpan.FromMinutes(10));

                if (!acquired) return false;

                await notifier.NotifySeatStatusChangedAsync(request.EventId, request.SeatId, "Locked", request.UserId);
                return true;
            }
            else
            {
                var released = await lockService.ReleaseSeatLockAsync(request.EventId, request.SeatId, request.UserId);
                if (released)
                {
                    await notifier.NotifySeatStatusChangedAsync(request.EventId, request.SeatId, "Available", null);
                }
                return released;
            }
        }
    }
}
