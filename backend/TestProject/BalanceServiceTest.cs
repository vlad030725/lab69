using MathNet.Numerics.LinearAlgebra;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WebAPI.Configuration;
using WebAPI.DependencyInjection;
using WebAPI.Models;
using WebAPI.Services;
using WebAPI.Services.Decorators;
using WebAPI.Services.Factories;
using WebAPI.Services.Strategies;

namespace TestProject
{
    public class BalanceServiceTest
    {
        [Fact]
        public void Solve_Test1_ReturnsBalancedFlows()
        {
            var service = new BalanceService();
            var response = service.Solve(TestData.Test1Request());

            Assert.Equal(7, response.BalancedFlows.Count);
            Assert.All(response.BalancedFlows, flow =>
            {
                Assert.InRange(flow.Value, flow.Min, flow.Max);
            });

            Assert.Equal(10.055612, GetValue(response, "X1"), 6);
            Assert.Equal(3.014475, GetValue(response, "X2"), 6);
            Assert.Equal(7.041138, GetValue(response, "X3"), 6);
            Assert.Equal(1.982255, GetValue(response, "X4"), 6);
            Assert.Equal(5.058883, GetValue(response, "X5"), 6);
            Assert.Equal(4.067258, GetValue(response, "X6"), 6);
            Assert.Equal(0.991625, GetValue(response, "X7"), 6);

            Assert.Equal(0, Balance(response, "N1"), 6);
            Assert.Equal(0, Balance(response, "N2"), 6);
            Assert.Equal(0, Balance(response, "N3"), 6);

            Assert.NotNull(response.GlobalTest);
            Assert.Equal(3, response.GlobalTest.DegreeOfFreedom);
            Assert.True(response.GlobalTest.Passed);
            Assert.Equal(1.212958, response.GlobalTest.Original, 6);
            Assert.Equal(7.814728, response.GlobalTest.Limit, 6);
            Assert.Equal(0.155214, response.GlobalTest.Normalized, 6);
        }

        [Fact]
        public void Solve_GrossMeasurementError_ReturnsSuspiciousFlow()
        {
            var service = new BalanceService();
            var response = service.Solve(TestData.Test1WithGrossMeasurementError());

            Assert.NotNull(response.GlobalTest);
            Assert.False(response.GlobalTest.Passed);

            Assert.NotNull(response.GrossErrorDetection);
            Assert.True(response.GrossErrorDetection.Performed);
            Assert.True(response.GrossErrorDetection.HasSuspectedError);
            Assert.Equal("X5", response.GrossErrorDetection.SuspectedFlowId);
            Assert.NotEmpty(response.GrossErrorDetection.Candidates);
            Assert.True(response.GrossErrorDetection.BestGlobalTestAfterExclusion < response.GrossErrorDetection.OriginalGlobalTest);
        }

        [Fact]
        public void Solve_MultipleGrossMeasurementErrors_ReturnsMultipleSuspiciousFlows()
        {
            var service = new BalanceService();
            var response = service.Solve(TestData.Test1WithMultipleGrossMeasurementErrors());

            Assert.NotNull(response.GlobalTest);
            Assert.False(response.GlobalTest.Passed);

            Assert.NotNull(response.GrossErrorDetection);
            Assert.True(response.GrossErrorDetection.HasSuspectedError);
            Assert.True(response.GrossErrorDetection.SuspectedFlowIds.Count >= 2);
            Assert.Contains("X5", response.GrossErrorDetection.SuspectedFlowIds);
            Assert.Contains("X4", response.GrossErrorDetection.SuspectedFlowIds);
        }

        [Fact]
        public void Profile_Solve_LoadScenario()
        {
            var service = new BalanceService();
            var request = TestData.Test1Request();

            for (var i = 0; i < 2000; i++)
            {
                var response = service.Solve(request);
                Assert.Equal("Оптимальное решение найдено", response.Status);
            }
        }

        [Fact]
        public void Solve_NullRequest_ThrowsArgumentNullException()
        {
            var service = new BalanceService();
            Assert.Throws<ArgumentNullException>(() => service.Solve(null!));
        }

