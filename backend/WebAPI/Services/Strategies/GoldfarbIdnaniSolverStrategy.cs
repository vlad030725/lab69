using Accord.Math.Optimization;

namespace WebAPI.Services.Strategies
{
    /// <summary>
    /// Реализация решателя QP на основе метода Гольдфарба-Иднани (Goldfarb-Idnani).
    /// </summary>
    public class GoldfarbIdnaniSolverStrategy : IQpSolverStrategy
    {
        public double[] Solve(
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
    }
}
