using EventPulseAI.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

#pragma warning disable SKEXP0070

namespace EventPulseAI.Infrastructure.AI
{
    public class GeminiCopilotService : IAiCopilotService
    {
        private readonly IChatCompletionService _chatService;

        public GeminiCopilotService(IConfiguration configuration)
        {
            var apiKey = configuration["AI:GeminiApiKey"]
                ?? throw new InvalidOperationException("AI:GeminiApiKey is missing in User Secrets.");

            var kernel = Kernel.CreateBuilder()
                .AddGoogleAIGeminiChatCompletion(modelId: "gemini-3.5-flash-lite", apiKey: apiKey)
                .Build();

            _chatService = kernel.GetRequiredService<IChatCompletionService>();
        }

        public async Task<EventCopilotSuggestion> GenerateEventPlanAsync(
            string roughIdea,
            string category,
            string city,
            int venueCapacity,
            CancellationToken cancellationToken = default)
        {
            var prompt = $$"""
            You are an expert event marketing and pricing strategist in {{city}}.
            Based on this rough event idea: "{{roughIdea}}" (Category: {{category}}, Venue Capacity: {{venueCapacity}} seats),
            return ONLY a valid JSON object (no markdown fences) with these exact keys:
            {
              "SuggestedTitle": "Catchy professional event title",
              "SuggestedDescription": "Compelling 3-sentence marketing description highlighting value and agenda",
              "RecommendedStandardPrice": 150,
              "PricingRationale": "One short sentence explaining the AED ticket price"
            }
            """;

            var response = await _chatService.GetChatMessageContentAsync(prompt, cancellationToken: cancellationToken);
            var cleanJson = (response.Content ?? "{}")
                .Replace("```json", string.Empty)
                .Replace("```", string.Empty)
                .Trim();

            return JsonSerializer.Deserialize<EventCopilotSuggestion>(
                       cleanJson,
                       new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                   ?? new EventCopilotSuggestion(roughIdea, roughIdea, 100m, "Standard market rate.");
        }
    }
}
