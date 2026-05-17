namespace DataService.Entities
{
    public class PlantModel
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public List<PlantNode> Nodes { get; set; } = new();
        public List<FlowDefinition> Flows { get; set; } = new();
        public List<SensorPeriod> Periods { get; set; } = new();
    }
}
