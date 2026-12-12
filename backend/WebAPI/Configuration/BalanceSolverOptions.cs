namespace WebAPI.Configuration
{
    /// <summary>
    /// Настройки решателя материального баланса, параллелизма и стратегий поиска грубых ошибок (паттерн Options).
    /// </summary>
    public class BalanceSolverOptions
    {
        public const string SectionName = "BalanceSolver";

        /// <summary>
        /// Максимальная степень параллелизма. Значение &lt;= 0 означает использование <see cref="Environment.ProcessorCount"/>.
        /// Значение 1 принудительно включает однопоточный (последовательный) режим.
        /// </summary>
        public int MaxDegreeOfParallelism { get; set; } = 0;

        /// <summary>
        /// Минимальное число потоков в схеме, начиная с которого включается распараллеливание векторно-матричных циклов и конвейера расчета.
        /// </summary>
        public int ParallelFlowThreshold { get; set; } = 64;

        /// <summary>
        /// Включает параллельное выполнение независимых этапов расчета глобального теста и решения задачи квадратичного программирования.
        /// </summary>
        public bool EnableParallelSolvePipeline { get; set; } = true;

        /// <summary>
        /// Порог модуля невязки узла, выше которого узел считается сильно разбалансированным при автоматическом выборе стратегии.
        /// </summary>
        public double SevereNodeResidualThreshold { get; set; } = 1.0;

        /// <summary>
        /// Стратегия локализации множественных грубых ошибок по умолчанию:
        /// "TreeSearch", "OriginalTree", "Iterative" или "SinglePass".
        /// </summary>
        public string MultiErrorStrategy { get; set; } = "TreeSearch";

        /// <summary>
        /// Коэффициент ветвления дерева поиска грубых ошибок (число лучших кандидатов на каждом узле дерева).
        /// </summary>
        public int TreeBranchingFactor { get; set; } = 3;

        /// <summary>
        /// Максимальная глубина дерева поиска грубых ошибок (максимальный размер проверяемой комбинации ошибок).
        /// </summary>
        public int TreeMaxDepth { get; set; } = 4;

        /// <summary>
        /// Максимальное число оцениваемых узлов дерева ошибок за один расчет.
        /// </summary>
        public int TreeMaxEvaluatedNodes { get; set; } = 64;

        /// <summary>
        /// Фактическое число рабочих потоков с учетом настроек и числа логических ядер процессора.
        /// </summary>
        public int EffectiveMaxDegreeOfParallelism =>
            MaxDegreeOfParallelism <= 0 ? Environment.ProcessorCount : MaxDegreeOfParallelism;
    }
}
