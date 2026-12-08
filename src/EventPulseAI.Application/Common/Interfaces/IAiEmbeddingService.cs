using Pgvector;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Common.Interfaces
{
    public interface IAiEmbeddingService
    {
        Task<Vector> GenerateEmbeddingAsync(string text, CancellationToken cancellationToken = default);
    }
}
