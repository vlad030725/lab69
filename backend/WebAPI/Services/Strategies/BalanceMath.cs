using MathNet.Numerics.Distributions;
using MathNet.Numerics.LinearAlgebra;
using WebAPI.Models;

namespace WebAPI.Services.Strategies
{
    /// <summary>
    /// Общие математические операции для построения матриц баланса и расчета статистик глобального теста.
    /// </summary>
    internal static class BalanceMath
    {
        public const double ToleranceToStdCoefficient = 1.96;
        public const double Alpha = 0.05;

        public static GlobalTestResult CalculateGlobalTest(IReadOnlyList<FlowDto> flows, IReadOnlyList<string> balanceNodes)
        {
            var aeq = BuildBalanceMatrix(flows, balanceNodes);
            var x0 = Vector<double>.Build.Dense(flows.Select(flow => flow.Value).ToArray());
            var std = BuildStandardDeviations(flows);
            var a = Matrix<double>.Build.DenseOfArray(aeq);
            var sigma = Matrix<double>.Build.DenseDiagonal(flows.Count, flows.Count, i => std[i] * std[i]);
            var residuals = a * x0;
            var residualCovariance = a * sigma * a.Transpose();
            var original = residuals.DotProduct(residualCovariance.PseudoInverse() * residuals);
            var degreeOfFreedom = balanceNodes.Count;
            var limit = degreeOfFreedom == 0 ? 0.0 : ChiSquared.InvCDF(degreeOfFreedom, 1.0 - Alpha);
            var normalized = original == 0.0 && limit == 0.0 ? 0.0 : original / limit;

            return new GlobalTestResult
            {
                Original = original,
                Limit = limit,
                Normalized = normalized,
                DegreeOfFreedom = degreeOfFreedom,
                Alpha = Alpha,
                Passed = normalized <= 1.0,
                Residuals = residuals.ToList()
            };
        }

        public static List<GrossErrorCandidate> EvaluateCandidates(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<FlowDto>? balancedFlows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult globalTest)
        {
            var candidates = new List<GrossErrorCandidate>();
            var std = BuildStandardDeviations(flows);
            var unmeasuredStd = 100.0 * (flows.Count == 0 ? 1.0 : Math.Max(1.0, flows.Max(flow => Math.Abs(flow.Value))));
            var unmeasuredVariance = unmeasuredStd * unmeasuredStd;
            var a = Matrix<double>.Build.DenseOfArray(BuildBalanceMatrix(flows, balanceNodes));
            var x0 = Vector<double>.Build.Dense(flows.Select(flow => flow.Value).ToArray());
            var sigma = Matrix<double>.Build.DenseDiagonal(flows.Count, flows.Count, i => std[i] * std[i]);
            var residuals = a * x0;
            var residualCovariance = a * sigma * a.Transpose();
            var residualCovarianceInverse = residualCovariance.PseudoInverse();

            for (var i = 0; i < flows.Count; i++)
            {
                if (!flows[i].Active || !flows[i].IsMeasured)
                {
                    continue;
                }

                var balanceColumn = a.Column(i);
                var candidateCovariance = residualCovariance + (unmeasuredVariance - std[i] * std[i]) * balanceColumn.OuterProduct(balanceColumn);
                var testWithoutMeasurementNormalized = globalTest.Limit == 0.0
                    ? 0.0
                    : residuals.DotProduct(candidateCovariance.PseudoInverse() * residuals) / globalTest.Limit;
                var balancedValue = balancedFlows is not null ? balancedFlows[i].Value : flows[i].Value;
                var adjustment = balancedValue - flows[i].Value;
                var detectionDenominator = Math.Sqrt(balanceColumn.DotProduct(residualCovarianceInverse * balanceColumn));
                var detectionScore = detectionDenominator == 0.0
                    ? 0.0
                    : Math.Abs(balanceColumn.DotProduct(residualCovarianceInverse * residuals)) / detectionDenominator;

                candidates.Add(new GrossErrorCandidate
                {
                    FlowId = flows[i].Id,
                    Value = flows[i].Value,
                    BalancedValue = balancedValue,
                    Adjustment = adjustment,
                    StandardDeviation = std[i],
                    NormalizedAdjustment = std[i] == 0.0 ? 0.0 : Math.Abs(adjustment) / std[i],
                    DetectionScore = detectionScore,
                    GlobalTestAfterExclusion = testWithoutMeasurementNormalized,
                    Improvement = globalTest.Normalized - testWithoutMeasurementNormalized
                });
            }

            return candidates
                .OrderByDescending(candidate => candidate.DetectionScore)
                .ThenBy(candidate => candidate.GlobalTestAfterExclusion)
                .ToList();
        }

        public static double[] BuildStandardDeviations(IReadOnlyList<FlowDto> flows)
        {
            var maxValue = flows.Count == 0 ? 1.0 : Math.Max(1.0, flows.Max(flow => Math.Abs(flow.Value)));
            var result = new double[flows.Count];

            for (var i = 0; i < flows.Count; i++)
            {
                EnsurePositiveTolerance(flows[i].Tolerance, i);
                result[i] = flows[i].IsMeasured
                    ? flows[i].Tolerance / ToleranceToStdCoefficient
                    : 100.0 * maxValue;
            }

            return result;
        }

        public static double[,] BuildBalanceMatrix(IReadOnlyList<FlowDto> flows, IReadOnlyList<string> balanceNodes)
        {
            var aeq = new double[balanceNodes.Count, flows.Count];

            for (var row = 0; row < balanceNodes.Count; row++)
            {
                for (var column = 0; column < flows.Count; column++)
                {
                    aeq[row, column] = GetNodeCoefficient(flows[column], balanceNodes[row]);
                }
            }

            return aeq;
        }

        public static double[] BuildBalanceRightPart(IReadOnlyList<FlowDto> fixedFlows, IReadOnlyList<string> balanceNodes)
        {
            var beq = new double[balanceNodes.Count];

            for (var row = 0; row < balanceNodes.Count; row++)
            {
                foreach (var fixedFlow in fixedFlows)
                {
                    beq[row] -= GetNodeCoefficient(fixedFlow, balanceNodes[row]) * fixedFlow.Value;
                }
            }

            return beq;
        }

        public static void EnsurePositiveTolerance(double tolerance, int index)
        {
            if (tolerance <= 0)
            {
                throw new ArgumentException($"Допуск потока {index + 1} должен быть больше нуля");
            }
        }

        public static FlowDto CloneFlow(FlowDto flow)
        {
            return new FlowDto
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
            };
        }

        public static double GetNodeCoefficient(FlowDto flow, string node)
        {
            var coefficient = 0.0;

            if (string.Equals(flow.To, node, StringComparison.OrdinalIgnoreCase))
            {
                coefficient += 1.0;
            }

            if (string.Equals(flow.From, node, StringComparison.OrdinalIgnoreCase))
            {
                coefficient -= 1.0;
            }

            return coefficient;
        }
    }
}
