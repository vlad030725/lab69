using WebAPI.Models;

namespace WebAPI.Services
{
    /// <summary>
    /// Генератор крупных сбалансированных моделей технологических установок
    /// (от 500 узлов и 2000 потоков и выше) для тестирования и профилирования поиска грубых ошибок.
    /// </summary>
    public static class LargePlantGenerator
    {
        public sealed record GeneratedPlantScenario(
            BalanceRequest Request,
            IReadOnlyList<FlowDto> TrueBalancedFlows,
            IReadOnlyList<string> InjectedErrorFlowIds);

        /// <summary>
        /// Генерирует строго сбалансированный технологический граф заданной размерности
        /// и вносит грубые ошибки измерений в указанное количество потоков.
        /// </summary>
        /// <param name="nodeCount">Количество балансовых узлов (например, 500 и более).</param>
        /// <param name="flowCount">Общее количество потоков (например, 2000 и более, должно быть >= 2 * nodeCount).</param>
        /// <param name="grossErrorCount">Количество вносимых грубых ошибок.</param>
        /// <param name="grossErrorMagnitude">Величина грубой ошибки (в единицах расхода).</param>
        /// <param name="seed">Зерно генератора случайных чисел для воспроизводимости.</param>
        public static GeneratedPlantScenario Generate(
            int nodeCount = 500,
            int flowCount = 2000,
            int grossErrorCount = 2,
            double grossErrorMagnitude = 35.0,
            int seed = 42)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(nodeCount, 2);
            ArgumentOutOfRangeException.ThrowIfLessThan(flowCount, nodeCount * 2);
            ArgumentOutOfRangeException.ThrowIfLessThan(grossErrorCount, 0);

            var random = new Random(seed);
            var nodes = new List<string>(nodeCount);
            for (var i = 1; i <= nodeCount; i++)
            {
                nodes.Add($"N{i}");
            }

            var netBalance = new double[nodeCount];
            var trueFlows = new List<FlowDto>(flowCount);
            var internalFlowIndices = new List<int>(flowCount - 2 * nodeCount);

            var flowNumber = 1;

            for (var i = 0; i < nodeCount; i++)
            {
                var value = Math.Round(150.0 + random.NextDouble() * 100.0, 4);
                var tolerance = Math.Round(value * 0.01, 4); // 1% допуск

                trueFlows.Add(new FlowDto
                {
                    Id = $"X{flowNumber++}",
                    From = $"Input_{i + 1}",
                    To = nodes[i],
                    Value = value,
                    Tolerance = tolerance,
                    Min = Math.Round(Math.Max(0.0, value * 0.1), 4),
                    Max = Math.Round(Math.Max(value * 2.0, value + 5.0 * tolerance), 4),
                    Active = true,
                    IsMeasured = true
                });

                netBalance[i] += value;
            }

            var internalCount = flowCount - 2 * nodeCount;
            for (var k = 0; k < internalCount; k++)
            {
                var fromIdx = k % (nodeCount - 1);
                var maxOffset = Math.Min(15, nodeCount - 1 - fromIdx);
                var offset = 1 + random.Next(maxOffset);
                var toIdx = fromIdx + offset;

                var maxTransfer = Math.Max(2.0, netBalance[fromIdx] * 0.15);
                var value = Math.Round(1.5 + random.NextDouble() * Math.Min(12.0, maxTransfer - 1.0), 4);
                var tolerance = Math.Round(Math.Max(0.05, value * 0.015), 4);

                internalFlowIndices.Add(trueFlows.Count);
                trueFlows.Add(new FlowDto
                {
                    Id = $"X{flowNumber++}",
                    From = nodes[fromIdx],
                    To = nodes[toIdx],
                    Value = value,
                    Tolerance = tolerance,
                    Min = Math.Round(Math.Max(0.0, value * 0.1), 4),
                    Max = Math.Round(Math.Max(value * 2.0, value + 5.0 * tolerance), 4),
                    Active = true,
                    IsMeasured = true
                });

                netBalance[fromIdx] -= value;
                netBalance[toIdx] += value;
            }

            for (var i = 0; i < nodeCount; i++)
            {
                var value = Math.Round(netBalance[i], 4);
                var tolerance = Math.Round(Math.Max(0.05, value * 0.01), 4);

                trueFlows.Add(new FlowDto
                {
                    Id = $"X{flowNumber++}",
                    From = nodes[i],
                    To = $"Output_{i + 1}",
                    Value = value,
                    Tolerance = tolerance,
                    Min = Math.Round(Math.Max(0.0, value * 0.1), 4),
                    Max = Math.Round(Math.Max(value * 2.0, value + 5.0 * tolerance), 4),
                    Active = true,
                    IsMeasured = true
                });

                netBalance[i] = 0.0;
            }

            var requestFlows = trueFlows.Select(flow => new FlowDto
            {
                Id = flow.Id,
                From = flow.From,
                To = flow.To,
                Value = flow.Value,
                Tolerance = flow.Tolerance,
                Min = flow.Min,
                Max = flow.Max,
                Active = flow.Active,
                IsMeasured = flow.IsMeasured
            }).ToList();

            var injectedIds = new List<string>(grossErrorCount);
            if (grossErrorCount > 0 && internalFlowIndices.Count > 0)
            {
                var stride = Math.Max(1, internalFlowIndices.Count / (grossErrorCount + 1));
                for (var e = 0; e < grossErrorCount; e++)
                {
                    var candidateIndex = internalFlowIndices[Math.Min(internalFlowIndices.Count - 1, (e + 1) * stride)];
                    InjectSensorError(requestFlows[candidateIndex], grossErrorMagnitude);
                    injectedIds.Add(requestFlows[candidateIndex].Id);
                }
            }

            var request = new BalanceRequest
            {
                Flows = requestFlows,
                BalanceNodes = nodes
            };

            return new GeneratedPlantScenario(request, trueFlows, injectedIds);
        }

        /// <summary>
        /// Сдвигает показание датчика на величину грубой ошибки, одновременно пересчитывая
        /// абсолютный метрологический допуск (по исходному классу точности датчика)
        /// и пропорционально сдвигая метрологические границы диапазона [Min, Max].
        /// </summary>
        private static void InjectSensorError(FlowDto flow, double shift)
        {
            var oldValue = flow.Value;
            var newValue = Math.Round(oldValue + shift, 4);
            var scale = Math.Abs(oldValue) > 1e-12
                ? Math.Abs(newValue) / Math.Abs(oldValue)
                : 1.0;

            var newTolerance = Math.Round(Math.Max(0.05, flow.Tolerance * scale), 4);
            var scaledMin = Math.Round(Math.Max(0.0, flow.Min * scale), 4);
            var scaledMax = Math.Round(Math.Max(scaledMin, flow.Max * scale), 4);

            flow.Value = newValue;
            flow.Tolerance = newTolerance;
            flow.Min = Math.Min(scaledMin, Math.Max(0.0, Math.Round(newValue - newTolerance, 4)));
            flow.Max = Math.Max(scaledMax, Math.Round(newValue + newTolerance, 4));
        }
    }
}
