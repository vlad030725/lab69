using Accord.Math.Optimization;
using MathNet.Numerics.Distributions;
using MathNet.Numerics.LinearAlgebra;
using Microsoft.Extensions.Logging;
using WebAPI.Models;

namespace WebAPI.Services
{
    public class BalanceService : IBalanceService
    {
        private readonly ILogger<BalanceService>? _logger;
        private const double ToleranceToStdCoefficient = 1.96;
        private const double Alpha = 0.05;

        public BalanceService(ILogger<BalanceService>? logger = null)
        {
            _logger = logger;
        }

        public BalanceResponse Solve(BalanceRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);

            var response = new BalanceResponse
            {
                BalancedFlows = request.Flows.Select(CloneFlow).ToList()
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
                var aeq = BuildBalanceMatrix(activeFlows.Select(item => item.Flow).ToList(), balanceNodes);
                var beq = BuildBalanceRightPart(request.Flows.Where(flow => !flow.Active).ToList(), balanceNodes);

                response.GlobalTest = CalculateGlobalTest(request.Flows, balanceNodes);

                var solution = Solver(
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

                response.GrossErrorDetection = CalculateGrossErrorDetection(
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

        private static double[] Solver(
            double[] x0,
            double[] tols,
            double[,] aeq,
            double[] beq,
            double[] min,
            double[] max)
        {
            var n = x0.Length;
            var m = aeq.GetLength(0);
            var h = new double[n, n];
            var f = new double[n];

            for (var i = 0; i < n; i++)
            {
                EnsurePositiveTolerance(tols[i], i);

                var w = 1.0 / (tols[i] * tols[i]);
                h[i, i] = 2.0 * w;
                f[i] = -2.0 * x0[i] * w;
            }

            var constraints = new List<LinearConstraint>();

            for (var i = 0; i < m; i++)
            {
                var row = new double[n];

                for (var j = 0; j < n; j++)
                {
                    row[j] = aeq[i, j];
                }

                constraints.Add(new LinearConstraint(n)
                {
                    CombinedAs = row,
                    ShouldBe = ConstraintType.EqualTo,
                    Value = beq[i]
                });
            }

            for (var i = 0; i < n; i++)
            {
                if (min[i] > max[i])
                {
                    throw new ArgumentException($"Минимальная граница потока {i + 1} больше максимальной");
                }

                var row = new double[n];
                row[i] = 1.0;

                constraints.Add(new LinearConstraint(n)
                {
                    CombinedAs = row,
                    ShouldBe = ConstraintType.GreaterThanOrEqualTo,
                    Value = min[i]
                });

                constraints.Add(new LinearConstraint(n)
                {
                    CombinedAs = row,
                    ShouldBe = ConstraintType.LesserThanOrEqualTo,
                    Value = max[i]
                });
            }

            var solver = new GoldfarbIdnani(new QuadraticObjectiveFunction(h, f), constraints);

            if (!solver.Minimize())
            {
                throw new InvalidOperationException("Оптимальное решение не найдено");
            }

            return solver.Solution;
        }

        private static GlobalTestResult CalculateGlobalTest(IReadOnlyList<FlowDto> flows, IReadOnlyList<string> balanceNodes)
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

        private static GrossErrorDetectionResult CalculateGrossErrorDetection(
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
                var adjustment = balancedFlows[i].Value - flows[i].Value;
                var detectionDenominator = Math.Sqrt(balanceColumn.DotProduct(residualCovarianceInverse * balanceColumn));
                var detectionScore = detectionDenominator == 0.0
                    ? 0.0
                    : Math.Abs(balanceColumn.DotProduct(residualCovarianceInverse * residuals)) / detectionDenominator;

                result.Candidates.Add(new GrossErrorCandidate
                {
                    FlowId = flows[i].Id,
                    Value = flows[i].Value,
                    BalancedValue = balancedFlows[i].Value,
                    Adjustment = adjustment,
                    StandardDeviation = std[i],
                    NormalizedAdjustment = std[i] == 0.0 ? 0.0 : Math.Abs(adjustment) / std[i],
                    DetectionScore = detectionScore,
                    GlobalTestAfterExclusion = testWithoutMeasurementNormalized,
                    Improvement = globalTest.Normalized - testWithoutMeasurementNormalized
                });
            }

            result.Candidates = result.Candidates
                .OrderByDescending(candidate => candidate.DetectionScore)
                .ThenBy(candidate => candidate.GlobalTestAfterExclusion)
                .ToList();

            var best = result.Candidates.FirstOrDefault();
            if (best is null)
            {
                return result;
            }

            best.IsSuspected = best.DetectionScore > 0.0;
            result.HasSuspectedError = best.IsSuspected;
            result.SuspectedFlowId = best.IsSuspected ? best.FlowId : null;
            result.BestGlobalTestAfterExclusion = best.GlobalTestAfterExclusion;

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
            var workingFlows = flows.Select(CloneFlow).ToList();
            var result = new List<string>();
            var currentTest = initialGlobalTest;
            var maxIterations = workingFlows.Count(flow => flow.Active && flow.IsMeasured);

            for (var iteration = 0; iteration < maxIterations && !currentTest.Passed; iteration++)
            {
                var candidate = FindBestGrossErrorCandidate(workingFlows, balanceNodes, currentTest);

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
                currentTest = CalculateGlobalTest(workingFlows, balanceNodes);
            }

            return result;
        }

        private static GrossErrorCandidate? FindBestGrossErrorCandidate(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult globalTest)
        {
            var std = BuildStandardDeviations(flows);
            var unmeasuredStd = 100.0 * (flows.Count == 0 ? 1.0 : Math.Max(1.0, flows.Max(flow => Math.Abs(flow.Value))));
            var unmeasuredVariance = unmeasuredStd * unmeasuredStd;
            var a = Matrix<double>.Build.DenseOfArray(BuildBalanceMatrix(flows, balanceNodes));
            var x0 = Vector<double>.Build.Dense(flows.Select(flow => flow.Value).ToArray());
            var sigma = Matrix<double>.Build.DenseDiagonal(flows.Count, flows.Count, i => std[i] * std[i]);
            var residuals = a * x0;
            var residualCovariance = a * sigma * a.Transpose();
            var residualCovarianceInverse = residualCovariance.PseudoInverse();
            GrossErrorCandidate? best = null;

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
                var detectionDenominator = Math.Sqrt(balanceColumn.DotProduct(residualCovarianceInverse * balanceColumn));
                var detectionScore = detectionDenominator == 0.0
                    ? 0.0
                    : Math.Abs(balanceColumn.DotProduct(residualCovarianceInverse * residuals)) / detectionDenominator;
                var candidate = new GrossErrorCandidate
                {
                    FlowId = flows[i].Id,
                    Value = flows[i].Value,
                    StandardDeviation = std[i],
                    DetectionScore = detectionScore,
                    GlobalTestAfterExclusion = testWithoutMeasurementNormalized,
                    Improvement = globalTest.Normalized - testWithoutMeasurementNormalized
                };

                if (best is null
                    || candidate.DetectionScore > best.DetectionScore
                    || candidate.DetectionScore == best.DetectionScore
                    && candidate.GlobalTestAfterExclusion < best.GlobalTestAfterExclusion)
                {
                    best = candidate;
                }
            }

            return best;
        }

        private static double[] BuildStandardDeviations(IReadOnlyList<FlowDto> flows)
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

        private static double[,] BuildBalanceMatrix(IReadOnlyList<FlowDto> flows, IReadOnlyList<string> balanceNodes)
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

        private static double[] BuildBalanceRightPart(IReadOnlyList<FlowDto> fixedFlows, IReadOnlyList<string> balanceNodes)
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

        private static void EnsurePositiveTolerance(double tolerance, int index)
        {
            if (tolerance <= 0)
            {
                throw new ArgumentException($"Допуск потока {index + 1} должен быть больше нуля");
            }
        }

        private static FlowDto CloneFlow(FlowDto flow)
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

        private static double GetNodeCoefficient(FlowDto flow, string node)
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
