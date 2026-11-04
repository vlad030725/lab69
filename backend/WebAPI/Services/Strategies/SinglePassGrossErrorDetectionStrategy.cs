using WebAPI.Models;

namespace WebAPI.Services.Strategies
{
    /// <summary>
    /// Быстрая однопроходная стратегия поиска грубой ошибки: находит наиболее вероятный поток с ошибкой
    /// без итеративного пересчета цепочки множественных ошибок.
    /// </summary>
    public class SinglePassGrossErrorDetectionStrategy : IGrossErrorDetectionStrategy
    {
        public virtual GrossErrorDetectionResult Detect(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<FlowDto> balancedFlows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult globalTest)
        {
            var result = new GrossErrorDetectionResult
            {
                Performed = true,
                OriginalGlobalTest = globalTest.Normalized,
                BestGlobalTestAfterExclusion = globalTest.Normalized
            };

            if (globalTest.Passed)
            {
                return result;
            }

            result.Candidates = BalanceMath.EvaluateCandidates(flows, balancedFlows, balanceNodes, globalTest);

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
            }

            return result;
        }
    }
}
