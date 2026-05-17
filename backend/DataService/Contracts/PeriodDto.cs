namespace DataService.Contracts
{
    public record PeriodDto(
        int Id,
        string Name,
        DateTimeOffset StartedAt,
        DateTimeOffset FinishedAt);
}
