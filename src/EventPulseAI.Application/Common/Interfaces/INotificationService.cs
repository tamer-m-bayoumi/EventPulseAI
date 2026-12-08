using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Common.Interfaces
{
    public interface INotificationService
    {
        Task SendTicketEmailAsync(string toEmail, string attendeeName, string eventTitle, byte[] pdfBytes, string fileName);
        Task SendBookingSmsAsync(string? phoneNumber, string attendeeName, string eventTitle, int ticketCount);
    }
}
