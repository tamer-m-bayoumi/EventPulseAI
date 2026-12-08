using EventPulseAI.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using Stripe;
using Stripe.Checkout;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Infrastructure.Payments
{
    public class StripePaymentService : IPaymentService
    {
        public StripePaymentService(IConfiguration configuration)
        {
            StripeConfiguration.ApiKey = configuration["Stripe:SecretKey"]
                ?? throw new InvalidOperationException("Stripe:SecretKey is missing in User Secrets.");
        }

        public async Task<string> CreateCheckoutSessionAsync(
            Guid bookingId,
            string eventTitle,
            string customerEmail,
            List<CheckoutLineItem> items,
            string successUrl,
            string cancelUrl,
            CancellationToken cancellationToken = default)
        {
            var sessionLineItems = items.Select(item => new SessionLineItemOptions
            {
                PriceData = new SessionLineItemPriceDataOptions
                {
                    Currency = item.Currency.ToLowerInvariant(),
                    UnitAmount = (long)(item.Price * 100), // Stripe expects smallest currency unit (fils/cents)
                    ProductData = new SessionLineItemPriceDataProductDataOptions
                    {
                        Name = item.SeatLabel
                    }
                },
                Quantity = 1
            }).ToList();

            var options = new SessionCreateOptions
            {
                Mode = "payment",
                CustomerEmail = customerEmail,
                SuccessUrl = successUrl,
                CancelUrl = cancelUrl,
                LineItems = sessionLineItems,
                Metadata = new Dictionary<string, string>
            {
                { "booking_id", bookingId.ToString() }
            }
            };

            var service = new SessionService();
            var session = await service.CreateAsync(options, cancellationToken: cancellationToken);
            return session.Url;
        }
    }
}
