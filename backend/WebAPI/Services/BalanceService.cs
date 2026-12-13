using System.Runtime.ExceptionServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WebAPI.Configuration;
using WebAPI.Models;
using WebAPI.Services.Factories;
using WebAPI.Services.Strategies;

namespace WebAPI.Services
{
    public class BalanceService : IBalanceService
    {
        private readonly ILogger<BalanceService>? _logger;
        private readonly IQpSolverStrategy _qpSolver;
        private readonly IGrossErrorStrategyFactory _strategyFactory;
        private readonly IGrossErrorDetectionStrategy? _explicitGrossErrorDetector;
        private readonly BalanceSolverOptions _options;

        /// <summary>
        /// Основной конструктор для DI-контейнера: все зависимости разрешаются через IoC без создания объектов вручную.
        /// </summary>
        [ActivatorUtilitiesConstructor]
        public BalanceService(
            IQpSolverStrategy qpSolver,
            IGrossErrorStrategyFactory strategyFactory,
            IOptions<BalanceSolverOptions> options,
            ILogger<BalanceService> logger)
        {
            ArgumentNullException.ThrowIfNull(qpSolver);
            ArgumentNullException.ThrowIfNull(strategyFactory);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(logger);

            _qpSolver = qpSolver;
            _strategyFactory = strategyFactory;
            _options = options.Value;
            _logger = logger;
        }

        /// <summary>
        /// Вспомогательный конструктор для модульных тестов и явной подстановки конкретной стратегии.
        /// </summary>
        public BalanceService(
            ILogger<BalanceService>? logger = null,
            IQpSolverStrategy? qpSolver = null,
            IGrossErrorDetectionStrategy? grossErrorDetector = null,
            BalanceSolverOptions? options = null)
        {
            _logger = logger;
            _options = options ?? new BalanceSolverOptions();
            _qpSolver = qpSolver ?? new GoldfarbIdnaniSolverStrategy(
                _options.MaxDegreeOfParallelism,
                _options.ParallelFlowThreshold);
            _strategyFactory = new GrossErrorStrategyFactory(_options);
            _explicitGrossErrorDetector = grossErrorDetector;
        }

        public BalanceResponse Solve(BalanceRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);

            var response = new BalanceResponse
            {
                BalancedFlows = request.Flows.Select(BalanceMath.CloneFlow).ToList()
            };

            var activeFlows = new List<FlowDto>(request.Flows.Count);
            var activeIndices = new List<int>(request.Flows.Count);
            var fixedFlows = new List<FlowDto>();

            for (var i = 0; i < request.Flows.Count; i++)
            {
                var flow = request.Flows[i];
                if (flow.Active)
                {
                    activeFlows.Add(flow);
                    activeIndices.Add(i);
                }
                else
                {
                    fixedFlows.Add(flow);
                }
            }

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

                var activeCount = activeFlows.Count;
                var x0 = new double[activeCount];
                var tols = new double[activeCount];
                var min = new double[activeCount];
                var max = new double[activeCount];

                for (var i = 0; i < activeCount; i++)
                {
                    var flow = activeFlows[i];
                    x0[i] = flow.Value;
                    tols[i] = flow.Tolerance;
                    min[i] = flow.Min;
                    max[i] = flow.Max;
                }

                var aeq = BalanceMath.BuildBalanceMatrix(activeFlows, balanceNodes);
                var beq = BalanceMath.BuildBalanceRightPart(fixedFlows, balanceNodes);

                double[] solution = [];
                var effectiveDop = _options.EffectiveMaxDegreeOfParallelism;

                // Распараллеливание двух независимых тяжелых стадий основного алгоритма:
                // 1) Статистический глобальный тест невязок (O(m^3) Холецкий)
                // 2) Квадратичное программирование сведения баланса (O(m^3) / O(n^3))
                if (_options.EnableParallelSolvePipeline &&
                    effectiveDop > 1 &&
                    request.Flows.Count >= _options.ParallelFlowThreshold)
                {
                    try
                    {
                        var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = Math.Min(2, effectiveDop) };
                        Parallel.Invoke(
                            parallelOptions,
                            () => response.GlobalTest = BalanceMath.CalculateGlobalTest(request.Flows, balanceNodes),
                            () => solution = _qpSolver.Solve(x0, tols, aeq, beq, min, max));
                    }
                    catch (AggregateException aggEx)
                    {
                        var flattened = aggEx.Flatten();
                        var domainException = flattened.InnerExceptions.FirstOrDefault(
                            inner => inner is ArgumentException or InvalidOperationException);

                        if (domainException is not null)
                        {
                            ExceptionDispatchInfo.Capture(domainException).Throw();
                        }

                        throw;
                    }
                }
                else
                {
                    response.GlobalTest = BalanceMath.CalculateGlobalTest(request.Flows, balanceNodes);
                    solution = _qpSolver.Solve(x0, tols, aeq, beq, min, max);
                }

                for (var i = 0; i < activeCount; i++)
                {
                    response.BalancedFlows[activeIndices[i]].Value = solution[i];
                }

                var grossErrorStrategy = SelectGrossErrorStrategy(response.GlobalTest!);
                _logger?.LogDebug("Выбрана стратегия поиска грубых ошибок: {StrategyName}", grossErrorStrategy.GetType().Name);

                response.GrossErrorDetection = grossErrorStrategy.Detect(
                    request.Flows,
                    response.BalancedFlows,
                    balanceNodes,
                    response.GlobalTest!);

                if (response.GrossErrorDetection?.HasSuspectedError == true)
                {
                    _logger?.LogWarning("Обнаружена грубая погрешность измерений. Подозреваемые потоки: {FlowIds}",
                        string.Join(", ", response.GrossErrorDetection.SuspectedFlowIds));
                }

                response.Status = "Оптимальное решение найдено";
                _logger?.LogInformation("Оптимальное решение найдено. Глобальный тест: {GlobalPassed}, Подозрений на ошибку: {HasGrossError}",
                    response.GlobalTest?.Passed, response.GrossErrorDetection?.HasSuspectedError ?? false);
            }
            catch (InvalidOperationException ex)
            {
                _logger?.LogError(ex, "Ошибка при сведении материального баланса: {ErrorMessage}", ex.Message);
                response.Status = ex.Message;

                // Даже если строгие метрологические границы не позволяют свести баланс,
                // глобальный тест и поиск грубых ошибок все равно должны указать на неисправный датчик.
                response.GlobalTest ??= BalanceMath.CalculateGlobalTest(request.Flows, balanceNodes);
                if (response.GrossErrorDetection is null && response.GlobalTest is not null)
                {
                    var grossErrorStrategy = SelectGrossErrorStrategy(response.GlobalTest);
                    response.GrossErrorDetection = grossErrorStrategy.Detect(
                        request.Flows,
                        response.BalancedFlows,
                        balanceNodes,
                        response.GlobalTest);
                }
            }
            catch (ArgumentException ex)
            {
                _logger?.LogError(ex, "Ошибка при сведении материального баланса: {ErrorMessage}", ex.Message);
                response.Status = ex.Message;
            }

            return response;
        }

        /// <summary>
        /// Динамический выбор стратегии поиска грубых ошибок через фабрику стратегий.
        /// </summary>
        public IGrossErrorDetectionStrategy SelectGrossErrorStrategy(GlobalTestResult globalTest)
        {
            if (_explicitGrossErrorDetector is not null)
            {
                return _explicitGrossErrorDetector;
            }

            return _strategyFactory.SelectStrategy(globalTest);
        }
    }
}
