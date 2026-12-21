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
        public IPaymentGateway GetDefaultGateway()
        {
            var defaultProvider = configuration["Payments:DefaultProvider"] ?? "Stripe";
            return GetGateway(defaultProvider);
        }

        public IPaymentGateway GetGateway(string providerName)
        {
            return gateways.FirstOrDefault(g =>
                       g.ProviderName.Equals(providerName, StringComparison.OrdinalIgnoreCase))
                   ?? throw new InvalidOperationException($"Payment provider '{providerName}' is not registered.");
        }
    }

}
