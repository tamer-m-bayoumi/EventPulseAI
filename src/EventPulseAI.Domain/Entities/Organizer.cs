using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Domain.Entities
{
    public class Organizer
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Auth0UserId { get; set; } = string.Empty; // Links to Auth0 'sub' claim
        public string BusinessName { get; set; } = string.Empty;
        public string ContactEmail { get; set; } = string.Empty;
        public string? StripeConnectAccountId { get; set; }
        public bool IsVerified { get; set; } = false;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        // Navigation Properties
        public ICollection<Venue> Venues { get; set; } = new List<Venue>();
        public ICollection<Event> Events { get; set; } = new List<Event>();
    }
}
