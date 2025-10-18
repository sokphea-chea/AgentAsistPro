using System.Collections.Generic;
using System.Threading.Tasks;
using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Repositories;

public interface IClaimRepository
{
    Task<Claim?> FindClaimAsync(string query);
    Task<IEnumerable<Claim>> GetClaimsAsync(long agentChatId);
    Task<IEnumerable<Claim>> GetAllClaimsAsync();
    Task<IEnumerable<Claim>> GetAllClaimsAsync(long agentChatId);
    Task AddClaimAsync(Claim claim);
    Task UpdateClaimAsync(Claim claim);
}
