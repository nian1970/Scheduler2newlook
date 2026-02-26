using System.Text.Json.Serialization;

namespace SchedulerWeb.Services
{
    public class CryptService
    {
        private readonly HttpClient _httpClient;
        private const string ServiceUrl = "http://localhost:5100/api/crypt";

        public CryptService(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public async Task<string> EncryptAsync(string password)
        {
            var payload = new { password, encrypt = false };
            var response = await _httpClient.PostAsJsonAsync(ServiceUrl, payload);
            response.EnsureSuccessStatusCode();

            string rawJson = await response.Content.ReadAsStringAsync();
            var json = System.Text.Json.JsonSerializer.Deserialize<CryptResponse>(rawJson);
            return json?.Result ?? throw new Exception($"Empty response from crypt service. Raw: {rawJson}");
        }
    }

    public class CryptResponse
    {
        [JsonPropertyName("result")]
        public string? Result { get; set; }
    }
}
