using EventPulseAI.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Infrastructure.Payments
{
    public class PaymentGatewayFactory(
        IEnumerable<IPaymentGateway> gateways,
        IConfiguration configuration) : IPaymentGatewayFactory
    {
        public IPaymentGateway GetGateway(string? providerName = null)
        {
            providerName ??= configuration["Payments:DefaultProvider"] ?? "Stripe";

            return gateways.FirstOrDefault(g =>
                       g.ProviderName.Equals(providerName, StringComparison.OrdinalIgnoreCase))
                   ?? throw new InvalidOperationException($"Payment provider '{providerName}' is not registered.");
        }
    }

}
