using System.Diagnostics;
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
        private readonly ILogger<BalanceController> _logger;

        public BalanceController(IBalanceService service, ILogger<BalanceController> logger)
        {
            _service = service;
            _logger = logger;
        }

        [HttpPost("solve")]
        public ActionResult<BalanceResponse> Solve([FromBody] BalanceRequest request)
        {
            var flowCount = request?.Flows?.Count ?? 0;
            var nodeCount = request?.BalanceNodes?.Count ?? 0;

            _logger.LogInformation("Получен запрос на сведение баланса: {FlowCount} потоков, {NodeCount} узлов", flowCount, nodeCount);

            var stopwatch = Stopwatch.StartNew();
            try
            {
                var result = _service.Solve(request!);
                stopwatch.Stop();

                if (result.Status == "Оптимальное решение найдено")
                {
                    _logger.LogInformation("Расчет баланса успешно завершен за {ElapsedMs} мс. Глобальный тест: {GlobalTestPassed}",
                        stopwatch.ElapsedMilliseconds, result.GlobalTest?.Passed);
                }
                else
                {
                    _logger.LogWarning("Расчет баланса завершился со статусом '{Status}' за {ElapsedMs} мс",
                        result.Status, stopwatch.ElapsedMilliseconds);
                }

                return Ok(result);
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                _logger.LogError(ex, "Критическая ошибка при расчете баланса за {ElapsedMs} мс: {ErrorMessage}",
                    stopwatch.ElapsedMilliseconds, ex.Message);
                throw;
            }
        }
    }
}
