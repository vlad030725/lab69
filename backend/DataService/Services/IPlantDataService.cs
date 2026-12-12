using DataService.Contracts;

namespace DataService.Services
{
    public interface IPlantDataService
    {
        Task<IReadOnlyList<PlantSummaryDto>> GetPlantsAsync();
        Task<PlantDto> GetFirstPlantAsync();
        Task<PlantDto> GetPlantAsync(int plantId);
        Task<IReadOnlyList<PeriodDto>> GetPeriodsAsync(int plantId);
        Task<BalanceRequestDto> BuildBalanceRequestAsync(int periodId);
        Task<PeriodDto> CreatePeriodAsync(CreatePeriodRequestDto request);
        Task<PeriodDto> UpdatePeriodAsync(int periodId, CreatePeriodRequestDto request);
        Task DeletePeriodAsync(int periodId);
    }
}
