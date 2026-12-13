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
            InjectSensorError(request.Flows.Single(flow => flow.Id == "X5"), 5.0);
            return request;
        }

        public static BalanceRequest Test1WithMultipleGrossMeasurementErrors()
        {
            var request = Test1Request();
            InjectSensorError(request.Flows.Single(flow => flow.Id == "X4"), 3.0);
            InjectSensorError(request.Flows.Single(flow => flow.Id == "X5"), 5.0);
            return request;
        }

        public static BalanceRequest Test1WithStrictMetrologicalBounds(bool withGrossError = false)
        {
            var request = Test1Request();
            if (withGrossError)
            {
                InjectSensorError(request.Flows.Single(flow => flow.Id == "X5"), 5.0);
            }

            ApplyStrictMetrologicalBounds(request.Flows);
            return request;
        }

        public static BalanceRequest TestWithCompensatingBridgeError()
        {
            var request = new BalanceRequest
            {
                Flows =
                [
                    Flow("X1", "Input", "N1", 10.000, 0.800),
                    Flow("X2", "N1", "N2", 7.000, 0.150),
                    Flow("X3", "N1", "Out1", 3.000, 0.100),
                    Flow("X4", "N2", "N3", 5.000, 0.050),
                    Flow("X5", "N2", "Out2", 2.000, 0.050),
                    Flow("X6", "N3", "N4", 3.500, 0.150),
                    Flow("X7", "N3", "Out3", 1.500, 0.050),
                    Flow("X8", "N4", "Out4", 2.000, 0.800),
                    Flow("X9", "N4", "Out5", 1.500, 0.100)
                ],
                BalanceNodes = ["N1", "N2", "N3", "N4"]
            };

            InjectSensorError(request.Flows.Single(flow => flow.Id == "X2"), 5.0);
            InjectSensorError(request.Flows.Single(flow => flow.Id == "X6"), 5.0);
            return request;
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

        public static void InjectSensorError(FlowDto flow, double shift)
        {
            var oldValue = flow.Value;
            var newValue = Math.Round(oldValue + shift, 4);
            var scale = Math.Abs(oldValue) > 1e-12
                ? Math.Abs(newValue) / Math.Abs(oldValue)
                : 1.0;

            var newTolerance = Math.Round(Math.Max(1e-4, flow.Tolerance * scale), 4);
            var scaledMin = Math.Round(Math.Max(0.0, flow.Min * scale), 4);
            var scaledMax = Math.Round(Math.Max(scaledMin, flow.Max * scale), 4);

            flow.Value = newValue;
            flow.Tolerance = newTolerance;
            flow.Min = Math.Min(scaledMin, Math.Max(0.0, Math.Round(newValue - newTolerance, 4)));
            flow.Max = Math.Max(scaledMax, Math.Round(newValue + newTolerance, 4));
        }

        public static void ApplyStrictMetrologicalBounds(IEnumerable<FlowDto> flows)
        {
            foreach (var flow in flows)
            {
                flow.Min = Math.Round(Math.Max(0.0, flow.Value - flow.Tolerance), 4);
                flow.Max = Math.Round(flow.Value + flow.Tolerance, 4);
            }
        }

        private static FlowDto Flow(
            string id,
            string from,
            string to,
            double value,
            double tolerance,
            double? min = null,
            double? max = null)
        {
            return new FlowDto
            {
                Id = id,
                From = from,
                To = to,
                Value = value,
                Tolerance = tolerance,
                Min = min ?? Math.Round(Math.Max(0.0, value * 0.1), 4),
                Max = max ?? Math.Round(Math.Max(value * 2.0, value + 5.0 * tolerance), 4),
                Active = true
            };
        }
    }
}
