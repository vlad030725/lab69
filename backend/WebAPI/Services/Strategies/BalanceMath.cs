using System.Buffers;
using System.Collections.Concurrent;
using MathNet.Numerics.Distributions;
using MathNet.Numerics.LinearAlgebra;
using MathNet.Numerics.LinearAlgebra.Double;
using WebAPI.Models;

namespace WebAPI.Services.Strategies
{
    /// <summary>
    /// Общие математические операции для построения матриц баланса, расчета статистик глобального теста
    /// и параллельной оценки кандидатов грубых ошибок.
    /// </summary>
    public static class BalanceMath
    {
        public const double ToleranceToStdCoefficient = 1.96;
        public const double Alpha = 0.05;
        private const int DefaultParallelMatrixThreshold = 48;
        private const int DefaultParallelFlowThreshold = 64;

        internal readonly record struct FlowEndpoints(int FromNodeIndex, int ToNodeIndex);

        public static int ResolveMaxDegreeOfParallelism(int maxDegreeOfParallelism)
        {
            return maxDegreeOfParallelism <= 0 ? Environment.ProcessorCount : maxDegreeOfParallelism;
        }

        public static GlobalTestResult CalculateGlobalTest(IReadOnlyList<FlowDto> flows, IReadOnlyList<string> balanceNodes)
        {
            var m = balanceNodes.Count;
            var n = flows.Count;

            if (m == 0 || n == 0)
            {
                return new GlobalTestResult
                {
                    DegreeOfFreedom = m,
                    Alpha = Alpha,
                    Passed = true
                };
            }

            var endpoints = BuildFlowEndpoints(flows, balanceNodes);
            var std = BuildStandardDeviations(flows);
            var (residualsArray, covArray) = AssembleResidualsAndCovariance(flows, endpoints, std, m);

            var residuals = Vector<double>.Build.Dense(residualsArray);
            var residualCovariance = Matrix<double>.Build.DenseOfArray(covArray);
            var solved = SolveSymmetricSystem(residualCovariance, residuals);
            var original = Math.Max(0.0, residuals.DotProduct(solved));
            var degreeOfFreedom = m;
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
                Residuals = residualsArray.ToList()
            };
        }

        /// <summary>
        /// Оптимизированная оценка кандидатов грубых ошибок:
        /// использует разреженную сборку ковариационной матрицы V = A * Sigma * A^T, параллельное обращение матрицы
        /// через разложение Холецкого и формулу Шермана — Моррисона для ранг-1 обновления обратной матрицы за O(1) на поток.
        /// </summary>
        public static List<GrossErrorCandidate> EvaluateCandidates(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<FlowDto>? balancedFlows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult globalTest,
            int maxDegreeOfParallelism = 1,
            int parallelFlowThreshold = DefaultParallelFlowThreshold)
        {
            var m = balanceNodes.Count;
            var n = flows.Count;

            if (m == 0 || n == 0)
            {
                return [];
            }

            var effectiveDop = ResolveMaxDegreeOfParallelism(maxDegreeOfParallelism);
            var endpoints = BuildFlowEndpoints(flows, balanceNodes);
            var std = BuildStandardDeviations(flows);
            var unmeasuredStd = 100.0 * Math.Max(1.0, flows.Max(flow => Math.Abs(flow.Value)));
            var unmeasuredVariance = unmeasuredStd * unmeasuredStd;

            var (residualsArray, covArray) = AssembleResidualsAndCovariance(flows, endpoints, std, m);

            var residuals = Vector<double>.Build.Dense(residualsArray);
            var residualCovariance = Matrix<double>.Build.DenseOfArray(covArray);
            var residualCovarianceInverse = InvertSymmetricMatrix(residualCovariance, effectiveDop);
            var vInvR = residualCovarianceInverse * residuals;
            var baseOriginalTest = residuals.DotProduct(vInvR);

            GrossErrorCandidate CreateShermanMorrisonCandidate(int i)
            {
                var ep = endpoints[i];
                var (aDotVInvR, aDotVInvA) = ComputeQuadraticForms(ep, residualCovarianceInverse, vInvR);

                var detectionDenominator = Math.Sqrt(aDotVInvA);
                var detectionScore = detectionDenominator <= 1e-15
                    ? 0.0
                    : Math.Abs(aDotVInvR) / detectionDenominator;

                // Формула Шермана — Моррисона без потери значимости при вычитании близких чисел
                var deltaVar = unmeasuredVariance - std[i] * std[i];
                var shermanDenominator = 1.0 + deltaVar * aDotVInvA;
                double testWithoutMeasurementOriginal;
                if (aDotVInvA <= 1e-15 || shermanDenominator <= 1e-15)
                {
                    testWithoutMeasurementOriginal = baseOriginalTest;
                }
                else
                {
                    var rankOneReduction = (aDotVInvR * aDotVInvR) / aDotVInvA;
                    var asymptoticResidual = Math.Max(0.0, baseOriginalTest - rankOneReduction);
                    testWithoutMeasurementOriginal = asymptoticResidual + (rankOneReduction / shermanDenominator);
                }

                var testWithoutMeasurementNormalized = globalTest.Limit == 0.0
                    ? 0.0
                    : testWithoutMeasurementOriginal / globalTest.Limit;

                var balancedValue = balancedFlows is not null ? balancedFlows[i].Value : flows[i].Value;
                var adjustment = balancedValue - flows[i].Value;

                return new GrossErrorCandidate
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
                };
            }

