using DataService.Contracts;
using DataService.Services;
using Microsoft.AspNetCore.Mvc;

namespace DataService.Controllers
{
    [Route("api/plant")]
    [ApiController]
    public class PlantController : ControllerBase
    {
        private readonly IPlantDataService _dataService;

        public PlantController(IPlantDataService dataService)
        {
            _dataService = dataService;
        }

        [HttpGet]
        public async Task<ActionResult<PlantDto>> Get()
        {
            return Ok(await _dataService.GetFirstPlantAsync());
        }
    }

    [Route("api/plants")]
    [ApiController]
    public class PlantsController : ControllerBase
    {
        private readonly IPlantDataService _dataService;

        public PlantsController(IPlantDataService dataService)
        {
            _dataService = dataService;
        }

        [HttpGet]
        public async Task<ActionResult<IReadOnlyList<PlantSummaryDto>>> GetPlants()
        {
            return Ok(await _dataService.GetPlantsAsync());
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<PlantDto>> GetPlant(int id)
        {
            return Ok(await _dataService.GetPlantAsync(id));
        }
    }
}
