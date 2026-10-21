using System.Diagnostics;
using WebAPI.Models;
using WebAPI.Services;

namespace ProfileRunner;

internal class Program
{
    private static void Main(string[] args)
    {
        Console.WriteLine("================================================================================");
        Console.WriteLine("  Комплексный профиль производительности BalanceService (Visual Studio 2022)");
        Console.WriteLine("================================================================================");

        var service = new BalanceService();

        var normalRequest = CreateSampleRequest();
        var singleErrorRequest = CreateSampleRequestWithGrossError();
        var multipleErrorsRequest = CreateSampleRequestWithMultipleGrossErrors();
        var test2Request = CreateTest2Request();

        // 1. Прогрев JIT компилятора (Tier 1) для всех сценариев
        Console.WriteLine("\n[1/5] Прогрев JIT (по 30 итераций на каждый сценарий)...");
        for (int i = 0; i < 30; i++)
        {
            service.Solve(normalRequest);
            service.Solve(singleErrorRequest);
            service.Solve(multipleErrorsRequest);
            service.Solve(test2Request);
        }

        var totalStopwatch = Stopwatch.StartNew();

        // 2. Сценарий 1: Базовое сведение баланса (10 000 итераций)
        const int normalIterations = 10000;
        Console.WriteLine($"\n[2/5] Сценарий 1: Базовое сведение баланса ({normalIterations} итераций)...");
        var sw1 = Stopwatch.StartNew();
        for (int i = 0; i < normalIterations; i++)
        {
            service.Solve(normalRequest);
        }
        sw1.Stop();
        Console.WriteLine($"   Выполнено за {sw1.ElapsedMilliseconds} мс ({sw1.Elapsed.TotalMilliseconds / normalIterations:F3} мс/расчет)");

        // 3. Сценарий 2: Одиночная грубая ошибка измерения (Gross Error Detection) (5 000 итераций)
        const int singleErrorIterations = 5000;
        Console.WriteLine($"\n[3/5] Сценарий 2: Поиск одиночной грубой ошибки GED ({singleErrorIterations} итераций)...");
        var sw2 = Stopwatch.StartNew();
        for (int i = 0; i < singleErrorIterations; i++)
        {
            service.Solve(singleErrorRequest);
        }
        sw2.Stop();
        Console.WriteLine($"   Выполнено за {sw2.ElapsedMilliseconds} мс ({sw2.Elapsed.TotalMilliseconds / singleErrorIterations:F3} мс/расчет)");

        // 4. Сценарий 3: Множественные грубые ошибки измерений (Multiple Gross Errors) (3 000 итераций)
        const int multiErrorIterations = 3000;
        Console.WriteLine($"\n[4/5] Сценарий 3: Локализация нескольких грубых ошибок ({multiErrorIterations} итераций)...");
        var sw3 = Stopwatch.StartNew();
        for (int i = 0; i < multiErrorIterations; i++)
        {
            service.Solve(multipleErrorsRequest);
        }
        sw3.Stop();
        Console.WriteLine($"   Выполнено за {sw3.ElapsedMilliseconds} мс ({sw3.Elapsed.TotalMilliseconds / multiErrorIterations:F3} мс/расчет)");

        // 5. Сценарий 4: Модель завода Test 2 (8 потоков) (5 000 итераций)
        const int test2Iterations = 5000;
        Console.WriteLine($"\n[5/5] Сценарий 4: Топология Test 2 ({test2Iterations} итераций)...");
        var sw4 = Stopwatch.StartNew();
        for (int i = 0; i < test2Iterations; i++)
        {
            service.Solve(test2Request);
        }
        sw4.Stop();
        Console.WriteLine($"   Выполнено за {sw4.ElapsedMilliseconds} мс ({sw4.Elapsed.TotalMilliseconds / test2Iterations:F3} мс/расчет)");

        totalStopwatch.Stop();

        int totalIterations = normalIterations + singleErrorIterations + multiErrorIterations + test2Iterations;
        Console.WriteLine("\n================================================================================");
        Console.WriteLine($"Все сценарии завершены успешно!");
        Console.WriteLine($"Суммарное количество расчетов: {totalIterations}");
        Console.WriteLine($"Общее время работы: {totalStopwatch.ElapsedMilliseconds} мс");
        Console.WriteLine("================================================================================");
    }

    private static BalanceRequest CreateSampleRequest()
    {
        return new BalanceRequest
        {
            Flows =
            [
                Flow("X1", "Input", "N1", 10.005, 0.200),
                Flow("X2", "N1", "Output1", 3.033, 0.121),
                Flow("X3", "N1", "N2", 6.831, 0.683),
                Flow("X4", "N2", "Output2", 1.985, 0.040),
                Flow("X5", "N2", "N3", 5.093, 0.102),
                Flow("X6", "N3", "Output3", 4.057, 0.081),
                Flow("X7", "N3", "Output4", 0.991, 0.020)
            ],
            BalanceNodes = ["N1", "N2", "N3"]
        };
    }

    private static BalanceRequest CreateSampleRequestWithGrossError()
    {
        var request = CreateSampleRequest();
        // Вносим грубую ошибку измерения в поток X2 (+5.0 к показаниям)
        request.Flows.Single(flow => flow.Id == "X2").Value += 5.0;
        return request;
    }

    private static BalanceRequest CreateSampleRequestWithMultipleGrossErrors()
    {
        var request = CreateSampleRequest();
        // Вносим грубые ошибки в потоки X2 (+5.0) и X4 (+3.0)
        request.Flows.Single(flow => flow.Id == "X2").Value += 5.0;
        request.Flows.Single(flow => flow.Id == "X4").Value += 3.0;
        return request;
    }

    private static BalanceRequest CreateTest2Request()
    {
        return new BalanceRequest
        {
            Flows =
            [
                Flow("X1", "Input", "N1", 10.005, 0.200),
                Flow("X2", "N1", "Output1", 3.033, 0.121),
                Flow("X3", "N1", "N2", 6.831, 0.683),
                Flow("X4", "N2", "Output2", 1.985, 0.040),
                Flow("X5", "N2", "N3", 5.093, 0.102),
                Flow("X6", "N3", "Output3", 4.057, 0.081),
                Flow("X7", "N3", "Output4", 0.991, 0.020),
                Flow("X8", "N1", "Output5", 6.666, 0.667)
            ],
            BalanceNodes = ["N1", "N2", "N3"]
        };
    }

    private static FlowDto Flow(string id, string from, string to, double value, double tolerance)
    {
        return new FlowDto
        {
            Id = id,
            From = from,
            To = to,
            Value = value,
            Tolerance = tolerance,
            Min = 0,
            Max = 10000,
            Active = true,
            IsMeasured = true
        };
    }
}
