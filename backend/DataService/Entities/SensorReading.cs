namespace DataService.Entities
{
    public class SensorReading
    {
        public int Id { get; set; }
        public int SensorPeriodId { get; set; }
        public SensorPeriod? SensorPeriod { get; set; }
        public int FlowDefinitionId { get; set; }
        public FlowDefinition? FlowDefinition { get; set; }
        public double Value { get; set; }
        public double Tolerance { get; set; }
        public bool Active { get; set; } = true;
        public bool IsMeasured { get; set; } = true;
    }
}