        [Fact]
        public void Solve_EmptyFlows_ReturnsInsufficientData()
        {
            var service = new BalanceService();
            var request = new BalanceRequest
            {
                Flows = [],
                BalanceNodes = ["N1"]
            };

            var response = service.Solve(request);
            Assert.Equal("Недостаточно данных для расчета", response.Status);
        }

        [Fact]
        public void Solve_EmptyNodes_ReturnsInsufficientData()
        {
            var service = new BalanceService();
            var request = new BalanceRequest
            {
                Flows = [new FlowDto { Id = "X1", From = "A", To = "B", Value = 10, Active = true }],
                BalanceNodes = []
            };

            var response = service.Solve(request);
            Assert.Equal("Недостаточно данных для расчета", response.Status);
        }

        [Fact]
        public void BalanceController_Solve_WithLogging_ReturnsOk()
        {
            var loggerService = Microsoft.Extensions.Logging.Abstractions.NullLogger<BalanceService>.Instance;
            var loggerController = Microsoft.Extensions.Logging.Abstractions.NullLogger<WebAPI.Controllers.BalanceController>.Instance;

            var service = new BalanceService(loggerService);
            var controller = new WebAPI.Controllers.BalanceController(service, loggerController);

            var actionResult = controller.Solve(TestData.Test1Request());
            var okResult = Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(actionResult.Result);
            var balanceResponse = Assert.IsType<BalanceResponse>(okResult.Value);

            Assert.Equal("Оптимальное решение найдено", balanceResponse.Status);
        }

        [Fact]
        public void Solve_WithSinglePassStrategy_ReturnsOnlyTopSuspectedFlow()
        {
            var service = new BalanceService(
                logger: null,
                qpSolver: new GoldfarbIdnaniSolverStrategy(),
                grossErrorDetector: new SinglePassGrossErrorDetectionStrategy());

            var response = service.Solve(TestData.Test1WithMultipleGrossMeasurementErrors());

            Assert.NotNull(response.GrossErrorDetection);
            Assert.True(response.GrossErrorDetection.HasSuspectedError);
            Assert.Single(response.GrossErrorDetection.SuspectedFlowIds);
            Assert.Equal(response.GrossErrorDetection.SuspectedFlowId, response.GrossErrorDetection.SuspectedFlowIds[0]);
        }

        [Fact]
        public void SelectGrossErrorStrategy_AutomaticallySwitchesStrategyBasedOnResiduals()
        {
            var service = new BalanceService();

            var singleErrorTest = new GlobalTestResult { Passed = false, Residuals = [-4.85, -0.24, 0.04] };
            var multiErrorTest = new GlobalTestResult { Passed = false, Residuals = [-4.85, -3.24, 0.04] };

            Assert.IsType<SinglePassGrossErrorDetectionStrategy>(service.SelectGrossErrorStrategy(singleErrorTest));
            Assert.IsType<TreeSearchGrossErrorDetectionStrategy>(service.SelectGrossErrorStrategy(multiErrorTest));
        }

        [Fact]
        public void Solve_WithTreeSearchStrategy_FindsMultipleGrossErrors()
        {
            var service = new BalanceService(
                logger: null,
                qpSolver: new GoldfarbIdnaniSolverStrategy(),
                grossErrorDetector: new TreeSearchGrossErrorDetectionStrategy(branchingFactor: 3, maxDepth: 4));

            var response = service.Solve(TestData.Test1WithMultipleGrossMeasurementErrors());

            Assert.NotNull(response.GrossErrorDetection);
            Assert.True(response.GrossErrorDetection.HasSuspectedError);
            Assert.Equal(nameof(TreeSearchGrossErrorDetectionStrategy), response.GrossErrorDetection.StrategyName);
            Assert.Equal(2, response.GrossErrorDetection.SuspectedFlowIds.Count);
            Assert.Contains("X5", response.GrossErrorDetection.SuspectedFlowIds);
            Assert.Contains("X4", response.GrossErrorDetection.SuspectedFlowIds);
            Assert.True(response.GrossErrorDetection.BestGlobalTestAfterExclusion <= 1.0);
            Assert.True(response.GrossErrorDetection.EvaluatedTreeNodes >= 2);
        }

