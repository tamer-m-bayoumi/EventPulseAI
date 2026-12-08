using EventPulseAI.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Common.Interfaces
{
    public interface ITicketGeneratorService
    {
        string GenerateSignedQrPayload(Guid ticketId, Guid eventId);
        bool VerifyQrPayload(string payload, out Guid ticketId, out Guid eventId);
        byte[] GenerateTicketPdf(Ticket ticket, Event ev, Seat seat, Booking booking);
    }
}
