namespace WebAPI.Models
{
    public class BalanceRequest
    {
        public List<FlowDto> Flows { get; set; } = new();
        public List<string> BalanceNodes { get; set; } = new();
    }
}
