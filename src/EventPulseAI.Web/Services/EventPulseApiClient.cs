namespace EventPulseAI.Web.Services
{
    public class EventPulseApiClient(HttpClient httpClient)
    {
        public async Task<T?> GetAsync<T>(string endpoint)
        {
            return await httpClient.GetFromJsonAsync<T>(endpoint);
        }

        public async Task<HttpResponseMessage> PostAsync<T>(string endpoint, T payload)
        {
            return await httpClient.PostAsJsonAsync(endpoint, payload);
        }

        public async Task<HttpResponseMessage> DeleteAsync(string endpoint) => await httpClient.DeleteAsync(endpoint);

        public async Task<byte[]?> GetBytesAsync(string endpoint) => await httpClient.GetByteArrayAsync(endpoint);

        public async Task<string?> UploadBannerAsync(Stream stream, string fileName, string contentType)
        {
            using var content = new MultipartFormDataContent();
            using var fileContent = new StreamContent(stream);
            fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
            content.Add(fileContent, "file", fileName);

            var response = await httpClient.PostAsync("/api/organizer/events/banner", content);
            if (!response.IsSuccessStatusCode) return null;

            var result = await response.Content.ReadFromJsonAsync<UploadResult>();
            return result?.Url;
        }

        private record UploadResult(string Url);
    }
}