        [Fact]
        public void Compare_TreeSearch_Vs_Iterative_OnCompensatingBridgeError()
        {
            var request = TestData.TestWithCompensatingBridgeError();

            var iterativeService = new BalanceService(
                logger: null,
                qpSolver: new GoldfarbIdnaniSolverStrategy(),
                grossErrorDetector: new IterativeGrossErrorDetectionStrategy());

            var treeService = new BalanceService(
                logger: null,
                qpSolver: new GoldfarbIdnaniSolverStrategy(),
                grossErrorDetector: new TreeSearchGrossErrorDetectionStrategy(branchingFactor: 3, maxDepth: 4));

            var iterativeResponse = iterativeService.Solve(request);
            var treeResponse = treeService.Solve(request);

            Assert.NotNull(iterativeResponse.GrossErrorDetection);
            Assert.NotNull(treeResponse.GrossErrorDetection);

            // Жадный алгоритм на 1-м шаге ошибочно выбирает связующий поток X4 и вынужден исключить 3 потока (X4, X2, X6),
            // тогда как обход дерева проверяет альтернативные ветви и находит истинную пару ошибок {X2, X6} всего из 2 потоков!
            Assert.Equal(3, iterativeResponse.GrossErrorDetection.SuspectedFlowIds.Count);
            Assert.Contains("X4", iterativeResponse.GrossErrorDetection.SuspectedFlowIds);

            Assert.Equal(2, treeResponse.GrossErrorDetection.SuspectedFlowIds.Count);
            Assert.Contains("X2", treeResponse.GrossErrorDetection.SuspectedFlowIds);
            Assert.Contains("X6", treeResponse.GrossErrorDetection.SuspectedFlowIds);
            Assert.DoesNotContain("X4", treeResponse.GrossErrorDetection.SuspectedFlowIds);
            Assert.True(treeResponse.GrossErrorDetection.BestGlobalTestAfterExclusion <= 1.0);
        }

        [Fact]
        public void Solve_LargeGeneratedModel_2000Flows_500Nodes_DetectsSingleGrossError()
        {
            var scenario = LargePlantGenerator.Generate(
                nodeCount: 500,
                flowCount: 2000,
                grossErrorCount: 1,
                grossErrorMagnitude: 40.0,
                seed: 42);

            var service = new BalanceService();
            var response = service.Solve(scenario.Request);

            Assert.Equal("Оптимальное решение найдено", response.Status);
            Assert.Equal(2000, response.BalancedFlows.Count);
            Assert.NotNull(response.GlobalTest);
            Assert.Equal(500, response.GlobalTest.DegreeOfFreedom);
            Assert.False(response.GlobalTest.Passed);

            Assert.NotNull(response.GrossErrorDetection);
            Assert.True(response.GrossErrorDetection.HasSuspectedError);
            Assert.Equal(scenario.InjectedErrorFlowIds[0], response.GrossErrorDetection.SuspectedFlowId);
            Assert.True(response.GrossErrorDetection.BestGlobalTestAfterExclusion <= 1.0);
        }

        [Fact]
        public void Solve_LargeGeneratedModel_2000Flows_500Nodes_DetectsMultipleGrossErrors_WithTreeSearchAndIterative()
        {
            var scenario = LargePlantGenerator.Generate(
                nodeCount: 500,
                flowCount: 2000,
                grossErrorCount: 2,
                grossErrorMagnitude: 45.0,
                seed: 100);

            var iterativeService = new BalanceService(
                logger: null,
                qpSolver: new GoldfarbIdnaniSolverStrategy(),
                grossErrorDetector: new IterativeGrossErrorDetectionStrategy());

            var treeService = new BalanceService(
                logger: null,
                qpSolver: new GoldfarbIdnaniSolverStrategy(),
                grossErrorDetector: new TreeSearchGrossErrorDetectionStrategy(branchingFactor: 2, maxDepth: 3));

            var iterativeResponse = iterativeService.Solve(scenario.Request);
            var treeResponse = treeService.Solve(scenario.Request);

            Assert.NotNull(iterativeResponse.GrossErrorDetection);
            Assert.NotNull(treeResponse.GrossErrorDetection);

            foreach (var expectedFlowId in scenario.InjectedErrorFlowIds)
            {
                Assert.Contains(expectedFlowId, iterativeResponse.GrossErrorDetection.SuspectedFlowIds);
                Assert.Contains(expectedFlowId, treeResponse.GrossErrorDetection.SuspectedFlowIds);
            }

            Assert.True(iterativeResponse.GrossErrorDetection.BestGlobalTestAfterExclusion <= 1.0);
            Assert.True(treeResponse.GrossErrorDetection.BestGlobalTestAfterExclusion <= 1.0);
        }

