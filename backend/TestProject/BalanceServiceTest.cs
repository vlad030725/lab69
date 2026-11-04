using Microsoft.Extensions.Logging.Abstractions;
using WebAPI.Models;
using WebAPI.Services;
using WebAPI.Services.Decorators;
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
            Assert.Equal("X2", response.GrossErrorDetection.SuspectedFlowId);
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
            Assert.Contains("X2", response.GrossErrorDetection.SuspectedFlowIds);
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
            Assert.IsType<IterativeGrossErrorDetectionStrategy>(service.SelectGrossErrorStrategy(multiErrorTest));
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
