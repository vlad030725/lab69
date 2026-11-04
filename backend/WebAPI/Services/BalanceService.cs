using Microsoft.Extensions.Logging;
using WebAPI.Models;
using WebAPI.Services.Strategies;

namespace WebAPI.Services
{
    public class BalanceService : IBalanceService
    {
        private const double SevereNodeResidualThreshold = 1.0;

        private readonly ILogger<BalanceService>? _logger;
        private readonly IQpSolverStrategy _qpSolver;
        private readonly IGrossErrorDetectionStrategy? _explicitGrossErrorDetector;
        private readonly SinglePassGrossErrorDetectionStrategy _singlePassStrategy = new();
        private readonly IterativeGrossErrorDetectionStrategy _iterativeStrategy = new();

        public BalanceService(
            ILogger<BalanceService>? logger = null,
            IQpSolverStrategy? qpSolver = null,
            IGrossErrorDetectionStrategy? grossErrorDetector = null)
        {
            _logger = logger;
            _qpSolver = qpSolver ?? new GoldfarbIdnaniSolverStrategy();
            _explicitGrossErrorDetector = grossErrorDetector;
        }

        public BalanceResponse Solve(BalanceRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);

            var response = new BalanceResponse
            {
                BalancedFlows = request.Flows.Select(BalanceMath.CloneFlow).ToList()
            };

            var activeFlows = request.Flows
                .Select((flow, index) => new { Flow = flow, Index = index })
                .Where(item => item.Flow.Active)
                .ToList();

            var balanceNodes = request.BalanceNodes
                .Where(node => !string.IsNullOrWhiteSpace(node))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (activeFlows.Count == 0 || balanceNodes.Count == 0)
            {
                _logger?.LogWarning("Недостаточно данных для расчета: активных потоков = {ActiveCount}, узлов = {NodeCount}",
                    activeFlows.Count, balanceNodes.Count);
                response.Status = "Недостаточно данных для расчета";
                return response;
            }

            try
            {
                _logger?.LogDebug("Запуск расчета баланса: {ActiveCount} активных потоков, {NodeCount} балансовых узлов",
                    activeFlows.Count, balanceNodes.Count);
                var x0 = activeFlows.Select(item => item.Flow.Value).ToArray();
                var tols = activeFlows.Select(item => item.Flow.Tolerance).ToArray();
                var aeq = BalanceMath.BuildBalanceMatrix(activeFlows.Select(item => item.Flow).ToList(), balanceNodes);
                var beq = BalanceMath.BuildBalanceRightPart(request.Flows.Where(flow => !flow.Active).ToList(), balanceNodes);

                response.GlobalTest = BalanceMath.CalculateGlobalTest(request.Flows, balanceNodes);

                var solution = _qpSolver.Solve(
                    x0,
                    tols,
                    aeq,
                    beq,
                    activeFlows.Select(item => item.Flow.Min).ToArray(),
                    activeFlows.Select(item => item.Flow.Max).ToArray());

                for (var i = 0; i < activeFlows.Count; i++)
                {
                    response.BalancedFlows[activeFlows[i].Index].Value = solution[i];
                }

                var grossErrorStrategy = SelectGrossErrorStrategy(response.GlobalTest);
                _logger?.LogDebug("Выбрана стратегия поиска грубых ошибок: {StrategyName}", grossErrorStrategy.GetType().Name);

                response.GrossErrorDetection = grossErrorStrategy.Detect(
                    request.Flows,
                    response.BalancedFlows,
                    balanceNodes,
                    response.GlobalTest);

                if (response.GrossErrorDetection?.HasSuspectedError == true)
                {
                    _logger?.LogWarning("Обнаружена грубая погрешность измерений. Подозреваемые потоки: {FlowIds}",
                        string.Join(", ", response.GrossErrorDetection.SuspectedFlowIds));
                }

                response.Status = "Оптимальное решение найдено";
                _logger?.LogInformation("Оптимальное решение найдено. Глобальный тест: {GlobalPassed}, Подозрений на ошибку: {HasGrossError}",
                    response.GlobalTest?.Passed, response.GrossErrorDetection?.HasSuspectedError ?? false);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                _logger?.LogError(ex, "Ошибка при сведении материального баланса: {ErrorMessage}", ex.Message);
                response.Status = ex.Message;
            }

            return response;
        }

        /// <summary>
        /// Динамический выбор стратегии поиска грубых ошибок в зависимости от результатов глобального теста.
        /// Если сильный разбаланс наблюдается только в одном узле — применяется быстрая однопроходная стратегия.
        /// Если разбаланс затронул несколько узлов — включается итеративная стратегия локализации нескольких ошибок.
        /// </summary>
        public IGrossErrorDetectionStrategy SelectGrossErrorStrategy(GlobalTestResult globalTest)
        {
            if (_explicitGrossErrorDetector is not null)
            {
                return _explicitGrossErrorDetector;
            }

            var severelyUnbalancedNodes = globalTest.Residuals.Count(
                residual => Math.Abs(residual) > SevereNodeResidualThreshold);

            return severelyUnbalancedNodes > 1
                ? _iterativeStrategy
                : _singlePassStrategy;
        }
    }
}
