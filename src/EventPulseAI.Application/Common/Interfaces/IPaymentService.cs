using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Common.Interfaces
{
    public record CheckoutLineItem(string SeatLabel, decimal Price, string Currency);

    public interface IPaymentService
    {
        Task<string> CreateCheckoutSessionAsync(
            Guid bookingId,
            string eventTitle,
            string customerEmail,
            List<CheckoutLineItem> items,
            string successUrl,
            string cancelUrl,
            CancellationToken cancellationToken = default);
    }
}
