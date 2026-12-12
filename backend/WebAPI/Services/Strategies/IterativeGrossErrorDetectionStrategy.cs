using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WebAPI.Configuration;
using WebAPI.Models;

namespace WebAPI.Services.Strategies
{
    /// <summary>
    /// Итеративная стратегия поиска грубых ошибок: выполняет однопроходную оценку кандидатов,
    /// а затем последовательно исключает потоки (переводя их в неизмеряемые) до прохождения глобального теста.
    /// </summary>
    public class IterativeGrossErrorDetectionStrategy : SinglePassGrossErrorDetectionStrategy
    {
        public IterativeGrossErrorDetectionStrategy()
            : base(0, 64)
        {
        }

        [ActivatorUtilitiesConstructor]
        public IterativeGrossErrorDetectionStrategy(IOptions<BalanceSolverOptions> options)
            : base(options)
        {
        }

        public IterativeGrossErrorDetectionStrategy(
            int maxDegreeOfParallelism,
            int parallelFlowThreshold = 64)
            : base(maxDegreeOfParallelism, parallelFlowThreshold)
        {
        }

        public override GrossErrorDetectionResult Detect(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<FlowDto> balancedFlows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult globalTest)
        {
            var result = base.Detect(flows, balancedFlows, balanceNodes, globalTest);
            result.StrategyName = nameof(IterativeGrossErrorDetectionStrategy);

            if (result.HasSuspectedError)
            {
                var (suspectedIds, finalTestNormalized, steps) = DetectMultipleGrossErrors(flows, balanceNodes, globalTest);
                result.SuspectedFlowIds = suspectedIds;
                result.SuspectedFlowId = suspectedIds.FirstOrDefault();
                result.BestGlobalTestAfterExclusion = finalTestNormalized;
                result.EvaluatedTreeNodes = steps;
                result.MaxDepthReached = suspectedIds.Count;
            }

            return result;
        }

        private (List<string> SuspectedIds, double FinalNormalizedTest, int Steps) DetectMultipleGrossErrors(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult initialGlobalTest)
        {
            var workingFlows = flows.Select(BalanceMath.CloneFlow).ToList();
            var result = new List<string>();
            var currentTest = initialGlobalTest;
            var maxIterations = workingFlows.Count(flow => flow.Active && flow.IsMeasured);
            var steps = 0;

            for (var iteration = 0; iteration < maxIterations && !currentTest.Passed; iteration++)
            {
                steps++;
                var candidate = BalanceMath.EvaluateCandidates(
                        workingFlows,
                        null,
                        balanceNodes,
                        currentTest,
                        MaxDegreeOfParallelism,
                        ParallelFlowThreshold)
                    .FirstOrDefault();

                if (candidate is null || candidate.DetectionScore <= 0.0)
                {
                    break;
                }

                var flow = workingFlows.FirstOrDefault(item => item.Id == candidate.FlowId);

                if (flow is null || result.Contains(flow.Id, StringComparer.OrdinalIgnoreCase))
                {
                    break;
                }

                result.Add(flow.Id);
                flow.IsMeasured = false;
                currentTest = BalanceMath.CalculateGlobalTest(workingFlows, balanceNodes);
            }

            return (result, currentTest.Normalized, Math.Max(1, steps));
        }
    }
}
