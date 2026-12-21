using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Common.Interfaces
{
    public record CheckoutLineItem(string SeatLabel, decimal Price, string Currency);

    public enum WebhookAction
    {
        Ignore,
        PaymentSucceeded,
        PaymentRefunded
    }

    public record PaymentWebhookResult(
        WebhookAction Action,
        Guid? BookingId,
        string? ExternalTransactionId);

    public record CheckoutSessionCreationResult(string CheckoutUrl, string ExternalSessionId);

    public record PaymentVerificationResult(bool IsPaid, string? ExternalTransactionId, string? CheckoutUrl);

    public interface IPaymentGateway
    {
        string ProviderName { get; }

        Task<CheckoutSessionCreationResult> CreateCheckoutSessionAsync(
            Guid bookingId,
            string eventTitle,
            string customerEmail,
            List<CheckoutLineItem> items,
            string successUrl,
            string cancelUrl,
            CancellationToken cancellationToken = default);

        Task<PaymentVerificationResult> VerifyCheckoutSessionAsync(
            string externalSessionId,
            CancellationToken cancellationToken = default);

        Task RefundPaymentAsync(string externalTransactionId, CancellationToken cancellationToken = default);

        PaymentWebhookResult ParseWebhook(string rawBody, IDictionary<string, string> headers);
    }

    public interface IPaymentGatewayFactory
    {
        IPaymentGateway GetDefaultGateway();
        IPaymentGateway GetGateway(string providerName);
    }
}
