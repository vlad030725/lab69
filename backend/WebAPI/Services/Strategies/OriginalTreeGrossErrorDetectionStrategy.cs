using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WebAPI.Configuration;
using WebAPI.Models;

namespace WebAPI.Services.Strategies
{
    /// <summary>
    /// Построение дерева грубых ошибок в первоначальном (базовом) варианте с использованием параллелизма:
    /// на каждом узле дерева оценка исключения кандидатов выполняется прямым пересчетом глобального теста
    /// (без аппроксимации ранга 1 Шермана — Моррисона), при этом независимые ветви и кандидаты на каждом уровне
    /// дерева распределяются по потокам процессора (<see cref="Parallel.For(int,int,ParallelOptions,Action{int})"/>).
    /// </summary>
    public class OriginalTreeGrossErrorDetectionStrategy : IGrossErrorDetectionStrategy
    {
        public int BranchingFactor { get; }
        public int MaxDepth { get; }
        public int MaxEvaluatedNodes { get; }
        public int MaxDegreeOfParallelism { get; }

        public OriginalTreeGrossErrorDetectionStrategy()
            : this(3, 4, 64, 0)
        {
        }

        [ActivatorUtilitiesConstructor]
        public OriginalTreeGrossErrorDetectionStrategy(IOptions<BalanceSolverOptions> options)
            : this(
                options?.Value.TreeBranchingFactor ?? 3,
                options?.Value.TreeMaxDepth ?? 4,
                options?.Value.TreeMaxEvaluatedNodes ?? 64,
                options?.Value.MaxDegreeOfParallelism ?? 0)
        {
        }

        public OriginalTreeGrossErrorDetectionStrategy(
            int branchingFactor,
            int maxDepth = 4,
            int maxEvaluatedNodes = 64,
            int maxDegreeOfParallelism = 0)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(branchingFactor, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(maxDepth, 1);
            ArgumentOutOfRangeException.ThrowIfLessThan(maxEvaluatedNodes, 1);

            BranchingFactor = branchingFactor;
            MaxDepth = maxDepth;
            MaxEvaluatedNodes = maxEvaluatedNodes;
            MaxDegreeOfParallelism = maxDegreeOfParallelism;
        }