        [Fact]
        public void LoggingDecorator_DelegatesToInnerServiceAndReturnsResult()
        {
            var innerSpy = new CountingBalanceService(new BalanceService());

            IBalanceService decorated = new LoggingBalanceServiceDecorator(
                innerSpy,
                NullLogger<LoggingBalanceServiceDecorator>.Instance);

            var response = decorated.Solve(TestData.Test1Request());

            Assert.Equal("Оптимальное решение найдено", response.Status);
            Assert.Equal(1, innerSpy.CallCount);
        }

        [Fact]
        public void OriginalTreeStrategy_ParallelAndSequential_ReturnIdenticalResultsAndFindBridgeErrors()
        {
            var bridgeRequest = TestData.TestWithCompensatingBridgeError();
            var seqBridgeService = new BalanceService(
                grossErrorDetector: new OriginalTreeGrossErrorDetectionStrategy(
                    branchingFactor: 3,
                    maxDepth: 4,
                    maxEvaluatedNodes: 32,
                    maxDegreeOfParallelism: 1));
            var parBridgeService = new BalanceService(
                grossErrorDetector: new OriginalTreeGrossErrorDetectionStrategy(
                    branchingFactor: 3,
                    maxDepth: 4,
                    maxEvaluatedNodes: 32,
                    maxDegreeOfParallelism: 8));

            var seqBridge = seqBridgeService.Solve(bridgeRequest);
            var parBridge = parBridgeService.Solve(bridgeRequest);

            Assert.NotNull(seqBridge.GrossErrorDetection);
            Assert.NotNull(parBridge.GrossErrorDetection);
            Assert.Equal(nameof(OriginalTreeGrossErrorDetectionStrategy), parBridge.GrossErrorDetection.StrategyName);
            Assert.Equal(["X2", "X6"], parBridge.GrossErrorDetection.SuspectedFlowIds.OrderBy(id => id).ToArray());
            Assert.Equal(seqBridge.GrossErrorDetection.SuspectedFlowIds, parBridge.GrossErrorDetection.SuspectedFlowIds);
            Assert.Equal(seqBridge.GrossErrorDetection.EvaluatedTreeNodes, parBridge.GrossErrorDetection.EvaluatedTreeNodes);
            Assert.Equal(seqBridge.GrossErrorDetection.BestGlobalTestAfterExclusion, parBridge.GrossErrorDetection.BestGlobalTestAfterExclusion, 10);

            var plantScenario = LargePlantGenerator.Generate(
                nodeCount: 80,
                flowCount: 320,
                grossErrorCount: 2,
                grossErrorMagnitude: 40.0,
                seed: 77);

            var seqPlant = seqBridgeService.Solve(plantScenario.Request);
            var parPlant = parBridgeService.Solve(plantScenario.Request);

            Assert.NotNull(seqPlant.GrossErrorDetection);
            Assert.NotNull(parPlant.GrossErrorDetection);
            Assert.Equal(seqPlant.GrossErrorDetection.SuspectedFlowIds, parPlant.GrossErrorDetection.SuspectedFlowIds);
            Assert.Equal(seqPlant.GrossErrorDetection.EvaluatedTreeNodes, parPlant.GrossErrorDetection.EvaluatedTreeNodes);
            Assert.Equal(seqPlant.GrossErrorDetection.MaxDepthReached, parPlant.GrossErrorDetection.MaxDepthReached);
            Assert.Equal(seqPlant.GrossErrorDetection.BestGlobalTestAfterExclusion, parPlant.GrossErrorDetection.BestGlobalTestAfterExclusion, 10);

            foreach (var injectedId in plantScenario.InjectedErrorFlowIds)
            {
                Assert.Contains(injectedId, parPlant.GrossErrorDetection.SuspectedFlowIds);
            }
        }

