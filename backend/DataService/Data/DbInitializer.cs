using DataService.Entities;
using Microsoft.EntityFrameworkCore;

namespace DataService.Data
{
    public static class DbInitializer
    {
        public static async Task InitializeAsync(PlantDbContext db)
        {
            await db.Database.EnsureCreatedAsync();

            await EnsurePlantAsync(
                db,
                "Test 1",
                [
                    Flow("X1", "Input", "N1", 0.200, 0, 10000),
                    Flow("X2", "N1", "Output1", 0.121, 0, 10000),
                    Flow("X3", "N1", "N2", 0.683, 0, 10000),
                    Flow("X4", "N2", "Output2", 0.040, 0, 10000),
                    Flow("X5", "N2", "N3", 0.102, 0, 10000),
                    Flow("X6", "N3", "Output3", 0.081, 0, 10000),
                    Flow("X7", "N3", "Output4", 0.020, 0, 10000)
                ],
                new Dictionary<string, double>
                {
                    ["X1"] = 10.005,
                    ["X2"] = 3.033,
                    ["X3"] = 6.831,
                    ["X4"] = 1.985,
                    ["X5"] = 5.093,
                    ["X6"] = 4.057,
                    ["X7"] = 0.991
                });

            await EnsurePlantAsync(
                db,
                "Test 2",
                [
                    Flow("X1", "Input", "N1", 0.200, 0, 10000),
                    Flow("X2", "N1", "Output1", 0.121, 0, 10000),
                    Flow("X3", "N1", "N2", 0.683, 0, 10000),
                    Flow("X4", "N2", "Output2", 0.040, 0, 10000),
                    Flow("X5", "N2", "N3", 0.102, 0, 10000),
                    Flow("X6", "N3", "Output3", 0.081, 0, 10000),
                    Flow("X7", "N3", "Output4", 0.020, 0, 10000),
                    Flow("X8", "N1", "Output5", 0.667, 0, 10000)
                ],
                new Dictionary<string, double>
                {
                    ["X1"] = 10.005,
                    ["X2"] = 3.033,
                    ["X3"] = 6.831,
                    ["X4"] = 1.985,
                    ["X5"] = 5.093,
                    ["X6"] = 4.057,
                    ["X7"] = 0.991,
                    ["X8"] = 6.666
                });
        }

        private static async Task EnsurePlantAsync(
            PlantDbContext db,
            string name,
            List<FlowDefinition> flows,
            IReadOnlyDictionary<string, double> values)
        {
            var existing = await db.PlantModels
                .Include(plant => plant.Nodes)
                .Include(plant => plant.Flows)
                .Include(plant => plant.Periods)
                .ThenInclude(period => period.Readings)
                .FirstOrDefaultAsync(plant => plant.Name == name);

            if (existing is not null
                && existing.Nodes.Count > 0
                && PlantMatches(existing, flows)
                && existing.Periods.Count > 0)
            {
                return;
            }

            if (existing is not null)
            {
                db.PlantModels.Remove(existing);
                await db.SaveChangesAsync();
            }

            var plant = new PlantModel
            {
                Name = name,
                Nodes = BuildNodes(flows),
                Flows = flows
            };

            plant.Periods.Add(Period("Исходные данные", plant, values));
            db.PlantModels.Add(plant);
            await db.SaveChangesAsync();
        }

        private static List<PlantNode> BuildNodes(IEnumerable<FlowDefinition> flows)
        {
            var codes = flows
                .SelectMany(flow => new[] { flow.FromNodeCode, flow.ToNodeCode })
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return codes.Select((code, index) => new PlantNode
            {
                Code = code,
                DisplayName = code.StartsWith("Output", StringComparison.OrdinalIgnoreCase)
                    ? code.Replace("Output", "Output ")
                    : code,
                X = NodeX(code, index),
                Y = NodeY(code, index),
                IsBalanceNode = code.StartsWith("N", StringComparison.OrdinalIgnoreCase)
            }).ToList();
        }

        private static bool PlantMatches(PlantModel existing, IEnumerable<FlowDefinition> expectedFlows)
        {
            var existingFlows = existing.Flows
                .OrderBy(flow => flow.Code)
                .Select(flow => $"{flow.Code}:{flow.FromNodeCode}>{flow.ToNodeCode}")
                .ToList();
            var expected = expectedFlows
                .OrderBy(flow => flow.Code)
                .Select(flow => $"{flow.Code}:{flow.FromNodeCode}>{flow.ToNodeCode}")
                .ToList();

            return existingFlows.SequenceEqual(expected, StringComparer.OrdinalIgnoreCase);
        }

        private static double NodeX(string code, int index)
        {
            return code switch
            {
                "Input" => 60,
                "N1" => 230,
                "N2" => 430,
                "N3" => 630,
                "Output1" => 230,
                "Output2" => 430,
                "Output3" => 630,
                "Output4" => 790,
                "Output5" => 230,
                _ => 80 + index * 90
            };
        }

        private static double NodeY(string code, int index)
        {
            return code switch
            {
                "Input" => 170,
                "N1" => 170,
                "N2" => 170,
                "N3" => 170,
                "Output1" => 60,
                "Output2" => 60,
                "Output3" => 60,
                "Output4" => 170,
                "Output5" => 285,
                _ => code.StartsWith("N", StringComparison.OrdinalIgnoreCase) ? 170 : 70 + index % 3 * 95
            };
        }

        private static FlowDefinition Flow(string code, string from, string to, double tolerance, double min, double max)
        {
            return new FlowDefinition
            {
                Code = code,
                FromNodeCode = from,
                ToNodeCode = to,
                Tolerance = tolerance,
                Min = min,
                Max = max,
                ActiveByDefault = true,
                IsMeasuredByDefault = true
            };
        }

        private static SensorPeriod Period(string name, PlantModel plant, IReadOnlyDictionary<string, double> values)
        {
            var now = DateTimeOffset.UtcNow;
            var period = new SensorPeriod
            {
                Name = name,
                StartedAt = now,
                FinishedAt = now,
                PlantModel = plant
            };

            foreach (var flow in plant.Flows.Where(flow => values.ContainsKey(flow.Code)))
            {
                period.Readings.Add(new SensorReading
                {
                    FlowDefinition = flow,
                    Value = values[flow.Code],
                    Tolerance = flow.Tolerance,
                    Active = flow.ActiveByDefault,
                    IsMeasured = flow.IsMeasuredByDefault
                });
            }

            return period;
        }
    }
}
