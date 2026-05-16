namespace WebAPI.Models
{
    public class FlowDto
    {
        public string Id { get; set; } = "";
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public double Value { get; set; }
        public double Tolerance { get; set; }
        public double Min { get; set; } = 0;
        public double Max { get; set; } = 10000;

        public bool Active { get; set; } = true;
        public bool IsMeasured { get; set; } = true;
    }
}
