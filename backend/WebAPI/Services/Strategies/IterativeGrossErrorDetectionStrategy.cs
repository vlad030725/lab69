using WebAPI.Models;

namespace WebAPI.Services.Strategies
{
    /// <summary>
    /// Итеративная стратегия поиска грубых ошибок: выполняет однопроходную оценку кандидатов,
    /// а затем последовательно исключает потоки (переводя их в неизмеряемые) до прохождения глобального теста.
    /// </summary>
    public class IterativeGrossErrorDetectionStrategy : SinglePassGrossErrorDetectionStrategy
    {
        public override GrossErrorDetectionResult Detect(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<FlowDto> balancedFlows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult globalTest)
        {
            var result = base.Detect(flows, balancedFlows, balanceNodes, globalTest);

            if (result.HasSuspectedError)
            {
                result.SuspectedFlowIds = DetectMultipleGrossErrors(flows, balanceNodes, globalTest);
            }

            return result;
        }

        private static List<string> DetectMultipleGrossErrors(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult initialGlobalTest)
        {
            var workingFlows = flows.Select(BalanceMath.CloneFlow).ToList();
            var result = new List<string>();
            var currentTest = initialGlobalTest;
            var maxIterations = workingFlows.Count(flow => flow.Active && flow.IsMeasured);

            for (var iteration = 0; iteration < maxIterations && !currentTest.Passed; iteration++)
            {
                var candidate = BalanceMath.EvaluateCandidates(workingFlows, null, balanceNodes, currentTest).FirstOrDefault();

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

            return result;
        }
    }
}
