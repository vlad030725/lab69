namespace WebAPI.Models
{
    public class BalanceResponse
    {
        public List<FlowDto> BalancedFlows { get; set; } = new();
        public string Status { get; set; } = "";
    }
}