        [Fact]
        public void TreeSearchStrategy_ParallelAndSequential_ReturnIdenticalResultsOnLargePlant()
        {
            var scenario = LargePlantGenerator.Generate(
                nodeCount: 500,
                flowCount: 2000,
                grossErrorCount: 3,
                grossErrorMagnitude: 45.0,
                seed: 123);

            var sequentialService = new BalanceService(
                options: new BalanceSolverOptions
                {
                    MaxDegreeOfParallelism = 1,
                    EnableParallelSolvePipeline = false
                },
                grossErrorDetector: new TreeSearchGrossErrorDetectionStrategy(
                    branchingFactor: 3,
                    maxDepth: 4,
                    maxEvaluatedNodes: 64,
                    maxDegreeOfParallelism: 1));

            var parallelService = new BalanceService(
                options: new BalanceSolverOptions
                {
                    MaxDegreeOfParallelism = 8,
                    EnableParallelSolvePipeline = true
                },
                grossErrorDetector: new TreeSearchGrossErrorDetectionStrategy(
                    branchingFactor: 3,
                    maxDepth: 4,
                    maxEvaluatedNodes: 64,
                    maxDegreeOfParallelism: 8));

            var seqResponse = sequentialService.Solve(scenario.Request);
            var parResponse = parallelService.Solve(scenario.Request);

            Assert.Equal("Оптимальное решение найдено", seqResponse.Status);
            Assert.Equal("Оптимальное решение найдено", parResponse.Status);
            Assert.NotNull(seqResponse.GrossErrorDetection);
            Assert.NotNull(parResponse.GrossErrorDetection);

            Assert.Equal(seqResponse.GrossErrorDetection.SuspectedFlowIds, parResponse.GrossErrorDetection.SuspectedFlowIds);
            Assert.Equal(seqResponse.GrossErrorDetection.EvaluatedTreeNodes, parResponse.GrossErrorDetection.EvaluatedTreeNodes);
            Assert.Equal(seqResponse.GrossErrorDetection.MaxDepthReached, parResponse.GrossErrorDetection.MaxDepthReached);
            Assert.Equal(
                seqResponse.GrossErrorDetection.BestGlobalTestAfterExclusion,
                parResponse.GrossErrorDetection.BestGlobalTestAfterExclusion,
                9);

            for (var i = 0; i < seqResponse.BalancedFlows.Count; i++)
            {
                Assert.Equal(seqResponse.BalancedFlows[i].Value, parResponse.BalancedFlows[i].Value, 9);
            }
        }

        [Fact]
        public void InvertSymmetricMatrix_ParallelMatchesSequential()
        {
            const int size = 120;
            var a = new double[size, size];
            for (var i = 0; i < size; i++)
            {
                a[i, i] = 10.0 + (i % 7);
                if (i + 1 < size)
                {
                    a[i, i + 1] = -1.5;
                    a[i + 1, i] = -1.5;
                }

                if (i + 5 < size)
                {
                    a[i, i + 5] = -0.75;
                    a[i + 5, i] = -0.75;
                }
            }

            var matrix = Matrix<double>.Build.DenseOfArray(a);
            var seqInverse = BalanceMath.InvertSymmetricMatrix(matrix, maxDegreeOfParallelism: 1);
            var parInverse = BalanceMath.InvertSymmetricMatrix(matrix, maxDegreeOfParallelism: 8);

            for (var r = 0; r < size; r++)
            {
                for (var c = 0; c < size; c++)
                {
                    Assert.Equal(seqInverse[r, c], parInverse[r, c], 11);
                }
            }
        }

