using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WebAPI.Configuration;
using WebAPI.Models;

namespace WebAPI.Services.Strategies
{
    /// <summary>
    /// Стратегия поиска грубых ошибок с поуровневым параллельным обходом дерева кандидатов
    /// (метод ветвей и границ / level-synchronous parallel BFS).
    /// На каждом уровне дерева параллельно вычисляет оценки кандидатов и проверяет уникальные дочерние комбинации потоков,
    /// сохраняя детерминированный канонический порядок обхода и находя минимальное по мощности множество потоков,
    /// исключение которых приводит к прохождению глобального теста с наименьшей статистикой невязки.
    /// </summary>
    public class TreeSearchGrossErrorDetectionStrategy : SinglePassGrossErrorDetectionStrategy
    {
        public int BranchingFactor { get; }
        public int MaxDepth { get; }
        public int MaxEvaluatedNodes { get; }

        public TreeSearchGrossErrorDetectionStrategy()
            : this(3, 4, 64, 0, 64)
        {
        }

        [ActivatorUtilitiesConstructor]
        public TreeSearchGrossErrorDetectionStrategy(IOptions<BalanceSolverOptions> options)
            : this(
                options?.Value.TreeBranchingFactor ?? 3,
                options?.Value.TreeMaxDepth ?? 4,
                options?.Value.TreeMaxEvaluatedNodes ?? 64,
                options?.Value.MaxDegreeOfParallelism ?? 0,
                options?.Value.ParallelFlowThreshold ?? 64)
        {
        }

