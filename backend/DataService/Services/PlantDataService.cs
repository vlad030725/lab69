using DataService.Contracts;
using DataService.Data;
using DataService.Entities;
using Microsoft.EntityFrameworkCore;

namespace DataService.Services
{
    public class PlantDataService : IPlantDataService
    {
        private readonly PlantDbContext _db;

        public PlantDataService(PlantDbContext db)
        {
            _db = db;
        }

        public async Task<IReadOnlyList<PlantSummaryDto>> GetPlantsAsync()
        {
            return await _db.PlantModels
                .Where(model => model.Name == "Test 1" || model.Name == "Test 2")
                .OrderBy(model => model.Name)
                .Select(model => new PlantSummaryDto(model.Id, model.Name))
                .ToListAsync();
        }

        public async Task<PlantDto> GetFirstPlantAsync()
        {
            var plant = await _db.PlantModels
                .Where(model => model.Name == "Test 1" || model.Name == "Test 2")
                .OrderBy(model => model.Name)
                .FirstAsync();

            return await GetPlantAsync(plant.Id);
        }

        public async Task<PlantDto> GetPlantAsync(int plantId)
        {
            var plant = await _db.PlantModels
                .Include(model => model.Nodes)
                .Include(model => model.Flows)
                .SingleAsync(model => model.Id == plantId);

            return ToPlantDto(plant);
        }

        public async Task<IReadOnlyList<PeriodDto>> GetPeriodsAsync(int plantId)
        {
            return await _db.SensorPeriods
                .Where(period => period.PlantModelId == plantId)
                .OrderByDescending(period => period.FinishedAt)
                .Select(period => new PeriodDto(period.Id, period.Name, period.StartedAt, period.FinishedAt))
                .ToListAsync();
        }

        public async Task<BalanceRequestDto> BuildBalanceRequestAsync(int periodId)
        {
            var period = await _db.SensorPeriods
                .Include(item => item.PlantModel)
                .ThenInclude(plant => plant!.Flows)
                .Include(item => item.Readings)
                .ThenInclude(reading => reading.FlowDefinition)
                .SingleAsync(item => item.Id == periodId);

            var plant = period.PlantModel!;
            var readings = period.Readings.ToDictionary(reading => reading.FlowDefinitionId);
            var request = new BalanceRequestDto();

            foreach (var flow in plant.Flows.OrderBy(flow => flow.Code))
            {
                if (!readings.TryGetValue(flow.Id, out var reading))
                {
                    continue;
                }

                request.Flows.Add(new FlowDto
                {
                    Id = flow.Code,
                    From = flow.FromNodeCode,
                    To = flow.ToNodeCode,
                    Value = reading.Value,
                    Tolerance = reading.Tolerance,
                    Min = flow.Min,
                    Max = flow.Max,
                    Active = reading.Active,
                    IsMeasured = reading.IsMeasured
                });
            }

            request.BalanceNodes = BuildBalanceNodes(request.Flows);

            return request;
        }

        public async Task<PeriodDto> CreatePeriodAsync(CreatePeriodRequestDto request)
        {
            if (request.Flows.Count == 0)
            {
                throw new InvalidOperationException("Period must contain at least one flow reading.");
            }

            var plant = await _db.PlantModels
                .Include(model => model.Flows)
                .SingleAsync(model => model.Id == request.PlantModelId);

            var flowsByCode = plant.Flows.ToDictionary(flow => flow.Code);
            var startedAt = request.StartedAt == default ? DateTimeOffset.Now : request.StartedAt;
            var finishedAt = request.FinishedAt == default ? startedAt : request.FinishedAt;
            var period = new SensorPeriod
            {
                PlantModelId = plant.Id,
                Name = string.IsNullOrWhiteSpace(request.Name)
                    ? FormatPeriodName(startedAt)
                    : request.Name.Trim(),
                StartedAt = startedAt,
                FinishedAt = finishedAt
            };

            ReplaceReadings(period, request, flowsByCode);

            if (period.Readings.Count == 0)
            {
                throw new InvalidOperationException("No flow readings match the plant model.");
            }

            _db.SensorPeriods.Add(period);
            await _db.SaveChangesAsync();

            return new PeriodDto(period.Id, period.Name, period.StartedAt, period.FinishedAt);
        }

