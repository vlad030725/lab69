namespace DataService.Entities
{
    public class PlantNode
    {
        public int Id { get; set; }
        public int PlantModelId { get; set; }
        public PlantModel? PlantModel { get; set; }
        public string Code { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public double X { get; set; }
        public double Y { get; set; }
        public bool IsBalanceNode { get; set; }
    }
}
