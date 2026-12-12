using WebAPI.Models;

namespace TestProject
{
    public static class TestData
    {
        public static BalanceRequest Test1Request()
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

        public static BalanceRequest Test1WithGrossMeasurementError()
        {
            var request = Test1Request();
            request.Flows.Single(flow => flow.Id == "X2").Value += 5.0;
            return request;
        }

        public static BalanceRequest Test1WithMultipleGrossMeasurementErrors()
        {
            var request = Test1Request();
            request.Flows.Single(flow => flow.Id == "X2").Value += 5.0;
            request.Flows.Single(flow => flow.Id == "X4").Value += 3.0;
            return request;
        }

        /// <summary>
        /// Сценарий с 4 узлами (N1 -> N2 -> N3 -> N4), демонстрирующий преимущество обхода дерева над жадным алгоритмом:
        /// Истинные грубые ошибки внесены в 2 потока: X2 (N1 -> N2, +5.0) и X6 (N3 -> N4, +5.0), создавая невязки во всех 4 узлах:
        /// r(N1) = -5, r(N2) = +5, r(N3) = -5, r(N4) = +5.
        /// Из-за меньшего допуска связующего потока X4 (N2 -> N3) на первом шаге он получает максимальный DetectionScore,
        /// поэтому жадный алгоритм исключает сначала X4 и вынужден исключить 3 потока (X4, X2, X6),
        /// тогда как обход дерева (TreeSearch) проверяет ветвь второго кандидата и находит точное решение из 2 потоков (X2, X6).
        /// </summary>
        public static BalanceRequest TestWithCompensatingBridgeError()
        {
            return new BalanceRequest
            {
                Flows =
                [
                    Flow("X1", "Input", "N1", 10.000, 0.800),
                    Flow("X2", "N1", "N2", 7.000 + 5.0, 0.150),
                    Flow("X3", "N1", "Out1", 3.000, 0.100),
                    Flow("X4", "N2", "N3", 5.000, 0.050),
                    Flow("X5", "N2", "Out2", 2.000, 0.050),
                    Flow("X6", "N3", "N4", 3.500 + 5.0, 0.150),
                    Flow("X7", "N3", "Out3", 1.500, 0.050),
                    Flow("X8", "N4", "Out4", 2.000, 0.800),
                    Flow("X9", "N4", "Out5", 1.500, 0.100)
                ],
                BalanceNodes = ["N1", "N2", "N3", "N4"]
            };
        }

        public static BalanceRequest Test2Request()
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
                Active = true
            };
        }
    }
}
