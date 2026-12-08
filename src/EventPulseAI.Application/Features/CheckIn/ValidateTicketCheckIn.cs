using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Features.CheckIn
{
    public record CheckInResultDto(
    bool IsValid,
    string Message,
    string? AttendeeName,
    string? EventTitle,
    string? SeatLabel,
    DateTime? CheckedInAtUtc);

    public record ValidateTicketCheckInCommand(string QrPayload, string StaffAuth0UserId) : IRequest<CheckInResultDto>;

    public class ValidateTicketCheckInHandler(
        IAppDbContext db,
        ITicketGeneratorService ticketGenerator) : IRequestHandler<ValidateTicketCheckInCommand, CheckInResultDto>
    {
        public async Task<CheckInResultDto> Handle(ValidateTicketCheckInCommand request, CancellationToken cancellationToken)
        {
            // 1. Verify HMAC-SHA256 cryptographic signature first (blocks forged QR codes without hitting DB)
            if (!ticketGenerator.VerifyQrPayload(request.QrPayload.Trim(), out var ticketId, out var eventId))
            {
                return new CheckInResultDto(false, "INVALID OR FORGED QR SIGNATURE", null, null, null, null);
            }

            // 2. Load ticket, seat, booking, and event
            var ticket = await db.Tickets
                .Include(t => t.Booking)
                .Include(t => t.Event)
                .Include(t => t.Seat)
                .FirstOrDefaultAsync(t => t.Id == ticketId && t.EventId == eventId, cancellationToken);

            if (ticket is null || ticket.Booking.Status != BookingStatus.Confirmed)
            {
                return new CheckInResultDto(false, "TICKET NOT FOUND OR UNPAID", null, null, null, null);
            }

            var seatLabel = $"{ticket.Seat.Section} • Row {ticket.Seat.Row}, Seat {ticket.Seat.Number}";

            // 3. Prevent duplicate entry (Replay Attack / Pass-back protection)
            if (ticket.Status == TicketStatus.CheckedIn)
            {
                return new CheckInResultDto(
                    false,
                    $"ALREADY CHECKED IN at {ticket.CheckedInAtUtc?.ToLocalTime():t}",
                    ticket.Booking.AttendeeName,
                    ticket.Event.Title,
                    seatLabel,
                    ticket.CheckedInAtUtc);
            }

            if (ticket.Status == TicketStatus.Revoked)
            {
                return new CheckInResultDto(false, "TICKET REVOKED / REFUNDED", ticket.Booking.AttendeeName, ticket.Event.Title, seatLabel, null);
            }

            // 4. Mark ticket as CheckedIn
            ticket.Status = TicketStatus.CheckedIn;
            ticket.CheckedInAtUtc = DateTime.UtcNow;
            ticket.CheckedInByStaffId = request.StaffAuth0UserId;

            await db.SaveChangesAsync(cancellationToken);

            return new CheckInResultDto(
                true,
                "VALID ENTRY — WELCOME!",
                ticket.Booking.AttendeeName,
                ticket.Event.Title,
                seatLabel,
                ticket.CheckedInAtUtc);
        }
    }
}
