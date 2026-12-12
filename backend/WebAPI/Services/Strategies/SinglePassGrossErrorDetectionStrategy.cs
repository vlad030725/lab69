using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WebAPI.Configuration;
using WebAPI.Models;

namespace WebAPI.Services.Strategies
{
    /// <summary>
    /// Быстрая однопроходная стратегия поиска грубой ошибки: находит наиболее вероятный поток с ошибкой
    /// без итеративного пересчета цепочки множественных ошибок.
    /// </summary>
    public class SinglePassGrossErrorDetectionStrategy : IGrossErrorDetectionStrategy
    {
        public int MaxDegreeOfParallelism { get; }
        public int ParallelFlowThreshold { get; }

        public SinglePassGrossErrorDetectionStrategy()
            : this(0, 64)
        {
        }

        [ActivatorUtilitiesConstructor]
        public SinglePassGrossErrorDetectionStrategy(IOptions<BalanceSolverOptions> options)
            : this(
                options?.Value.MaxDegreeOfParallelism ?? 0,
                options?.Value.ParallelFlowThreshold ?? 64)
        {
        }

        public SinglePassGrossErrorDetectionStrategy(
            int maxDegreeOfParallelism,
            int parallelFlowThreshold = 64)
        {
            MaxDegreeOfParallelism = maxDegreeOfParallelism;
            ParallelFlowThreshold = Math.Max(1, parallelFlowThreshold);
        }

        public virtual GrossErrorDetectionResult Detect(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<FlowDto> balancedFlows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult globalTest)
        {
            var result = new GrossErrorDetectionResult
            {
                Performed = true,
                StrategyName = GetType().Name,
                EvaluatedTreeNodes = 1,
                MaxDepthReached = 0,
                OriginalGlobalTest = globalTest.Normalized,
                BestGlobalTestAfterExclusion = globalTest.Normalized
            };

            if (globalTest.Passed)
            {
                return result;
            }

            result.Candidates = BalanceMath.EvaluateCandidates(
                flows,
                balancedFlows,
                balanceNodes,
                globalTest,
                MaxDegreeOfParallelism,
                ParallelFlowThreshold);

            var best = result.Candidates.FirstOrDefault();
            if (best is null)
            {
                return result;
            }

            best.IsSuspected = best.DetectionScore > 0.0;
            result.HasSuspectedError = best.IsSuspected;
            result.SuspectedFlowId = best.IsSuspected ? best.FlowId : null;
            result.BestGlobalTestAfterExclusion = best.GlobalTestAfterExclusion;

            if (result.HasSuspectedError && best.FlowId is not null)
            {
                result.SuspectedFlowIds = [best.FlowId];
                result.MaxDepthReached = 1;
            }

            return result;
        }
    }
}
