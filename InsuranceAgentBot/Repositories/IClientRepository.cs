using System.Threading.Tasks;
using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Repositories; // Namespace remains the same, but file moves

public interface IClientRepository
{
    Task<Client?> FindClientAsync(string query, long agentChatId);
    Task<IEnumerable<Client>> GetAllClientsAsync(long agentChatId);
    Task<IEnumerable<Client>> GetAllClientsAsync();
}