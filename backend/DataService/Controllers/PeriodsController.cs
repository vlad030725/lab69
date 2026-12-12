using DataService.Contracts;
using DataService.Services;
using Microsoft.AspNetCore.Mvc;

namespace DataService.Controllers
{
    [Route("api/periods")]
    [ApiController]
    public class PeriodsController : ControllerBase
    {
        private readonly IPlantDataService _dataService;
        private readonly ISolverClient _solverClient;

        public PeriodsController(IPlantDataService dataService, ISolverClient solverClient)
        {
            _dataService = dataService;
            _solverClient = solverClient;
        }

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<PeriodDto>>> GetPeriods([FromQuery] int plantId)
        {
            return Ok(await _dataService.GetPeriodsAsync(plantId));
        }

        [HttpPost]
        public async Task<ActionResult<PeriodDto>> CreatePeriod(CreatePeriodRequestDto request)
        {
            var period = await _dataService.CreatePeriodAsync(request);
            return CreatedAtAction(nameof(GetBalanceRequest), new { id = period.Id }, period);
        }

        [HttpPut("{id:int}")]
        public async Task<ActionResult<PeriodDto>> UpdatePeriod(int id, CreatePeriodRequestDto request)
        {
            return Ok(await _dataService.UpdatePeriodAsync(id, request));
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> DeletePeriod(int id)
        {
            await _dataService.DeletePeriodAsync(id);
            return NoContent();
        }

        [HttpGet("{id:int}/request")]
        public async Task<ActionResult<BalanceRequestDto>> GetBalanceRequest(int id)
        {
            return Ok(await _dataService.BuildBalanceRequestAsync(id));
        }

        [HttpPost("{id:int}/solve")]
        public async Task<ActionResult<BalanceResponseDto>> Solve(int id)
        {
            var request = await _dataService.BuildBalanceRequestAsync(id);
            return Ok(await _solverClient.SolveAsync(request));
        }

        [HttpPost("solve")]
        public async Task<ActionResult<BalanceResponseDto>> SolveRequest(BalanceRequestDto request)
        {
            return Ok(await _solverClient.SolveAsync(request));
        }
    }
}