        public GrossErrorDetectionResult Detect(
            IReadOnlyList<FlowDto> flows,
            IReadOnlyList<FlowDto> balancedFlows,
            IReadOnlyList<string> balanceNodes,
            GlobalTestResult globalTest)
        {
            var result = new GrossErrorDetectionResult
            {
                Performed = true,
                StrategyName = nameof(OriginalTreeGrossErrorDetectionStrategy),
                EvaluatedTreeNodes = 1,
                MaxDepthReached = 0,
                OriginalGlobalTest = globalTest.Normalized,
                BestGlobalTestAfterExclusion = globalTest.Normalized
            };

            if (globalTest.Passed)
            {
                return result;
            }

            var effectiveDop = BalanceMath.ResolveMaxDegreeOfParallelism(MaxDegreeOfParallelism);

            // Первоначальный вариант оценки кандидатов в корне дерева (параллельный пересчет глобального теста по потокам)
            result.Candidates = BalanceMath.EvaluateCandidatesOriginal(
                flows,
                balancedFlows,
                balanceNodes,
                globalTest,
                effectiveDop);

            var topCandidate = result.Candidates.FirstOrDefault();
            if (topCandidate is null || topCandidate.DetectionScore <= 0.0)
            {
                return result;
            }

            result.HasSuspectedError = true;

            var maxMeasuredFlows = flows.Count(flow => flow.Active && flow.IsMeasured);
            var effectiveMaxDepth = Math.Min(MaxDepth, maxMeasuredFlows);

            var rootState = new OriginalTreeNode(
                ExcludedFlowIds: [],
                GlobalTest: globalTest,
                PrecomputedCandidates: result.Candidates);

            var currentLevel = new List<OriginalTreeNode> { rootState };
            var visitedCombinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            OriginalTreeNode? bestPassingNode = null;
            OriginalTreeNode bestOverallNode = rootState;

            var evaluatedNodes = 1;
            var maxDepthReached = 0;

            for (var depth = 0; depth < effectiveMaxDepth && currentLevel.Count > 0 && evaluatedNodes < MaxEvaluatedNodes; depth++)
            {
                var nodeCandidates = new List<GrossErrorCandidate>[currentLevel.Count];
                var innerDop = Math.Max(1, effectiveDop / Math.Max(1, currentLevel.Count));

                // Параллельное построение списков кандидатов для узлов текущего уровня дерева
                if (effectiveDop > 1 && currentLevel.Count > 1)
                {
                    var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = effectiveDop };
                    Parallel.For(0, currentLevel.Count, parallelOptions, idx =>
                    {
                        var node = currentLevel[idx];
                        if (node.PrecomputedCandidates is not null)
                        {
                            nodeCandidates[idx] = node.PrecomputedCandidates;
                            return;
                        }

                        var workingFlows = TreeSearchGrossErrorDetectionStrategy.CloneWithExcludedFlows(flows, node.ExcludedFlowIds);
                        nodeCandidates[idx] = BalanceMath.EvaluateCandidatesOriginal(
                            workingFlows,
                            null,
                            balanceNodes,
                            node.GlobalTest,
                            innerDop);
                    });
                }
                else
                {
                    for (var idx = 0; idx < currentLevel.Count; idx++)
                    {
                        var node = currentLevel[idx];
                        if (node.PrecomputedCandidates is not null)
                        {
                            nodeCandidates[idx] = node.PrecomputedCandidates;
                            continue;
                        }

                        var workingFlows = TreeSearchGrossErrorDetectionStrategy.CloneWithExcludedFlows(flows, node.ExcludedFlowIds);
                        nodeCandidates[idx] = BalanceMath.EvaluateCandidatesOriginal(
                            workingFlows,
                            null,
                            balanceNodes,
                            node.GlobalTest,
                            effectiveDop);
                    }
                }

                // Формирование уникальных дочерних ветвей текущего уровня дерева
                var pendingExcludedSets = new List<List<string>>();
                for (var idx = 0; idx < currentLevel.Count && evaluatedNodes < MaxEvaluatedNodes; idx++)
                {
                    var parent = currentLevel[idx];
                    var branches = nodeCandidates[idx]
                        .Where(candidate =>
                            candidate.DetectionScore > 0.0 &&
                            candidate.Improvement > 0.0 &&
                            !parent.ExcludedFlowIds.Contains(candidate.FlowId, StringComparer.OrdinalIgnoreCase))
                        .Take(BranchingFactor);

                    foreach (var candidate in branches)
                    {
                        if (evaluatedNodes >= MaxEvaluatedNodes)
                        {
                            break;
                        }

                        var nextExcluded = new List<string>(parent.ExcludedFlowIds.Count + 1);
                        nextExcluded.AddRange(parent.ExcludedFlowIds);
                        nextExcluded.Add(candidate.FlowId);

                        var canonicalKey = TreeSearchGrossErrorDetectionStrategy.BuildCanonicalKey(nextExcluded);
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

                // Параллельная проверка глобального теста для дочерних ветвей уровня
                var evaluatedChildren = new OriginalTreeNode[pendingExcludedSets.Count];
                if (effectiveDop > 1 && pendingExcludedSets.Count > 1)
                {
                    var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = effectiveDop };
                    Parallel.For(0, pendingExcludedSets.Count, parallelOptions, childIdx =>
                    {
                        var excluded = pendingExcludedSets[childIdx];
                        var childFlows = TreeSearchGrossErrorDetectionStrategy.CloneWithExcludedFlows(flows, excluded);
                        var childTest = BalanceMath.CalculateGlobalTest(childFlows, balanceNodes);
                        evaluatedChildren[childIdx] = new OriginalTreeNode(excluded, childTest, PrecomputedCandidates: null);
                    });
                }
                else
                {
                    for (var childIdx = 0; childIdx < pendingExcludedSets.Count; childIdx++)
                    {
                        var excluded = pendingExcludedSets[childIdx];
                        var childFlows = TreeSearchGrossErrorDetectionStrategy.CloneWithExcludedFlows(flows, excluded);
                        var childTest = BalanceMath.CalculateGlobalTest(childFlows, balanceNodes);
                        evaluatedChildren[childIdx] = new OriginalTreeNode(excluded, childTest, PrecomputedCandidates: null);
                    }
                }

                var nextLevel = new List<OriginalTreeNode>(evaluatedChildren.Length);
                for (var childIdx = 0; childIdx < evaluatedChildren.Length; childIdx++)
                {
                    var child = evaluatedChildren[childIdx];
                    if (child.GlobalTest.Normalized < bestOverallNode.GlobalTest.Normalized)
                    {
                        bestOverallNode = child;
                    }

                    if (child.GlobalTest.Passed)
                    {
                        if (bestPassingNode is null ||
                            (child.ExcludedFlowIds.Count == bestPassingNode.ExcludedFlowIds.Count &&
                             child.GlobalTest.Normalized < bestPassingNode.GlobalTest.Normalized))
                        {
                            bestPassingNode = child;
                        }
                    }
                    else if (child.ExcludedFlowIds.Count < effectiveMaxDepth)
                    {
                        nextLevel.Add(child);
                    }
                }

                if (bestPassingNode is not null)
                {
                    break;
                }

                currentLevel = nextLevel;
            }

            var chosen = bestPassingNode ?? bestOverallNode;
            if (chosen.ExcludedFlowIds.Count > 0)
            {
                result.SuspectedFlowIds = chosen.ExcludedFlowIds;
                result.SuspectedFlowId = chosen.ExcludedFlowIds[0];
                result.BestGlobalTestAfterExclusion = chosen.GlobalTest.Normalized;
            }
            else
            {
                result.SuspectedFlowIds = [topCandidate.FlowId];
                result.SuspectedFlowId = topCandidate.FlowId;
                result.BestGlobalTestAfterExclusion = topCandidate.GlobalTestAfterExclusion;
                maxDepthReached = Math.Max(maxDepthReached, 1);
            }

            result.EvaluatedTreeNodes = evaluatedNodes;
            result.MaxDepthReached = maxDepthReached;

            var suspectedSet = new HashSet<string>(result.SuspectedFlowIds, StringComparer.OrdinalIgnoreCase);
            foreach (var candidate in result.Candidates)
            {
                candidate.IsSuspected = suspectedSet.Contains(candidate.FlowId);
            }

            return result;
        }

        private sealed record OriginalTreeNode(
            List<string> ExcludedFlowIds,
            GlobalTestResult GlobalTest,
            List<GrossErrorCandidate>? PrecomputedCandidates);
    }
}
