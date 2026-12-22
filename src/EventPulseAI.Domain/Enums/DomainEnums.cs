using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Domain.Enums
{
    public enum EventStatus
    {
        Draft = 0,
        Published = 1,
        Cancelled = 2,
        Completed = 3
    }

    public enum SeatStatus
    {
        Available = 0,
        Locked = 1,
        Sold = 2
    }

    public enum BookingStatus
    {
        PendingPayment = 0,
        Confirmed = 1,
        Cancelled = 2,
        Refunded = 3,
        RefundPending = 4
    }

    public enum TicketStatus
    {
        Valid = 0,
        CheckedIn = 1,
        Revoked = 2
    }

    public enum OutboxStatus
    {
        Pending = 0,
        Processing = 1,
        Completed = 2,
        Failed = 3
    }
}
