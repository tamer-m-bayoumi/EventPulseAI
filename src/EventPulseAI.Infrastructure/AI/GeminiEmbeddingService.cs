using EventPulseAI.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.SemanticKernel.Embeddings;
using Pgvector;

#pragma warning disable SKEXP0001 // Semantic Kernel Embedding interface experimental attribute
#pragma warning disable SKEXP0070 // Google Gemini connector experimental attribute

namespace EventPulseAI.Infrastructure.AI
{

    public class GeminiEmbeddingService : IAiEmbeddingService
    {
        private readonly ITextEmbeddingGenerationService _embeddingService;

        public GeminiEmbeddingService(IConfiguration configuration)
        {
            var apiKey = configuration["AI:GeminiApiKey"]
                ?? throw new InvalidOperationException("AI:GeminiApiKey is missing in User Secrets.");

            _embeddingService = new Microsoft.SemanticKernel.Connectors.Google.GoogleAITextEmbeddingGenerationService(
                modelId: "gemini-embedding-001",
                apiKey: apiKey,
                dimensions: 768);
        }

        public async Task<Vector> GenerateEmbeddingAsync(string text, CancellationToken cancellationToken = default)
        {
            var embedding = await _embeddingService.GenerateEmbeddingAsync(text, cancellationToken: cancellationToken);
            return new Vector(embedding.ToArray());
        }
    }
}
