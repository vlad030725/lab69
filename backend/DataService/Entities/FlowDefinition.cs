namespace DataService.Entities
{
    public class FlowDefinition
    {
        public int Id { get; set; }
        public int PlantModelId { get; set; }
        public PlantModel? PlantModel { get; set; }
        public string Code { get; set; } = "";
        public string FromNodeCode { get; set; } = "";
        public string ToNodeCode { get; set; } = "";
        public double Tolerance { get; set; }
        public double Min { get; set; }
        public double Max { get; set; } = 10000;
        public bool ActiveByDefault { get; set; } = true;
        public bool IsMeasuredByDefault { get; set; } = true;
        public List<SensorReading> Readings { get; set; } = new();
    }
}
