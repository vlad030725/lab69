namespace WebAPI.Services.Strategies
{
    /// <summary>
    /// Стратегия решения задачи квадратичного программирования (QP) для сведения материального баланса.
    /// </summary>
    public interface IQpSolverStrategy
    {
        double[] Solve(
            double[] x0,
            double[] tols,
            double[,] aeq,
            double[] beq,
            double[] min,
            double[] max);
    }
}