        [Fact]
        public void DependencyInjection_AddBalanceSolvingServices_ResolvesDecoratorFactoryAndStrategies()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddBalanceSolvingServices(configureOptions: opts =>
            {
                opts.MaxDegreeOfParallelism = 4;
                opts.MultiErrorStrategy = "OriginalTree";
                opts.TreeBranchingFactor = 3;
                opts.TreeMaxDepth = 4;
            });

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();

            var balanceService = scope.ServiceProvider.GetRequiredService<IBalanceService>();
            Assert.IsType<LoggingBalanceServiceDecorator>(balanceService);

            var factory = scope.ServiceProvider.GetRequiredService<IGrossErrorStrategyFactory>();
            Assert.IsType<SinglePassGrossErrorDetectionStrategy>(factory.GetStrategy("SinglePass"));
            Assert.IsType<IterativeGrossErrorDetectionStrategy>(factory.GetStrategy("Iterative"));
            Assert.IsType<TreeSearchGrossErrorDetectionStrategy>(factory.GetStrategy("TreeSearch"));
            Assert.IsType<OriginalTreeGrossErrorDetectionStrategy>(factory.GetStrategy("OriginalTree"));

            var multiNodeResiduals = new GlobalTestResult { Passed = false, Residuals = [-4.5, 4.2, -3.1] };
            Assert.IsType<OriginalTreeGrossErrorDetectionStrategy>(factory.SelectStrategy(multiNodeResiduals));

            var allStrategies = scope.ServiceProvider.GetServices<IGrossErrorDetectionStrategy>().ToList();
            Assert.Equal(4, allStrategies.Count);

            var response = balanceService.Solve(TestData.TestWithCompensatingBridgeError());
            Assert.Equal("Оптимальное решение найдено", response.Status);
            Assert.NotNull(response.GrossErrorDetection);
            Assert.Equal(nameof(OriginalTreeGrossErrorDetectionStrategy), response.GrossErrorDetection.StrategyName);
            Assert.Equal(["X2", "X6"], response.GrossErrorDetection.SuspectedFlowIds.OrderBy(id => id).ToArray());
        }

        [Fact]
        public void BalanceService_ConcurrentMultiThreadedCalls_AreThreadSafe()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddBalanceSolvingServices(configureOptions: opts => opts.MaxDegreeOfParallelism = 4);

            using var provider = services.BuildServiceProvider();
            var results = new BalanceResponse[16];

            Parallel.For(0, results.Length, i =>
            {
                using var scope = provider.CreateScope();
                var solver = scope.ServiceProvider.GetRequiredService<IBalanceService>();
                results[i] = solver.Solve(TestData.TestWithCompensatingBridgeError());
            });

