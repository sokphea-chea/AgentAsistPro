using InsuranceAgentBot.Models;
using System.Threading.Tasks;

namespace InsuranceAgentBot.Repositories;

public interface IAgentRepository
{
    Task<Agent> CreateAsync(Agent agent);
    Task<Agent?> GetByIdAsync(string id);
    Task<IEnumerable<Agent>> GetAllAsync();
    Task<Agent> UpdateAsync(Agent agent);
    Task DeleteAsync(string id);
    Task<IEnumerable<Agent>> GetActiveAgentsAsync();
    Task<IEnumerable<Agent>> GetByDepartmentAsync(string department);
    Task<IEnumerable<Agent>> GetBySpecializationAsync(string specialization);
    Task<Agent?> GetByEmailAsync(string email);
    Task<IEnumerable<Agent>> SearchAsync(string searchTerm);
    Task<Agent?> FindAgentByChatIdAsync(long chatId);
    Task AddAgentAsync(Agent agent);
    Task<Agent[]> GetAllAgentsAsync();
    Task UpdateAgentAsync(Agent agent);
    Task<bool> DeleteAgentAsync(long chatId);
}