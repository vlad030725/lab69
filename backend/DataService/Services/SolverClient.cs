using System.Net.Http.Json;
using DataService.Contracts;

namespace DataService.Services
{
    public class SolverClient : ISolverClient
    {
        private readonly HttpClient _httpClient;

        public SolverClient(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public async Task<BalanceResponseDto> SolveAsync(BalanceRequestDto request)
        {
            var response = await _httpClient.PostAsJsonAsync("/api/balance/solve", request);
            response.EnsureSuccessStatusCode();

            return await response.Content.ReadFromJsonAsync<BalanceResponseDto>()
                ?? throw new InvalidOperationException("Solver returned an empty response");
        }
    }
}
