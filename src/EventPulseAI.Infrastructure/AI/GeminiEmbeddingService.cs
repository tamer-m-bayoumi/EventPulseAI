using EventPulseAI.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.SemanticKernel.Embeddings;
using Pgvector;
using System.Collections.Concurrent;

#pragma warning disable SKEXP0001 // Semantic Kernel Embedding interface experimental attribute
#pragma warning disable SKEXP0070 // Google Gemini connector experimental attribute

namespace EventPulseAI.Infrastructure.AI
{

    public class GeminiEmbeddingService : IAiEmbeddingService
    {
        private readonly ITextEmbeddingGenerationService _embeddingService;
        private readonly ConcurrentDictionary<string, Vector> _embeddingCache = new(StringComparer.OrdinalIgnoreCase);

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
            var key = text.Trim();
            if (_embeddingCache.TryGetValue(key, out var cached))
                return cached;

            var embedding = await _embeddingService.GenerateEmbeddingAsync(text, cancellationToken: cancellationToken);
            var vector = new Vector(embedding.ToArray());

            if (_embeddingCache.Count < 1000)
                _embeddingCache[key] = vector;

            return vector;
        }
    }
}