        public TreeSearchGrossErrorDetectionStrategy(
            int branchingFactor,
            int maxDepth = 4,
            int maxEvaluatedNodes = 64,
            int maxDegreeOfParallelism = 0,
            int parallelFlowThreshold = 64)
            : base(maxDegreeOfParallelism, parallelFlowThreshold)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(branchingFactor, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(maxDepth, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(maxEvaluatedNodes, 1);

            BranchingFactor = branchingFactor;
            MaxDepth = maxDepth;
            MaxEvaluatedNodes = maxEvaluatedNodes;
        }

        public override GrossErrorDetectionResult Detect(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<FlowDto> balancedFlows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult globalTest)
        {
            var result = base.Detect(flows, balancedFlows, balanceNodes, globalTest);
            result.StrategyName = nameof(TreeSearchGrossErrorDetectionStrategy);

            if (!result.HasSuspectedError || globalTest.Passed)
            {
                return result;
            }

            var searchOutcome = SearchTreeParallel(flows, balanceNodes, globalTest, result.Candidates);

            if (searchOutcome.SuspectedFlowIds.Count > 0)
            {
                result.SuspectedFlowIds = searchOutcome.SuspectedFlowIds;
                result.SuspectedFlowId = searchOutcome.SuspectedFlowIds[0];
                result.BestGlobalTestAfterExclusion = searchOutcome.BestNormalizedTest;
                result.EvaluatedTreeNodes = searchOutcome.EvaluatedNodes;
                result.MaxDepthReached = searchOutcome.MaxDepthReached;

                var suspectedSet = new HashSet<string>(searchOutcome.SuspectedFlowIds, StringComparer.OrdinalIgnoreCase);
                foreach (var candidate in result.Candidates)
                {
                    candidate.IsSuspected = suspectedSet.Contains(candidate.FlowId);
                }
            }

            return result;
        }

        private TreeSearchOutcome SearchTreeParallel(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult initialGlobalTest,
            List<GrossErrorCandidate> rootCandidates)
        {
            var maxMeasuredFlows = flows.Count(flow => flow.Active && flow.IsMeasured);
            var effectiveMaxDepth = Math.Min(MaxDepth, maxMeasuredFlows);
            var effectiveDop = BalanceMath.ResolveMaxDegreeOfParallelism(MaxDegreeOfParallelism);

            var rootNode = new TreeState(
                ExcludedFlowIds: [],
                GlobalTest: initialGlobalTest,
                PrecomputedCandidates: rootCandidates);

            var currentLevel = new List<TreeState> { rootNode };
            var visitedCombinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            TreeState? bestPassingNode = null;
            TreeState bestOverallNode = rootNode;

            var evaluatedNodes = 1;
            var maxDepthReached = 0;

            for (var depth = 0; depth < effectiveMaxDepth && currentLevel.Count > 0 && evaluatedNodes < MaxEvaluatedNodes; depth++)
            {
                // Этап 1: параллельная оценка ранжированных списков кандидатов для всех узлов текущего уровня дерева
                var resolvedCandidates = new List<GrossErrorCandidate>[currentLevel.Count];
                var innerDop = Math.Max(1, effectiveDop / Math.Max(1, currentLevel.Count));

                if (effectiveDop > 1 && currentLevel.Count > 1)
                {
                    var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = effectiveDop };
                    Parallel.For(0, currentLevel.Count, parallelOptions, idx =>
                    {
                        var state = currentLevel[idx];
                        resolvedCandidates[idx] = state.PrecomputedCandidates
                            ?? EvaluateCandidatesForExcludedSet(
                                flows,
                                balanceNodes,
                                state.ExcludedFlowIds,
                                state.GlobalTest,
                                innerDop);
                    });
                }
                else
                {
                    for (var idx = 0; idx < currentLevel.Count; idx++)
                    {
                        var state = currentLevel[idx];
                        resolvedCandidates[idx] = state.PrecomputedCandidates
                            ?? EvaluateCandidatesForExcludedSet(
                                flows,
                                balanceNodes,
                                state.ExcludedFlowIds,
                                state.GlobalTest,
                                effectiveDop);
                    }
                }

                // Детерминированное формирование уникальных ветвей текущего уровня с учетом лимита MaxEvaluatedNodes
                var pendingExcludedSets = new List<List<string>>();
                for (var idx = 0; idx < currentLevel.Count && evaluatedNodes < MaxEvaluatedNodes; idx++)
                {
                    var parent = currentLevel[idx];
                    var branchCandidates = resolvedCandidates[idx]
                        .Where(candidate =>
                            candidate.DetectionScore > 0.0 &&
                            candidate.Improvement > 0.0 &&
                            !parent.ExcludedFlowIds.Contains(candidate.FlowId, StringComparer.OrdinalIgnoreCase))
                        .Take(BranchingFactor);

                    foreach (var candidate in branchCandidates)
                    {
                        if (evaluatedNodes >= MaxEvaluatedNodes)
                        {
                            break;
                        }

                        var nextExcluded = new List<string>(parent.ExcludedFlowIds.Count + 1);
                        nextExcluded.AddRange(parent.ExcludedFlowIds);
                        nextExcluded.Add(candidate.FlowId);

                        var canonicalKey = BuildCanonicalKey(nextExcluded);
                        if (!visitedCombinations.Add(canonicalKey))
                        {
                            continue;
                        }

                        pendingExcludedSets.Add(nextExcluded);
                        evaluatedNodes++;
                        maxDepthReached = Math.Max(maxDepthReached, nextExcluded.Count);
                    }
                }

                if (pendingExcludedSets.Count == 0)
                {
                    break;
                }

                // Этап 2: параллельный расчет глобального теста для всех сгенерированных дочерних узлов уровня
                var evaluatedChildren = new TreeState[pendingExcludedSets.Count];
                if (effectiveDop > 1 && pendingExcludedSets.Count > 1)
                {
                    var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = effectiveDop };
                    Parallel.For(0, pendingExcludedSets.Count, parallelOptions, childIdx =>
                    {
                        var excluded = pendingExcludedSets[childIdx];
                        var childFlows = CloneWithExcludedFlows(flows, excluded);
                        var childTest = BalanceMath.CalculateGlobalTest(childFlows, balanceNodes);
                        evaluatedChildren[childIdx] = new TreeState(excluded, childTest, PrecomputedCandidates: null);
                    });
                }
                else
                {
                    for (var childIdx = 0; childIdx < pendingExcludedSets.Count; childIdx++)
                    {
                        var excluded = pendingExcludedSets[childIdx];
                        var childFlows = CloneWithExcludedFlows(flows, excluded);
                        var childTest = BalanceMath.CalculateGlobalTest(childFlows, balanceNodes);
                        evaluatedChildren[childIdx] = new TreeState(excluded, childTest, PrecomputedCandidates: null);
                    }
                }

                // Детерминированная редукция результатов уровня и отбор узлов следующего уровня
                var nextLevel = new List<TreeState>(evaluatedChildren.Length);
                for (var childIdx = 0; childIdx < evaluatedChildren.Length; childIdx++)
                {
                    var childState = evaluatedChildren[childIdx];
                    var childTest = childState.GlobalTest;

                    if (childTest.Normalized < bestOverallNode.GlobalTest.Normalized)
                    {
                        bestOverallNode = childState;
                    }

                    if (childTest.Passed)
                    {
                        if (bestPassingNode is null ||
                            (childState.ExcludedFlowIds.Count == bestPassingNode.ExcludedFlowIds.Count &&
                             childTest.Normalized < bestPassingNode.GlobalTest.Normalized))
                        {
                            bestPassingNode = childState;
                        }
                    }
                    else if (childState.ExcludedFlowIds.Count < effectiveMaxDepth)
                    {
                        nextLevel.Add(childState);
                    }
                }

                // Поскольку поиск ведется по уровням (в порядке неубывания мощности исключаемого множества),
                // при нахождении допустимого решения на текущей глубине более глубокие уровни заведомо не оптимальны.
                if (bestPassingNode is not null)
                {
                    break;
                }

                currentLevel = nextLevel;
            }

