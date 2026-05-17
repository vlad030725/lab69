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
        public GrossErrorDetectionResultDto? GrossErrorDetection { get; set; }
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

    public class GrossErrorDetectionResultDto
    {
        public bool Performed { get; set; }
        public bool HasSuspectedError { get; set; }
        public string? SuspectedFlowId { get; set; }
        public List<string> SuspectedFlowIds { get; set; } = new();
        public double OriginalGlobalTest { get; set; }
        public double BestGlobalTestAfterExclusion { get; set; }
        public List<GrossErrorCandidateDto> Candidates { get; set; } = new();
    }

    public class GrossErrorCandidateDto
    {
        public string FlowId { get; set; } = "";
        public double Value { get; set; }
        public double BalancedValue { get; set; }
        public double Adjustment { get; set; }
        public double StandardDeviation { get; set; }
        public double NormalizedAdjustment { get; set; }
        public double DetectionScore { get; set; }
        public double GlobalTestAfterExclusion { get; set; }
        public double Improvement { get; set; }
        public bool IsSuspected { get; set; }
    }
}
