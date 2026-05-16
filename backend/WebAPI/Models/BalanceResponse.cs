namespace WebAPI.Models
{
    public class BalanceResponse
    {
        public List<FlowDto> BalancedFlows { get; set; } = new();
        public string Status { get; set; } = "";
        public GlobalTestResult? GlobalTest { get; set; }
    }

    public class GlobalTestResult
    {
        public double Original { get; set; }
        public double Limit { get; set; }
        public double Normalized { get; set; }
        public int DegreeOfFreedom { get; set; }
        public double Alpha { get; set; }
        public bool Passed { get; set; }
        public List<double> Residuals { get; set; } = new();
    }
}
