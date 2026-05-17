namespace DataService.Entities
{
    public class SensorPeriod
    {
        public int Id { get; set; }
        public int PlantModelId { get; set; }
        public PlantModel? PlantModel { get; set; }
        public string Name { get; set; } = "";
        public DateTimeOffset StartedAt { get; set; }
        public DateTimeOffset FinishedAt { get; set; }
        public List<SensorReading> Readings { get; set; } = new();
    }
}
