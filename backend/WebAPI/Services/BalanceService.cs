using Accord.Math.Optimization;
using WebAPI.Models;

namespace WebAPI.Services
{
    public class BalanceService : IBalanceService
    {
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
                response.Status = "Недостаточно данных для расчета";
                return response;
            }

            try
            {
                var x0 = activeFlows.Select(item => item.Flow.Value).ToArray();
                var tols = activeFlows.Select(item => item.Flow.Tolerance).ToArray();
                var aeq = new double[balanceNodes.Count, activeFlows.Count];
                var beq = new double[balanceNodes.Count];

                for (var i = 0; i < balanceNodes.Count; i++)
                {
                    var node = balanceNodes[i];

                    for (var j = 0; j < activeFlows.Count; j++)
                    {
                        aeq[i, j] = GetNodeCoefficient(activeFlows[j].Flow, node);
                    }

                    foreach (var fixedFlow in request.Flows.Where(flow => !flow.Active))
                    {
                        beq[i] -= GetNodeCoefficient(fixedFlow, node) * fixedFlow.Value;
                    }
                }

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

                response.Status = "Оптимальное решение найдено";
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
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
                if (tols[i] <= 0)
                {
                    throw new ArgumentException($"Допуск потока {i + 1} должен быть больше нуля");
                }

                var w = 1.0 / (tols[i] * tols[i]);
                h[i, i] = 2.0 * w;
                f[i] = -2.0 * x0[i] * w;
            }

            var objectiveFunction = new QuadraticObjectiveFunction(h, f);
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

            var solver = new GoldfarbIdnani(objectiveFunction, constraints);

            if (!solver.Minimize())
            {
                throw new InvalidOperationException("Оптимальное решение не найдено");
            }

            return solver.Solution;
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
                Active = flow.Active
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
