using System.Diagnostics;
using Microsoft.Extensions.Logging;
using WebAPI.Models;

namespace WebAPI.Services.Decorators
{
    /// <summary>
    /// Паттерн Декоратор (Decorator): оборачивает <see cref="IBalanceService"/>,
    /// добавляя профилирование времени выполнения (Stopwatch) и структурное логирование
    /// без засорения математического ядра и контроллера.
    /// </summary>
    public class LoggingBalanceServiceDecorator : IBalanceService
    {
        private readonly IBalanceService _inner;
        private readonly ILogger<LoggingBalanceServiceDecorator> _logger;

        public LoggingBalanceServiceDecorator(
            IBalanceService inner,
            ILogger<LoggingBalanceServiceDecorator> logger)
        {
            ArgumentNullException.ThrowIfNull(inner);
            ArgumentNullException.ThrowIfNull(logger);

            _inner = inner;
            _logger = logger;
        }

        public BalanceResponse Solve(BalanceRequest request)
        {
            var flowCount = request?.Flows?.Count ?? 0;
            var nodeCount = request?.BalanceNodes?.Count ?? 0;

            _logger.LogInformation(
                "Получен запрос на сведение баланса: {FlowCount} потоков, {NodeCount} узлов",
                flowCount,
                nodeCount);

            var stopwatch = Stopwatch.StartNew();
            try
            {
                var result = _inner.Solve(request!);
                stopwatch.Stop();

                if (result.Status == "Оптимальное решение найдено")
                {
                    _logger.LogInformation(
                        "Расчет баланса успешно завершен за {ElapsedMs} мс. Глобальный тест: {GlobalTestPassed}, Подозрений на ошибку: {HasGrossError}",
                        stopwatch.ElapsedMilliseconds,
                        result.GlobalTest?.Passed,
                        result.GrossErrorDetection?.HasSuspectedError ?? false);
                }
                else
                {
                    _logger.LogWarning(
                        "Расчет баланса завершился со статусом '{Status}' за {ElapsedMs} мс",
                        result.Status,
                        stopwatch.ElapsedMilliseconds);
                }

                return result;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();
                _logger.LogError(
                    ex,
                    "Критическая ошибка при расчете баланса за {ElapsedMs} мс: {ErrorMessage}",
                    stopwatch.ElapsedMilliseconds,
                    ex.Message);
                throw;
            }
        }
    }
}
