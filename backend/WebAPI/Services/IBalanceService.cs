using WebAPI.Models;

namespace WebAPI.Services
{
    public interface IBalanceService
    {
        BalanceResponse Solve(BalanceRequest request);
    }
}
