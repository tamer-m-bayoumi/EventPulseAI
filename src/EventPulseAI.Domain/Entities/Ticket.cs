using EventPulseAI.Domain.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Domain.Entities
{
    public class Ticket
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid BookingId { get; set; }
        public Guid EventId { get; set; }
        public Guid SeatId { get; set; }

        public string QrCodePayload { get; set; } = string.Empty; // HMAC-signed token
        public TicketStatus Status { get; set; } = TicketStatus.Valid;
        public DateTime? CheckedInAtUtc { get; set; }
        public string? CheckedInByStaffId { get; set; }

        // Navigation Properties
        public Booking Booking { get; set; } = null!;
        public Event Event { get; set; } = null!;
        public Seat Seat { get; set; } = null!;
    }
}
