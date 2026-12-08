using EventPulseAI.Domain.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Domain.Entities
{
    public class Seat
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid EventId { get; set; }
        public string Section { get; set; } = string.Empty; // e.g., "VIP", "General"
        public string Row { get; set; } = string.Empty;     // e.g., "A", "B"
        public string Number { get; set; } = string.Empty;  // e.g., "101"
        public decimal Price { get; set; }
        public string Currency { get; set; } = "AED";
        public SeatStatus Status { get; set; } = SeatStatus.Available;

        // Optimistic concurrency token in PostgreSQL (xmin)
        public uint RowVersion { get; set; }

        // Navigation Properties
        public Event Event { get; set; } = null!;
    }
}
