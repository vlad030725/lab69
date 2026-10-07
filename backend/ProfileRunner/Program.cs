using System.Diagnostics;
using WebAPI.Models;
using WebAPI.Services;

namespace ProfileRunner;

internal class Program
{
    private static void Main(string[] args)
    {
        var service = new BalanceService();
        var request = CreateSampleRequest();
        const int iterations = 30000;

        var stopwatch = Stopwatch.StartNew();

        for (int i = 0; i < iterations; i++)
        {
            var response = service.Solve(request);
        }

        stopwatch.Stop();

        Console.WriteLine($"Всего расчетов: {iterations}");
        Console.WriteLine($"Общее время: {stopwatch.ElapsedMilliseconds} мс");
    }

    private static BalanceRequest CreateSampleRequest()
    {
        return new BalanceRequest
        {
            Flows =
            [
                new FlowDto { Id = "X1", From = "Input", To = "N1", Value = 10.005, Tolerance = 0.200, Min = 0, Max = 10000, Active = true },
                new FlowDto { Id = "X2", From = "N1", To = "Output1", Value = 3.033, Tolerance = 0.121, Min = 0, Max = 10000, Active = true },
                new FlowDto { Id = "X3", From = "N1", To = "N2", Value = 6.831, Tolerance = 0.683, Min = 0, Max = 10000, Active = true },
                new FlowDto { Id = "X4", From = "N2", To = "Output2", Value = 1.985, Tolerance = 0.040, Min = 0, Max = 10000, Active = true },
                new FlowDto { Id = "X5", From = "N2", To = "N3", Value = 5.093, Tolerance = 0.102, Min = 0, Max = 10000, Active = true },
                new FlowDto { Id = "X6", From = "N3", To = "Output3", Value = 4.057, Tolerance = 0.081, Min = 0, Max = 10000, Active = true },
                new FlowDto { Id = "X7", From = "N3", To = "Output4", Value = 0.991, Tolerance = 0.020, Min = 0, Max = 10000, Active = true }
            ],
            BalanceNodes = ["N1", "N2", "N3"]
        };
    }
}