        public async Task<PeriodDto> UpdatePeriodAsync(int periodId, CreatePeriodRequestDto request)
        {
            if (request.Flows.Count == 0)
            {
                throw new InvalidOperationException("Period must contain at least one flow reading.");
            }

            var period = await _db.SensorPeriods
                .Include(item => item.Readings)
                .Include(item => item.PlantModel)
                .ThenInclude(plant => plant!.Flows)
                .SingleAsync(item => item.Id == periodId);

            var plant = period.PlantModel!;
            var flowsByCode = plant.Flows.ToDictionary(flow => flow.Code);
            var startedAt = request.StartedAt == default ? period.StartedAt : request.StartedAt;
            var finishedAt = request.FinishedAt == default ? period.FinishedAt : request.FinishedAt;

            period.Name = string.IsNullOrWhiteSpace(request.Name) ? period.Name : request.Name.Trim();
            period.StartedAt = startedAt;
            period.FinishedAt = finishedAt;

            await using var transaction = await _db.Database.BeginTransactionAsync();

            _db.SensorReadings.RemoveRange(period.Readings);
            period.Readings.Clear();
            await _db.SaveChangesAsync();

            ReplaceReadings(period, request, flowsByCode);

            if (period.Readings.Count == 0)
            {
                throw new InvalidOperationException("No flow readings match the plant model.");
            }

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return new PeriodDto(period.Id, period.Name, period.StartedAt, period.FinishedAt);
        }

        public async Task DeletePeriodAsync(int periodId)
        {
            var period = await _db.SensorPeriods
                .SingleAsync(item => item.Id == periodId);

            _db.SensorPeriods.Remove(period);
            await _db.SaveChangesAsync();
        }

        private static void ReplaceReadings(
            SensorPeriod period,
            CreatePeriodRequestDto request,
            Dictionary<string, FlowDefinition> flowsByCode)
        {
            foreach (var flow in request.Flows
                         .Where(flow => !string.IsNullOrWhiteSpace(flow.Id))
                         .GroupBy(flow => flow.Id.Trim())
                         .Select(group => group.Last()))
            {
                var code = flow.Id.Trim();
                if (!flowsByCode.TryGetValue(code, out var definition))
                {
                    continue;
                }

                period.Readings.Add(new SensorReading
                {
                    FlowDefinition = definition,
                    Value = flow.Value,
                    Tolerance = flow.Tolerance,
                    Active = flow.Active,
                    IsMeasured = flow.IsMeasured
                });
            }
        }

        private static List<string> BuildBalanceNodes(IEnumerable<FlowDto> flows)
        {
            return flows
                .SelectMany(flow => new[] { flow.From, flow.To })
                .Where(IsBalanceNodeCode)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(code => code)
                .ToList();
        }

        private static bool IsBalanceNodeCode(string? code)
        {
            return !string.IsNullOrWhiteSpace(code)
                && code.StartsWith("N", StringComparison.OrdinalIgnoreCase);
        }

        private static string FormatPeriodName(DateTimeOffset value)
        {
            return value.ToString("yyyy-MM-dd HH:mm:ss");
        }

        private static PlantDto ToPlantDto(PlantModel plant)
        {
            return new PlantDto(
                plant.Id,
                plant.Name,
                plant.Nodes
                    .OrderBy(node => node.Code)
                    .Select(node => new PlantNodeDto(node.Code, node.DisplayName, node.X, node.Y, node.IsBalanceNode))
                    .ToList(),
                plant.Flows
                    .OrderBy(flow => flow.Code)
                    .Select(flow => new PlantFlowDto(
                        flow.Code,
                        flow.FromNodeCode,
                        flow.ToNodeCode,
                        flow.Tolerance,
                        flow.Min,
                        flow.Max,
                        flow.ActiveByDefault,
                        flow.IsMeasuredByDefault))
                    .ToList(),
                plant.Nodes
                    .Where(node => node.IsBalanceNode)
                    .OrderBy(node => node.Code)
                    .Select(node => node.Code)
                    .ToList());
        }
    }
}
