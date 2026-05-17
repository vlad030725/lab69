namespace DataService.Contracts
{
    public class BalanceRequestDto
    {
        public List<FlowDto> Flows { get; set; } = new();
        public List<string> BalanceNodes { get; set; } = new();
    }

    public class BalanceResponseDto
    {
        public List<FlowDto> BalancedFlows { get; set; } = new();
        public string Status { get; set; } = "";
        public GlobalTestResultDto? GlobalTest { get; set; }
    }

    public class FlowDto
    {
        public string Id { get; set; } = "";
        public string From { get; set; } = "";
        public string To { get; set; } = "";
        public double Value { get; set; }
        public double Tolerance { get; set; }
        public double Min { get; set; }
        public double Max { get; set; } = 10000;
        public bool Active { get; set; } = true;
        public bool IsMeasured { get; set; } = true;
    }

    public class GlobalTestResultDto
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