            Assert.All(results, res =>
            {
                Assert.Equal("Оптимальное решение найдено", res.Status);
                Assert.NotNull(res.GrossErrorDetection);
                Assert.Equal(["X2", "X6"], res.GrossErrorDetection.SuspectedFlowIds.OrderBy(id => id).ToArray());
            });
        }

        [Fact]
        public void InjectSensorError_ShiftsValueToleranceAndMetrologicalBounds()
        {
            var baseline = TestData.Test1Request().Flows.Single(flow => flow.Id == "X5");
            var shifted = TestData.Test1WithGrossMeasurementError().Flows.Single(flow => flow.Id == "X5");

            Assert.Equal(baseline.Value + 5.0, shifted.Value, 4);
            Assert.True(shifted.Tolerance > baseline.Tolerance);
            Assert.Equal(baseline.Tolerance / baseline.Value, shifted.Tolerance / shifted.Value, 3);
            Assert.True(shifted.Min > baseline.Min);
            Assert.True(shifted.Max > baseline.Max);
            Assert.InRange(shifted.Value - shifted.Tolerance, shifted.Min, shifted.Max);
            Assert.InRange(shifted.Value + shifted.Tolerance, shifted.Min, shifted.Max);

            var scenario = LargePlantGenerator.Generate(
                nodeCount: 40,
                flowCount: 160,
                grossErrorCount: 2,
                grossErrorMagnitude: 40.0,
                seed: 42);

            foreach (var flowId in scenario.InjectedErrorFlowIds)
            {
                var trueFlow = scenario.TrueBalancedFlows.Single(flow => flow.Id == flowId);
                var corruptedFlow = scenario.Request.Flows.Single(flow => flow.Id == flowId);

                Assert.Equal(trueFlow.Value + 40.0, corruptedFlow.Value, 4);
                Assert.True(corruptedFlow.Tolerance > trueFlow.Tolerance);
                Assert.Equal(trueFlow.Tolerance / trueFlow.Value, corruptedFlow.Tolerance / corruptedFlow.Value, 3);
                Assert.True(corruptedFlow.Min > trueFlow.Min);
                Assert.True(corruptedFlow.Max > trueFlow.Max);
                Assert.InRange(corruptedFlow.Value, corruptedFlow.Min, corruptedFlow.Max);
            }
        }

        [Fact]
        public void Solve_StrictMetrologicalBounds_NormalDataPasses_GrossErrorIsBlockedAndDetected()
        {
            var service = new BalanceService();

            var normalResponse = service.Solve(TestData.Test1WithStrictMetrologicalBounds(withGrossError: false));
            Assert.Equal("Оптимальное решение найдено", normalResponse.Status);
            Assert.NotNull(normalResponse.GlobalTest);
            Assert.True(normalResponse.GlobalTest.Passed);
            Assert.All(normalResponse.BalancedFlows, flow => Assert.InRange(flow.Value, flow.Min - 1e-6, flow.Max + 1e-6));

            var errorRequest = TestData.Test1WithStrictMetrologicalBounds(withGrossError: true);
            var errorResponse = service.Solve(errorRequest);

            Assert.Equal("Оптимальное решение не найдено", errorResponse.Status);
            Assert.NotNull(errorResponse.GlobalTest);
            Assert.False(errorResponse.GlobalTest.Passed);
            Assert.NotNull(errorResponse.GrossErrorDetection);
            Assert.True(errorResponse.GrossErrorDetection.HasSuspectedError);
            Assert.Equal("X5", errorResponse.GrossErrorDetection.SuspectedFlowId);
        }

        [Fact]
        public void Solve_ShiftedMetrologicalBoundsOnFaultySensor_ActivatesQpConstraintsAndDetectsError()
        {
            var request = TestData.Test1WithGrossMeasurementError();
            var x5 = request.Flows.Single(flow => flow.Id == "X5");
            x5.Min = Math.Round(x5.Value - x5.Tolerance, 4);
            x5.Max = Math.Round(x5.Value + x5.Tolerance, 4);

            var service = new BalanceService();
            var response = service.Solve(request);

            Assert.Equal("Оптимальное решение найдено", response.Status);
            Assert.All(response.BalancedFlows, flow => Assert.InRange(flow.Value, flow.Min - 1e-6, flow.Max + 1e-6));
            Assert.Equal(x5.Min, GetValue(response, "X5"), 4);
            Assert.Equal(0, Balance(response, "N1"), 6);
            Assert.Equal(0, Balance(response, "N2"), 6);
            Assert.Equal(0, Balance(response, "N3"), 6);

            Assert.NotNull(response.GlobalTest);
            Assert.False(response.GlobalTest.Passed);
            Assert.NotNull(response.GrossErrorDetection);
            Assert.True(response.GrossErrorDetection.HasSuspectedError);
            Assert.Equal("X5", response.GrossErrorDetection.SuspectedFlowId);
        }

        private sealed class CountingBalanceService(IBalanceService inner) : IBalanceService
        {
            public int CallCount { get; private set; }

            public BalanceResponse Solve(BalanceRequest request)
            {
                CallCount++;
                return inner.Solve(request);
            }
        }

        private static double GetValue(BalanceResponse response, string id)
        {
            return response.BalancedFlows.Single(flow => flow.Id == id).Value;
        }

        private static double Balance(BalanceResponse response, string node)
        {
            return response.BalancedFlows.Sum(flow =>
            {
                var coefficient = 0.0;

                if (flow.To == node)
                {
                    coefficient += 1.0;
                }

                if (flow.From == node)
                {
                    coefficient -= 1.0;
                }

                return coefficient * flow.Value;
            });
        }
    }
}
