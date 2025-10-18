using System.Collections.Generic;
using System.Threading.Tasks;
using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Repositories;

public interface ILeadRepository
{
    // Basic CRUD operations
    Task AddLeadAsync(Lead lead);
    Task<Lead?> GetLeadAsync(int id);
    Task<IEnumerable<Lead>> GetAllLeadsAsync(long agentChatId);
    Task<Lead[]> GetLeadsByAgentAsync(long agentChatId);
    Task UpdateLeadAsync(Lead lead);
    Task DeleteLeadAsync(int id);
    
    // Status and priority management
    Task UpdateLeadStatusAsync(int id, LeadStatus status);
    Task UpdateLeadPriorityAsync(int id, LeadPriority priority);
    Task AddInteractionAsync(int leadId, LeadInteraction interaction);
    
    // Search and filtering
    Task<IEnumerable<Lead>> SearchLeadsAsync(long agentChatId, string searchTerm);
    Task<IEnumerable<Lead>> GetLeadsByStatusAsync(long agentChatId, LeadStatus status);
    Task<IEnumerable<Lead>> GetLeadsByPriorityAsync(long agentChatId, LeadPriority priority);
    Task<IEnumerable<Lead>> GetLeadsBySourceAsync(long agentChatId, LeadSource source);
    Task<IEnumerable<Lead>> GetLeadsRequiringFollowUpAsync(long agentChatId, DateTime beforeDate);
    
    // Analytics and reporting
    Task<int> GetLeadCountByStatusAsync(long agentChatId, LeadStatus status);
    Task<int> GetTotalLeadsCountAsync(long agentChatId);
    Task<decimal> GetConversionRateAsync(long agentChatId);
    Task<IEnumerable<Lead>> GetRecentLeadsAsync(long agentChatId, int days = 30);
    Task<IEnumerable<Lead>> GetHotLeadsAsync(long agentChatId);
    
    // Pagination support
    Task<(IEnumerable<Lead> leads, int totalCount)> GetLeadsPaginatedAsync(long agentChatId, int page, int pageSize);
    Task<(IEnumerable<Lead> leads, int totalCount)> GetLeadsByStatusPaginatedAsync(long agentChatId, LeadStatus status, int page, int pageSize);
}
