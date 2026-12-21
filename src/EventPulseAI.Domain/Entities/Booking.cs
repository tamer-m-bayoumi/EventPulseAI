using EventPulseAI.Domain.Enums;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Domain.Entities
{
    public class Booking
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid EventId { get; set; }
        public string AttendeeAuth0Id { get; set; } = string.Empty;
        public string AttendeeName { get; set; } = string.Empty;
        public string AttendeeEmail { get; set; } = string.Empty;
        public string? AttendeePhone { get; set; }

        public decimal TotalAmount { get; set; }
        public decimal PlatformFeeAmount { get; set; } // 5% commission
        public string Currency { get; set; } = "AED";

        public BookingStatus Status { get; set; } = BookingStatus.PendingPayment;
        public string? PaymentIntentId { get; set; }
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? ConfirmedAtUtc { get; set; }

        // Navigation Properties
        public Event Event { get; set; } = null!;
        public ICollection<Ticket> Tickets { get; set; } = new List<Ticket>();
        public string PaymentProvider { get; set; } = "Stripe";
    }
}
