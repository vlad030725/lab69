using Microsoft.AspNetCore.Mvc;
using WebAPI.Models;
using WebAPI.Services;

namespace WebAPI.Controllers
{
    [Route("api/balance")]
    [ApiController]
    public class BalanceController : ControllerBase
    {
        private readonly IBalanceService _service;

        public BalanceController(IBalanceService service, ILogger<BalanceController>? logger = null)
        {
            _service = service;
        }

        [HttpPost("solve")]
        public ActionResult<BalanceResponse> Solve([FromBody] BalanceRequest request)
        {
            var result = _service.Solve(request);
            return Ok(result);
        }
    }
}
