using DataService.Contracts;

namespace DataService.Services
{
    public interface ISolverClient
    {
        Task<BalanceResponseDto> SolveAsync(BalanceRequestDto request);
    }
}
