using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace EventPulseAI.Application.Common.Interfaces
{
    public interface IImageStorageService
    {
        Task<string> UploadEventBannerAsync(Stream fileStream, string fileName, CancellationToken cancellationToken = default);
    }
}
