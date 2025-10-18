using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using InsuranceAgentBot.Models;
using System.Linq;

namespace InsuranceAgentBot.Repositories;

public class JsonLeadRepository : ILeadRepository
{
    private const string FilePath = "leads.json";
    private readonly List<Lead> _leads;
    private readonly SemaphoreSlim _semaphore = new SemaphoreSlim(1, 1);

    public JsonLeadRepository()
    {
        if (File.Exists(FilePath))
        {
            var json = File.ReadAllText(FilePath);
            _leads = JsonSerializer.Deserialize<List<Lead>>(json) ?? new List<Lead>();
        }
        else
        {
            _leads = new List<Lead>();
        }
    }

    // Basic CRUD operations
    public async Task AddLeadAsync(Lead lead)
    {
        await _semaphore.WaitAsync();
        try
        {
            lead.Id = _leads.Any() ? _leads.Max(l => l.Id) + 1 : 1;
            _leads.Add(lead);
            await SaveToFileAsync();
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public Task<Lead?> GetLeadAsync(int id)
    {
        return Task.FromResult(_leads.FirstOrDefault(l => l.Id == id));
    }

    public Task<IEnumerable<Lead>> GetAllLeadsAsync(long agentChatId)
    {
        return Task.FromResult(_leads.Where(l => l.AgentChatId == agentChatId));
    }

    public Task<Lead[]> GetLeadsByAgentAsync(long agentChatId)
    {
        return Task.FromResult(_leads.Where(l => l.AgentChatId == agentChatId).ToArray());
    }

    public async Task UpdateLeadAsync(Lead lead)
    {
        await _semaphore.WaitAsync();
        try
        {
            var index = _leads.FindIndex(l => l.Id == lead.Id);
            if (index >= 0)
            {
                _leads[index] = lead;
                await SaveToFileAsync();
            }
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task DeleteLeadAsync(int id)
    {
        await _semaphore.WaitAsync();
        try
        {
            var lead = _leads.FirstOrDefault(l => l.Id == id);
            if (lead != null)
            {
                _leads.Remove(lead);
                await SaveToFileAsync();
            }
        }
        finally
        {
            _semaphore.Release();
        }
    }

    // Status and priority management
    public async Task UpdateLeadStatusAsync(int id, LeadStatus status)
    {
        await _semaphore.WaitAsync();
        try
        {
            var lead = _leads.FirstOrDefault(l => l.Id == id);
            if (lead != null)
            {
                lead.Status = status;
                lead.LastContactDate = DateTime.UtcNow;
                
                // Auto-set conversion if closed won
                if (status == LeadStatus.ClosedWon && !lead.IsConverted)
                {
                    lead.IsConverted = true;
                    lead.ConvertedDate = DateTime.UtcNow;
                }
                
                await SaveToFileAsync();
            }
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task UpdateLeadPriorityAsync(int id, LeadPriority priority)
    {
        await _semaphore.WaitAsync();
        try
        {
            var lead = _leads.FirstOrDefault(l => l.Id == id);
            if (lead != null)
            {
                lead.Priority = priority;
                await SaveToFileAsync();
            }
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task AddInteractionAsync(int leadId, LeadInteraction interaction)
    {
        await _semaphore.WaitAsync();
        try
        {
            var lead = _leads.FirstOrDefault(l => l.Id == leadId);
            if (lead != null)
            {
                lead.InteractionHistory.Add(interaction);
                lead.LastContactDate = interaction.Date;
                await SaveToFileAsync();
            }
        }
        finally
        {
            _semaphore.Release();
        }
    }

    // Search and filtering
    public Task<IEnumerable<Lead>> SearchLeadsAsync(long agentChatId, string searchTerm)
    {
        var results = _leads.Where(l => l.AgentChatId == agentChatId &&
            (l.Name.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) ||
             l.Email.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) ||
             l.PhoneNumber.Contains(searchTerm) ||
             l.Notes.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)));
        
        return Task.FromResult(results);
    }

    public Task<IEnumerable<Lead>> GetLeadsByStatusAsync(long agentChatId, LeadStatus status)
    {
        return Task.FromResult(_leads.Where(l => l.AgentChatId == agentChatId && l.Status == status));
    }

    public Task<IEnumerable<Lead>> GetLeadsByPriorityAsync(long agentChatId, LeadPriority priority)
    {
        return Task.FromResult(_leads.Where(l => l.AgentChatId == agentChatId && l.Priority == priority));
    }

    public Task<IEnumerable<Lead>> GetLeadsBySourceAsync(long agentChatId, LeadSource source)
    {
        return Task.FromResult(_leads.Where(l => l.AgentChatId == agentChatId && l.Source == source));
    }

    public Task<IEnumerable<Lead>> GetLeadsRequiringFollowUpAsync(long agentChatId, DateTime beforeDate)
    {
        return Task.FromResult(_leads.Where(l => l.AgentChatId == agentChatId && 
            (l.LastContactDate < beforeDate || l.LastContactDate == default) &&
            l.Status != LeadStatus.ClosedWon && l.Status != LeadStatus.ClosedLost));
    }

    // Analytics and reporting
    public Task<int> GetLeadCountByStatusAsync(long agentChatId, LeadStatus status)
    {
        return Task.FromResult(_leads.Count(l => l.AgentChatId == agentChatId && l.Status == status));
    }

    public Task<int> GetTotalLeadsCountAsync(long agentChatId)
    {
        return Task.FromResult(_leads.Count(l => l.AgentChatId == agentChatId));
    }

    public Task<decimal> GetConversionRateAsync(long agentChatId)
    {
        var totalLeads = _leads.Count(l => l.AgentChatId == agentChatId);
        if (totalLeads == 0) return Task.FromResult(0m);
        
        var convertedLeads = _leads.Count(l => l.AgentChatId == agentChatId && l.IsConverted);
        return Task.FromResult((decimal)convertedLeads / totalLeads * 100);
    }

    public Task<IEnumerable<Lead>> GetRecentLeadsAsync(long agentChatId, int days = 30)
    {
        var cutoffDate = DateTime.UtcNow.AddDays(-days);
        var results = _leads.Where(l => l.AgentChatId == agentChatId && l.CreatedDate >= cutoffDate)
            .OrderByDescending(l => l.CreatedDate)
            .AsEnumerable();
        return Task.FromResult(results);
    }

    public Task<IEnumerable<Lead>> GetHotLeadsAsync(long agentChatId)
    {
        var results = _leads.Where(l => l.AgentChatId == agentChatId && l.Priority == LeadPriority.Hot)
            .OrderByDescending(l => l.LastContactDate)
            .AsEnumerable();
        return Task.FromResult(results);
    }

    // Pagination support
    public Task<(IEnumerable<Lead> leads, int totalCount)> GetLeadsPaginatedAsync(long agentChatId, int page, int pageSize)
    {
        var agentLeads = _leads.Where(l => l.AgentChatId == agentChatId).OrderByDescending(l => l.CreatedDate);
        var totalCount = agentLeads.Count();
        var leads = agentLeads.Skip((page - 1) * pageSize).Take(pageSize);
        
        return Task.FromResult((leads, totalCount));
    }

    public Task<(IEnumerable<Lead> leads, int totalCount)> GetLeadsByStatusPaginatedAsync(long agentChatId, LeadStatus status, int page, int pageSize)
    {
        var agentLeads = _leads.Where(l => l.AgentChatId == agentChatId && l.Status == status)
            .OrderByDescending(l => l.LastContactDate);
        var totalCount = agentLeads.Count();
        var leads = agentLeads.Skip((page - 1) * pageSize).Take(pageSize);
        
        return Task.FromResult((leads, totalCount));
    }

    private async Task SaveToFileAsync()
    {
        var json = JsonSerializer.Serialize(_leads, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(FilePath, json);
    }
}
