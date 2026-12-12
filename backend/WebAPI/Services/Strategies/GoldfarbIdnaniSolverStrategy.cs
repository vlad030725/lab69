using Accord.Math.Optimization;
using MathNet.Numerics.LinearAlgebra;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WebAPI.Configuration;

namespace WebAPI.Services.Strategies
{
    /// <summary>
    /// Реализация решателя QP на основе метода Гольдфарба-Иднани (Goldfarb-Idnani)
    /// с быстрой аналитической KKT-проекцией Лагранжа и параллельным восстановлением вектора потоков
    /// для задач большой размерности.
    /// </summary>
    public class GoldfarbIdnaniSolverStrategy : IQpSolverStrategy
    {
        public int MaxDegreeOfParallelism { get; }
        public int ParallelFlowThreshold { get; }

        public GoldfarbIdnaniSolverStrategy()
            : this(0, 64)
        {
        }

        [ActivatorUtilitiesConstructor]
        public GoldfarbIdnaniSolverStrategy(IOptions<BalanceSolverOptions> options)
            : this(
                options?.Value.MaxDegreeOfParallelism ?? 0,
                options?.Value.ParallelFlowThreshold ?? 64)
        {
        }

        public GoldfarbIdnaniSolverStrategy(
            int maxDegreeOfParallelism,
            int parallelFlowThreshold = 64)
        {
            MaxDegreeOfParallelism = maxDegreeOfParallelism;
            ParallelFlowThreshold = Math.Max(1, parallelFlowThreshold);
        }

        public double[] Solve(
            double[] x0,
            double[] tols,
            double[,] aeq,
            double[] beq,
            double[] min,
            double[] max)
        {
            var n = x0.Length;

            for (var i = 0; i < n; i++)
            {
                BalanceMath.EnsurePositiveTolerance(tols[i], i);
                if (min[i] > max[i])
                {
                    throw new ArgumentException($"Минимальная граница потока {i + 1} больше максимальной");
                }
            }

            var effectiveDop = BalanceMath.ResolveMaxDegreeOfParallelism(MaxDegreeOfParallelism);

            if (TrySolveUnconstrainedBoundsAnalytically(
                    x0,
                    tols,
                    aeq,
                    beq,
                    min,
                    max,
                    effectiveDop,
                    ParallelFlowThreshold,
                    out var analyticalSolution))
            {
                return analyticalSolution;
            }

            return SolveWithGoldfarbIdnani(x0, tols, aeq, beq, min, max);
        }

        public static double[] SolveWithGoldfarbIdnani(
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
                BalanceMath.EnsurePositiveTolerance(tols[i], i);

                var w = 1.0 / (tols[i] * tols[i]);
                h[i, i] = 2.0 * w;
                f[i] = -2.0 * x0[i] * w;
            }

            var constraints = new List<LinearConstraint>(m + 2 * n);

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

                var rowMin = new double[n];
                rowMin[i] = 1.0;

                constraints.Add(new LinearConstraint(n)
                {
                    CombinedAs = rowMin,
                    ShouldBe = ConstraintType.GreaterThanOrEqualTo,
                    Value = min[i]
                });

                var rowMax = new double[n];
                rowMax[i] = 1.0;

                constraints.Add(new LinearConstraint(n)
                {
                    CombinedAs = rowMax,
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

        private static bool TrySolveUnconstrainedBoundsAnalytically(
            double[] x0,
            double[] tols,
            double[,] aeq,
            double[] beq,
            double[] min,
            double[] max,
            int effectiveDop,
            int parallelFlowThreshold,
            out double[] solution)
        {
            var n = x0.Length;
            var m = aeq.GetLength(0);
            solution = [];

            if (m == 0 || n == 0)
            {
                return false;
            }

            try
            {
                var d = new double[n];
                for (var j = 0; j < n; j++)
                {
                    d[j] = tols[j] * tols[j];
                }

                var ada = new double[m, m];
                var rhs = new double[m];

                for (var i = 0; i < m; i++)
                {
                    rhs[i] = -beq[i];
                }

                for (var j = 0; j < n; j++)
                {
                    var firstRow = -1;
                    var firstVal = 0.0;
                    var secondRow = -1;
                    var secondVal = 0.0;
                    var nonZeroCount = 0;

                    for (var i = 0; i < m; i++)
                    {
                        var aij = aeq[i, j];
                        if (aij == 0.0)
                        {
                            continue;
                        }

                        rhs[i] += aij * x0[j];
                        if (nonZeroCount == 0)
                        {
                            firstRow = i;
                            firstVal = aij;
                        }
                        else if (nonZeroCount == 1)
                        {
                            secondRow = i;
                            secondVal = aij;
                        }

                        nonZeroCount++;
                    }

                    var dj = d[j];
                    if (nonZeroCount == 1)
                    {
                        ada[firstRow, firstRow] += dj * firstVal * firstVal;
                    }
                    else if (nonZeroCount == 2)
                    {
                        ada[firstRow, firstRow] += dj * firstVal * firstVal;
                        ada[secondRow, secondRow] += dj * secondVal * secondVal;
                        var cross = dj * firstVal * secondVal;
                        ada[firstRow, secondRow] += cross;
                        ada[secondRow, firstRow] += cross;
                    }
                    else if (nonZeroCount > 2)
                    {
                        for (var r1 = 0; r1 < m; r1++)
                        {
                            var a1 = aeq[r1, j];
                            if (a1 == 0.0) continue;
                            for (var r2 = 0; r2 < m; r2++)
                            {
                                var a2 = aeq[r2, j];
                                if (a2 == 0.0) continue;
                                ada[r1, r2] += dj * a1 * a2;
                            }
                        }
                    }
                }

                var adaMatrix = Matrix<double>.Build.DenseOfArray(ada);
                var rhsVector = Vector<double>.Build.Dense(rhs);
                var lambda = adaMatrix.Cholesky().Solve(rhsVector);

                var candidate = new double[n];
                if (effectiveDop > 1 && n >= parallelFlowThreshold)
                {
                    var violated = 0;
                    var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = effectiveDop };
                    Parallel.For(0, n, parallelOptions, (j, loopState) =>
                    {
                        if (Volatile.Read(ref violated) != 0)
                        {
                            loopState.Stop();
                            return;
                        }

                        var atLambda = 0.0;
                        for (var i = 0; i < m; i++)
                        {
                            var aij = aeq[i, j];
                            if (aij != 0.0)
                            {
                                atLambda += aij * lambda[i];
                            }
                        }

                        var xj = x0[j] - d[j] * atLambda;
                        if (double.IsNaN(xj) || double.IsInfinity(xj) || xj < min[j] || xj > max[j])
                        {
                            Interlocked.Exchange(ref violated, 1);
                            loopState.Stop();
                            return;
                        }

                        candidate[j] = xj;
                    });

                    if (violated != 0)
                    {
                        return false;
                    }
                }
                else
                {
                    for (var j = 0; j < n; j++)
                    {
                        var atLambda = 0.0;
                        for (var i = 0; i < m; i++)
                        {
                            var aij = aeq[i, j];
                            if (aij != 0.0)
                            {
                                atLambda += aij * lambda[i];
                            }
                        }

                        var xj = x0[j] - d[j] * atLambda;
                        if (double.IsNaN(xj) || double.IsInfinity(xj) || xj < min[j] || xj > max[j])
                        {
                            return false;
                        }

                        candidate[j] = xj;
                    }
                }

                solution = candidate;
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