            List<GrossErrorCandidate> candidates;
            if (effectiveDop > 1 && n >= parallelFlowThreshold)
            {
                var slots = new GrossErrorCandidate?[n];
                var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = effectiveDop };
                Parallel.For(0, n, parallelOptions, i =>
                {
                    if (flows[i].Active && flows[i].IsMeasured)
                    {
                        slots[i] = CreateShermanMorrisonCandidate(i);
                    }
                });

                candidates = new List<GrossErrorCandidate>(n);
                for (var i = 0; i < n; i++)
                {
                    if (slots[i] is not null)
                    {
                        candidates.Add(slots[i]!);
                    }
                }
            }
            else
            {
                candidates = new List<GrossErrorCandidate>(n);
                for (var i = 0; i < n; i++)
                {
                    if (flows[i].Active && flows[i].IsMeasured)
                    {
                        candidates.Add(CreateShermanMorrisonCandidate(i));
                    }
                }
            }

            return SortCandidates(candidates);
        }

        /// <summary>
        /// Первоначальный вариант оценки кандидатов грубых ошибок (до оптимизации Шермана — Моррисона):
        /// для каждого измеряемого активного потока выполняет явное исключение измерения (<c>IsMeasured = false</c>)
        /// и полный независимый пересчет статистики глобального теста, распределяя независимые расчеты по потокам CPU.
        /// </summary>
        public static List<GrossErrorCandidate> EvaluateCandidatesOriginal(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<FlowDto>? balancedFlows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult globalTest,
            int maxDegreeOfParallelism = 0)
        {
            var m = balanceNodes.Count;
            var n = flows.Count;

            if (m == 0 || n == 0)
            {
                return [];
            }

            var effectiveDop = ResolveMaxDegreeOfParallelism(maxDegreeOfParallelism);
            var endpoints = BuildFlowEndpoints(flows, balanceNodes);
            var std = BuildStandardDeviations(flows);
            var (residualsArray, covArray) = AssembleResidualsAndCovariance(flows, endpoints, std, m);

            var residuals = Vector<double>.Build.Dense(residualsArray);
            var residualCovariance = Matrix<double>.Build.DenseOfArray(covArray);
            var residualCovarianceInverse = InvertSymmetricMatrix(residualCovariance, effectiveDop);
            var vInvR = residualCovarianceInverse * residuals;

            GrossErrorCandidate CreateOriginalCandidate(int i)
            {
                var candidateFlows = new List<FlowDto>(n);
                for (var k = 0; k < n; k++)
                {
                    var cloned = CloneFlow(flows[k]);
                    if (k == i)
                    {
                        cloned.IsMeasured = false;
                    }

                    candidateFlows.Add(cloned);
                }

                var testWithoutMeasurement = CalculateGlobalTest(candidateFlows, balanceNodes);
                var ep = endpoints[i];
                var (aDotVInvR, aDotVInvA) = ComputeQuadraticForms(ep, residualCovarianceInverse, vInvR);

                var detectionDenominator = Math.Sqrt(aDotVInvA);
                var detectionScore = detectionDenominator <= 1e-15
                    ? 0.0
                    : Math.Abs(aDotVInvR) / detectionDenominator;

                var balancedValue = balancedFlows is not null ? balancedFlows[i].Value : flows[i].Value;
                var adjustment = balancedValue - flows[i].Value;

                return new GrossErrorCandidate
                {
                    FlowId = flows[i].Id,
                    Value = flows[i].Value,
                    BalancedValue = balancedValue,
                    Adjustment = adjustment,
                    StandardDeviation = std[i],
                    NormalizedAdjustment = std[i] == 0.0 ? 0.0 : Math.Abs(adjustment) / std[i],
                    DetectionScore = detectionScore,
                    GlobalTestAfterExclusion = testWithoutMeasurement.Normalized,
                    Improvement = globalTest.Normalized - testWithoutMeasurement.Normalized
                };
            }

            var candidates = new List<GrossErrorCandidate>(n);
            if (effectiveDop > 1 && n > 1)
            {
                var slots = new GrossErrorCandidate?[n];
                var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = effectiveDop };
                Parallel.For(0, n, parallelOptions, i =>
                {
                    if (flows[i].Active && flows[i].IsMeasured)
                    {
                        slots[i] = CreateOriginalCandidate(i);
                    }
                });

                for (var i = 0; i < n; i++)
                {
                    if (slots[i] is not null)
                    {
                        candidates.Add(slots[i]!);
                    }
                }
            }
            else
            {
                for (var i = 0; i < n; i++)
                {
                    if (flows[i].Active && flows[i].IsMeasured)
                    {
                        candidates.Add(CreateOriginalCandidate(i));
                    }
                }
            }

            return SortCandidates(candidates);
        }

        internal static FlowEndpoints[] BuildFlowEndpoints(IReadOnlyList<FlowDto> flows, IReadOnlyList<string> balanceNodes)
        {
            var nodeIndexMap = new Dictionary<string, int>(balanceNodes.Count, StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < balanceNodes.Count; i++)
            {
                nodeIndexMap[balanceNodes[i]] = i;
            }

            var endpoints = new FlowEndpoints[flows.Count];
            for (var i = 0; i < flows.Count; i++)
            {
                var fromIdx = !string.IsNullOrWhiteSpace(flows[i].From) && nodeIndexMap.TryGetValue(flows[i].From, out var fIdx)
                    ? fIdx
                    : -1;
                var toIdx = !string.IsNullOrWhiteSpace(flows[i].To) && nodeIndexMap.TryGetValue(flows[i].To, out var tIdx)
                    ? tIdx
                    : -1;

                endpoints[i] = new FlowEndpoints(fromIdx, toIdx);
            }

            return endpoints;
        }

        /// <summary>
        /// Обращение симметричной положительно определенной матрицы через разложение Холецкого (V = L * L^T)
        /// с параллельным решением m независимых треугольных СЛАУ по столбцам.
        /// </summary>
        public static Matrix<double> InvertSymmetricMatrix(
            Matrix<double> matrix,
            int maxDegreeOfParallelism = 1,
            int parallelMatrixThreshold = DefaultParallelMatrixThreshold)
        {
            var m = matrix.RowCount;
            try
            {
                var cholesky = matrix.Cholesky();
                var effectiveDop = ResolveMaxDegreeOfParallelism(maxDegreeOfParallelism);

                if (effectiveDop > 1 && m >= parallelMatrixThreshold && cholesky.Factor is DenseMatrix denseFactor)
                {
                    var lValues = denseFactor.Values;
                    var invValues = new double[m * m];
                    var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = effectiveDop };

                    Parallel.ForEach(
                        Partitioner.Create(0, m),
                        parallelOptions,
                        () => ArrayPool<double>.Shared.Rent(m),
                        (range, _, yBuffer) =>
                        {
                            for (var col = range.Item1; col < range.Item2; col++)
                            {
                                Array.Clear(yBuffer, col, m - col);
                                yBuffer[col] = 1.0;

                                // Прямая подстановка L * y = e_col (для i < col элементы y[i] равны нулю)
                                for (var j = col; j < m; j++)
                                {
                                    var colOffset = j * m;
                                    var yj = yBuffer[j] / lValues[colOffset + j];
                                    yBuffer[j] = yj;
                                    for (var i = j + 1; i < m; i++)
                                    {
                                        yBuffer[i] -= lValues[colOffset + i] * yj;
                                    }
                                }

                                // Обратная подстановка L^T * x = y
                                var outColOffset = col * m;
                                for (var i = m - 1; i >= 0; i--)
                                {
                                    var sum = i >= col ? yBuffer[i] : 0.0;
                                    var lColOffset = i * m;
                                    for (var j = i + 1; j < m; j++)
                                    {
                                        sum -= lValues[lColOffset + j] * invValues[outColOffset + j];
                                    }

                                    invValues[outColOffset + i] = sum / lValues[lColOffset + i];
                                }
                            }

                            return yBuffer;
                        },
                        yBuffer => ArrayPool<double>.Shared.Return(yBuffer));

                    return Matrix<double>.Build.Dense(m, m, invValues);
                }

                return cholesky.Solve(Matrix<double>.Build.DenseIdentity(m));
            }
            catch
            {
                return matrix.PseudoInverse();
            }
        }

        private static (double[] Residuals, double[,] Covariance) AssembleResidualsAndCovariance(
            IReadOnlyList<FlowDto> flows,
            FlowEndpoints[] endpoints,
            double[] std,
            int m)
        {
            var residualsArray = new double[m];
            var covArray = new double[m, m];

            for (var i = 0; i < flows.Count; i++)
            {
                var ep = endpoints[i];
                var val = flows[i].Value;
                var variance = std[i] * std[i];

                if (ep.ToNodeIndex >= 0)
                {
                    residualsArray[ep.ToNodeIndex] += val;
                    covArray[ep.ToNodeIndex, ep.ToNodeIndex] += variance;
                }

                if (ep.FromNodeIndex >= 0)
                {
                    residualsArray[ep.FromNodeIndex] -= val;
                    covArray[ep.FromNodeIndex, ep.FromNodeIndex] += variance;
                }

                if (ep.ToNodeIndex >= 0 && ep.FromNodeIndex >= 0 && ep.ToNodeIndex != ep.FromNodeIndex)
                {
                    covArray[ep.ToNodeIndex, ep.FromNodeIndex] -= variance;
                    covArray[ep.FromNodeIndex, ep.ToNodeIndex] -= variance;
                }
            }

            return (residualsArray, covArray);
        }

        private static (double ADotVInvR, double ADotVInvA) ComputeQuadraticForms(
            FlowEndpoints ep,
            Matrix<double> residualCovarianceInverse,
            Vector<double> vInvR)
        {
            var aDotVInvR = 0.0;
            var aDotVInvA = 0.0;

            if (ep.ToNodeIndex >= 0)
            {
                aDotVInvR += vInvR[ep.ToNodeIndex];
                aDotVInvA += residualCovarianceInverse[ep.ToNodeIndex, ep.ToNodeIndex];
            }

            if (ep.FromNodeIndex >= 0)
            {
                aDotVInvR -= vInvR[ep.FromNodeIndex];
                aDotVInvA += residualCovarianceInverse[ep.FromNodeIndex, ep.FromNodeIndex];
            }

            if (ep.ToNodeIndex >= 0 && ep.FromNodeIndex >= 0)
            {
                aDotVInvA -= 2.0 * residualCovarianceInverse[ep.ToNodeIndex, ep.FromNodeIndex];
            }

            return (aDotVInvR, Math.Max(0.0, aDotVInvA));
        }

        private static List<GrossErrorCandidate> SortCandidates(List<GrossErrorCandidate> candidates)
        {
            return candidates
                .OrderByDescending(candidate => Math.Round(candidate.DetectionScore, 12))
                .ThenBy(candidate => candidate.GlobalTestAfterExclusion)
                .ThenBy(candidate => candidate.StandardDeviation)
                .ToList();
        }

        private static Vector<double> SolveSymmetricSystem(Matrix<double> matrix, Vector<double> rightSide)
        {
            try
            {
                return matrix.Cholesky().Solve(rightSide);
            }
            catch
            {
                return matrix.PseudoInverse() * rightSide;
            }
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
            var endpoints = BuildFlowEndpoints(flows, balanceNodes);

            for (var column = 0; column < flows.Count; column++)
            {
                var ep = endpoints[column];
                if (ep.ToNodeIndex >= 0)
                {
                    aeq[ep.ToNodeIndex, column] += 1.0;
                }

                if (ep.FromNodeIndex >= 0)
                {
                    aeq[ep.FromNodeIndex, column] -= 1.0;
                }
            }

            return aeq;
        }

        public static double[] BuildBalanceRightPart(IReadOnlyList<FlowDto> fixedFlows, IReadOnlyList<string> balanceNodes)
        {
            var beq = new double[balanceNodes.Count];
            if (fixedFlows.Count == 0 || balanceNodes.Count == 0)
            {
                return beq;
            }

            var endpoints = BuildFlowEndpoints(fixedFlows, balanceNodes);
            for (var i = 0; i < fixedFlows.Count; i++)
            {
                var ep = endpoints[i];
                var val = fixedFlows[i].Value;
                if (ep.ToNodeIndex >= 0)
                {
                    beq[ep.ToNodeIndex] -= val;
                }

                if (ep.FromNodeIndex >= 0)
                {
                    beq[ep.FromNodeIndex] += val;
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
