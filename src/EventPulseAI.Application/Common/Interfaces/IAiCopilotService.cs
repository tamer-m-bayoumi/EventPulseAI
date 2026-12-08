using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Common.Interfaces
{
    public record EventCopilotSuggestion(
    string SuggestedTitle,
    string SuggestedDescription,
    decimal RecommendedStandardPrice,
    string PricingRationale);

    public interface IAiCopilotService
    {
        Task<EventCopilotSuggestion> GenerateEventPlanAsync(
            string roughIdea,
            string category,
            string city,
            int venueCapacity,
            CancellationToken cancellationToken = default);
    }
}