            var chosen = bestPassingNode ?? bestOverallNode;
            return new TreeSearchOutcome(
                chosen.ExcludedFlowIds,
                chosen.GlobalTest.Normalized,
                evaluatedNodes,
                maxDepthReached);
        }

        private List<GrossErrorCandidate> EvaluateCandidatesForExcludedSet(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<string> balanceNodes,
            IReadOnlyList<string> excludedFlowIds,
            GlobalTestResult currentGlobalTest,
            int maxDegreeOfParallelism)
        {
            var workingFlows = CloneWithExcludedFlows(flows, excludedFlowIds);
            return BalanceMath.EvaluateCandidates(
                workingFlows,
                null,
                balanceNodes,
                currentGlobalTest,
                maxDegreeOfParallelism,
                ParallelFlowThreshold);
        }

        internal static List<FlowDto> CloneWithExcludedFlows(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<string> excludedFlowIds)
        {
            var excludedSet = new HashSet<string>(excludedFlowIds, StringComparer.OrdinalIgnoreCase);
            var workingFlows = new List<FlowDto>(flows.Count);

            for (var i = 0; i < flows.Count; i++)
            {
                var clone = BalanceMath.CloneFlow(flows[i]);
                if (excludedSet.Contains(clone.Id))
                {
                    clone.IsMeasured = false;
                }

                workingFlows.Add(clone);
            }

            return workingFlows;
        }

        internal static string BuildCanonicalKey(IReadOnlyList<string> flowIds)
        {
            if (flowIds.Count == 1)
            {
                return flowIds[0].ToUpperInvariant();
            }

            return string.Join("|", flowIds.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).Select(id => id.ToUpperInvariant()));
        }

        private sealed record TreeState(
            List<string> ExcludedFlowIds,
            GlobalTestResult GlobalTest,
            List<GrossErrorCandidate>? PrecomputedCandidates);

        private sealed record TreeSearchOutcome(
            List<string> SuspectedFlowIds,
            double BestNormalizedTest,
            int EvaluatedNodes,
            int MaxDepthReached);
    }
}
