namespace WebAPI.Models
{
    public class BalanceResponse
    {
        public List<FlowDto> BalancedFlows { get; set; } = new();
        public string Status { get; set; } = "";
        public GlobalTestResult? GlobalTest { get; set; }
        public GrossErrorDetectionResult? GrossErrorDetection { get; set; }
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

    public class GrossErrorDetectionResult
    {
        public bool Performed { get; set; }
        public bool HasSuspectedError { get; set; }
        public string? SuspectedFlowId { get; set; }
        public List<string> SuspectedFlowIds { get; set; } = new();
        public double OriginalGlobalTest { get; set; }
        public double BestGlobalTestAfterExclusion { get; set; }
        public string StrategyName { get; set; } = "";
        public int EvaluatedTreeNodes { get; set; } = 1;
        public int MaxDepthReached { get; set; }
        public List<GrossErrorCandidate> Candidates { get; set; } = new();
    }

    public class GrossErrorCandidate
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
