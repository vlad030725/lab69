namespace DataService.Contracts
{
    public class CreatePeriodRequestDto
    {
        public int PlantModelId { get; set; }
        public string Name { get; set; } = "";
        public DateTimeOffset StartedAt { get; set; }
        public DateTimeOffset FinishedAt { get; set; }
        public List<FlowDto> Flows { get; set; } = new();
    }
}
