using WebAPI.Models;

namespace WebAPI.Services.Strategies
{
    /// <summary>
    /// Стратегия обнаружения грубых погрешностей измерений (Gross Error Detection).
    /// </summary>
    public interface IGrossErrorDetectionStrategy
    {
        GrossErrorDetectionResult Detect(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<FlowDto> balancedFlows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult globalTest);
    }
}
