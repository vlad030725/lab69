namespace DataService.Contracts
{
    public record PlantSummaryDto(int Id, string Name);

    public record PlantDto(
        int Id,
        string Name,
        IReadOnlyList<PlantNodeDto> Nodes,
        IReadOnlyList<PlantFlowDto> Flows,
        IReadOnlyList<string> BalanceNodes);

    public record PlantNodeDto(
        string Code,
        string DisplayName,
        double X,
        double Y,
        bool IsBalanceNode);

    public record PlantFlowDto(
        string Code,
        string From,
        string To,
        double Tolerance,
        double Min,
        double Max,
        bool ActiveByDefault,
        bool IsMeasuredByDefault);
}
