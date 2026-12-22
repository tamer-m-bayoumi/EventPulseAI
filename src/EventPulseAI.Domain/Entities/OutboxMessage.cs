using EventPulseAI.Domain.Enums;

namespace EventPulseAI.Domain.Entities
{
    public class OutboxMessage
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid? BookingId { get; set; }
        public Guid? TicketId { get; set; }
        public string MessageType { get; set; } = string.Empty;
        public string Payload { get; set; } = string.Empty;
        public OutboxStatus Status { get; set; } = OutboxStatus.Pending;
        public int AttemptCount { get; set; }
        public DateTime NextAttemptUtc { get; set; } = DateTime.UtcNow;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? ProcessedAtUtc { get; set; }
        public string? Error { get; set; }
    }
}
