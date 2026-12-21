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
    public class StripePaymentService : IPaymentGateway
    {
        private readonly string _webhookSecret;

        public string ProviderName => "Stripe";

        public StripePaymentService(IConfiguration configuration)
        {
            StripeConfiguration.ApiKey = configuration["Stripe:SecretKey"]
                ?? throw new InvalidOperationException("Stripe:SecretKey is missing.");
            _webhookSecret = configuration["Stripe:WebhookSecret"] ?? string.Empty;
        }

        public async Task<CheckoutSessionCreationResult> CreateCheckoutSessionAsync(
        Guid bookingId, string eventTitle, string customerEmail,
        List<CheckoutLineItem> items, string successUrl, string cancelUrl,
        CancellationToken cancellationToken = default)
        {
            var options = new SessionCreateOptions
            {
                Mode = "payment",
                CustomerEmail = customerEmail,
                SuccessUrl = successUrl,
                CancelUrl = cancelUrl,
                LineItems = items.Select(item => new SessionLineItemOptions
                {
                    PriceData = new SessionLineItemPriceDataOptions
                    {
                        Currency = item.Currency.ToLowerInvariant(),
                        UnitAmount = (long)(item.Price * 100),
                        ProductData = new SessionLineItemPriceDataProductDataOptions { Name = item.SeatLabel }
                    },
                    Quantity = 1
                }).ToList(),
                Metadata = new Dictionary<string, string> { { "booking_id", bookingId.ToString() } }
            };

            var session = await new SessionService().CreateAsync(options, cancellationToken: cancellationToken);
            return new CheckoutSessionCreationResult(session.Url, session.Id);
        }

        public async Task RefundPaymentAsync(string externalTransactionId, CancellationToken cancellationToken = default)
        {
            await new RefundService().CreateAsync(new RefundCreateOptions
            {
                PaymentIntent = externalTransactionId,
                Reason = RefundReasons.RequestedByCustomer
            }, cancellationToken: cancellationToken);
        }

        public PaymentWebhookResult ParseWebhook(string rawBody, IDictionary<string, string> headers)
        {
            headers.TryGetValue("Stripe-Signature", out var signature);

            var stripeEvent = EventUtility.ConstructEvent(
                rawBody, signature, _webhookSecret, throwOnApiVersionMismatch: false);

            if (stripeEvent.Type == EventTypes.CheckoutSessionCompleted &&
                stripeEvent.Data.Object is Session session &&
                session.Metadata != null &&
                session.Metadata.TryGetValue("booking_id", out var idStr) &&
                Guid.TryParse(idStr, out var bookingId))
            {
                return new PaymentWebhookResult(
                    WebhookAction.PaymentSucceeded,
                    bookingId,
                    session.PaymentIntentId ?? session.Id);
            }

            if (stripeEvent.Type == EventTypes.ChargeRefunded &&
                stripeEvent.Data.Object is Charge charge)
            {
                return new PaymentWebhookResult(
                    WebhookAction.PaymentRefunded,
                    null,
                    charge.PaymentIntentId);
            }

            return new PaymentWebhookResult(WebhookAction.Ignore, null, null);
        }

        public async Task<PaymentVerificationResult> VerifyCheckoutSessionAsync(
        string externalSessionId, CancellationToken cancellationToken = default)
        {
            var session = await new SessionService().GetAsync(externalSessionId, cancellationToken: cancellationToken);
            bool isPaid = string.Equals(session.PaymentStatus, "paid", StringComparison.OrdinalIgnoreCase);
            return new PaymentVerificationResult(isPaid, session.PaymentIntentId ?? session.Id, session.Url);
        }
    }
}
