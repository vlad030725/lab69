using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WebAPI.DependencyInjection;
using WebAPI.Models;
using WebAPI.Services;

namespace ProfileRunner;

internal class Program
{
    private static void Main(string[] args)
    {
        var logicalCores = Environment.ProcessorCount;

        var originalTreeScenario = LargePlantGenerator.Generate(
            nodeCount: 160,
            flowCount: 640,
            grossErrorCount: 3,
            grossErrorMagnitude: 45.0,
            seed: 42);

        RunComparison(
            title: "160 узлов / 640 потоков, 3 ошибки",
            request: originalTreeScenario.Request,
            strategyName: "OriginalTree",
            branchingFactor: 3,
            maxDepth: 4,
            maxEvaluatedNodes: 32,
            iterations: 2,
            parallelCores: logicalCores);

        //var optimizedTreeScenario = LargePlantGenerator.Generate(
        //    nodeCount: 500,
        //    flowCount: 2000,
        //    grossErrorCount: 4,
        //    grossErrorMagnitude: 45.0,
        //    seed: 100);

        //RunComparison(
        //    title: "После оптимизации 500 узлов / 2000 потоков, 4 ошибки",
        //    request: optimizedTreeScenario.Request,
        //    strategyName: "TreeSearch",
        //    branchingFactor: 3,
        //    maxDepth: 5,
        //    maxEvaluatedNodes: 64,
        //    iterations: 3,
        //    parallelCores: logicalCores);
    }

    private static void RunComparison(
        string title,
        BalanceRequest request,
        string strategyName,
        int branchingFactor,
        int maxDepth,
        int maxEvaluatedNodes,
        int iterations,
        int parallelCores)
    {
        Console.WriteLine($"\n{title}");

        using var sequentialProvider = BuildProvider(
            maxDegreeOfParallelism: 1,
            enableParallelPipeline: false,
            strategyName: strategyName,
            branchingFactor: branchingFactor,
            maxDepth: maxDepth,
            maxEvaluatedNodes: maxEvaluatedNodes);

        using var parallelProvider = BuildProvider(
            maxDegreeOfParallelism: parallelCores,
            enableParallelPipeline: true,
            strategyName: strategyName,
            branchingFactor: branchingFactor,
            maxDepth: maxDepth,
            maxEvaluatedNodes: maxEvaluatedNodes);

        // Прогрев JIT
        SolveOnce(sequentialProvider, request);
        SolveOnce(parallelProvider, request);

        // Замер последовательного режима (1 поток)
        var swSeq = Stopwatch.StartNew();
        BalanceResponse seqResult = null!;
        for (var i = 0; i < iterations; i++)
        {
            seqResult = SolveOnce(sequentialProvider, request);
        }

        swSeq.Stop();

        // Замер параллельного режима (все ядра CPU)
        var swPar = Stopwatch.StartNew();
        BalanceResponse parResult = null!;
        for (var i = 0; i < iterations; i++)
        {
            parResult = SolveOnce(parallelProvider, request);
        }

        swPar.Stop();

        var seqAvgMs = swSeq.Elapsed.TotalMilliseconds / iterations;
        var parAvgMs = swPar.Elapsed.TotalMilliseconds / iterations;
        var speedup = parAvgMs > 0 ? seqAvgMs / parAvgMs : 1.0;

        Console.WriteLine($"   [1 поток]    Среднее время: {seqAvgMs,8:F1} мс | Узлов дерева: {seqResult.GrossErrorDetection?.EvaluatedTreeNodes} | Потоки: [{string.Join(", ", seqResult.GrossErrorDetection?.SuspectedFlowIds ?? [])}]");
        Console.WriteLine($"   [{parallelCores,2} потоков] Среднее время: {parAvgMs,8:F1} мс | Узлов дерева: {parResult.GrossErrorDetection?.EvaluatedTreeNodes} | Потоки: [{string.Join(", ", parResult.GrossErrorDetection?.SuspectedFlowIds ?? [])}]");
        Console.WriteLine($"   Ускорение (Speedup S_p): {speedup:F2}x");
    }

    private static ServiceProvider BuildProvider(
        int maxDegreeOfParallelism,
        bool enableParallelPipeline,
        string strategyName,
        int branchingFactor,
        int maxDepth,
        int maxEvaluatedNodes)
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.None));
        services.AddBalanceSolvingServices(configureOptions: options =>
        {
            options.MaxDegreeOfParallelism = maxDegreeOfParallelism;
            options.EnableParallelSolvePipeline = enableParallelPipeline;
            options.MultiErrorStrategy = strategyName;
            options.TreeBranchingFactor = branchingFactor;
            options.TreeMaxDepth = maxDepth;
            options.TreeMaxEvaluatedNodes = maxEvaluatedNodes;
        });

        return services.BuildServiceProvider();
    }

    private static BalanceResponse SolveOnce(ServiceProvider provider, BalanceRequest request)
    {
        using var scope = provider.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IBalanceService>();
        return service.Solve(request);
    }
}
