using InsuranceAgentBot.Models;
using InsuranceAgentBot.Services.CRM;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace InsuranceAgentBot.Services.CRM;

public class MockCrmService : ICrmService
{
    private readonly ILogger<MockCrmService> _logger;
    private readonly IConfiguration _configuration;
    private readonly Dictionary<string, CrmContact> _contacts = new();
    private readonly Dictionary<string, CrmLead> _leads = new();
    private readonly Dictionary<string, CrmOpportunity> _opportunities = new();
    private readonly List<CrmActivity> _activities = new();
    private int _nextId = 1;

    public MockCrmService(ILogger<MockCrmService> logger, IConfiguration configuration)
    {
        _logger = logger;
        _configuration = configuration;
    }

    public Task<bool> IsConfiguredAsync()
    {
        // In a real implementation, this would check API credentials
        return Task.FromResult(true);
    }

    public Task<CrmContact> CreateContactAsync(CreateContactRequest request)
    {
        var contact = new CrmContact
        {
            Id = $"CONTACT_{_nextId++}",
            FirstName = request.FirstName,
            LastName = request.LastName,
            Email = request.Email,
            Phone = request.Phone,
            Company = request.Company,
            CreatedDate = DateTime.UtcNow,
            CustomFields = request.CustomFields
        };

        _contacts[contact.Id] = contact;
        _logger.LogInformation("Created mock CRM contact: {ContactId}", contact.Id);
        
        return Task.FromResult(contact);
    }

    public Task<CrmContact?> GetContactAsync(string contactId)
    {
        _contacts.TryGetValue(contactId, out var contact);
        return Task.FromResult(contact);
    }

    public Task<CrmContact[]> SearchContactsAsync(string query)
    {
        var results = _contacts.Values
            .Where(c => c.FirstName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                       c.LastName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                       c.Email.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                       c.Phone.Contains(query))
            .ToArray();
        
        return Task.FromResult(results);
    }

    public Task<CrmLead> CreateLeadAsync(CreateLeadRequest request)
    {
        var lead = new CrmLead
        {
            Id = $"LEAD_{_nextId++}",
            Title = request.Title,
            FirstName = request.FirstName,
            LastName = request.LastName,
            Email = request.Email,
            Phone = request.Phone,
            Company = request.Company,
            Status = "New",
            EstimatedValue = request.EstimatedValue,
            CreatedDate = DateTime.UtcNow,
            CustomFields = request.CustomFields
        };

        _leads[lead.Id] = lead;
        _logger.LogInformation("Created mock CRM lead: {LeadId}", lead.Id);
        
        return Task.FromResult(lead);
    }

    public Task<CrmLead?> GetLeadAsync(string leadId)
    {
        _leads.TryGetValue(leadId, out var lead);
        return Task.FromResult(lead);
    }

    public Task<CrmOpportunity> CreateOpportunityAsync(CreateOpportunityRequest request)
    {
        var opportunity = new CrmOpportunity
        {
            Id = $"OPP_{_nextId++}",
            Name = request.Name,
            Stage = "Prospecting",
            Amount = request.Amount,
            CloseDate = request.CloseDate,
            ContactId = request.ContactId,
            Description = request.Description
        };

        _opportunities[opportunity.Id] = opportunity;
        _logger.LogInformation("Created mock CRM opportunity: {OpportunityId}", opportunity.Id);
        
        return Task.FromResult(opportunity);
    }

    public Task<CrmActivity> LogActivityAsync(CreateActivityRequest request)
    {
        var activity = new CrmActivity
        {
            Id = $"ACT_{_nextId++}",
            Type = request.Type,
            Subject = request.Subject,
            Description = request.Description,
            ActivityDate = request.ActivityDate,
            ContactId = request.ContactId,
            LeadId = request.LeadId
        };

        _activities.Add(activity);
        _logger.LogInformation("Logged mock CRM activity: {ActivityId}", activity.Id);
        
        return Task.FromResult(activity);
    }

    public Task<CrmContact> UpdateContactAsync(string contactId, UpdateContactRequest request)
    {
        if (!_contacts.TryGetValue(contactId, out var contact))
        {
            throw new ArgumentException("Contact not found", nameof(contactId));
        }

        if (!string.IsNullOrEmpty(request.FirstName))
            contact.FirstName = request.FirstName;
        if (!string.IsNullOrEmpty(request.LastName))
            contact.LastName = request.LastName;
        if (!string.IsNullOrEmpty(request.Email))
            contact.Email = request.Email;
        if (!string.IsNullOrEmpty(request.Phone))
            contact.Phone = request.Phone;
        if (!string.IsNullOrEmpty(request.Company))
            contact.Company = request.Company;
        if (request.CustomFields != null)
        {
            foreach (var field in request.CustomFields)
            {
                contact.CustomFields[field.Key] = field.Value;
            }
        }

        _logger.LogInformation("Updated mock CRM contact: {ContactId}", contactId);
        return Task.FromResult(contact);
    }

    public async Task<bool> SyncLeadAsync(Lead lead)
    {
        try
        {
            var createRequest = new CreateLeadRequest
            {
                Title = "Insurance Lead",
                FirstName = GetFirstName(lead.Name),
                LastName = GetLastName(lead.Name),
                Email = lead.Email,
                Phone = lead.PhoneNumber,
                Source = "Telegram Bot",
                EstimatedValue = 1000, // Default estimated value
                CustomFields = new Dictionary<string, object>
                {
                    ["OriginalSource"] = "Insurance Agent Bot",
                    ["AgentChatId"] = lead.AgentChatId.ToString(),
                    ["CreatedDate"] = lead.CreatedDate
                }
            };

            var crmLead = await CreateLeadAsync(createRequest);
            
            // Log the sync activity
            await LogActivityAsync(new CreateActivityRequest
            {
                Type = "Note",
                Subject = "Lead synced from Telegram Bot",
                Description = $"Lead '{lead.Name}' was automatically synced from the Insurance Agent Bot",
                LeadId = crmLead.Id
            });

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to sync lead to CRM");
            return false;
        }
    }

    public Task<CrmSyncResult> SyncAllDataAsync(long agentChatId)
    {
        var result = new CrmSyncResult { Success = true };
        var errors = new List<string>();

        try
        {
            // In a real implementation, you would fetch data from repositories
            // and sync to the actual CRM system
            
            result.ContactsCreated = 2; // Mock values
            result.LeadsCreated = 3;
            result.ActivitiesLogged = 5;
            
            result.Summary = $"Successfully synced {result.ContactsCreated} contacts, " +
                           $"{result.LeadsCreated} leads, and logged {result.ActivitiesLogged} activities to CRM.";
            
            _logger.LogInformation("Mock CRM sync completed for agent {AgentChatId}", agentChatId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "CRM sync failed for agent {AgentChatId}", agentChatId);
            result.Success = false;
            errors.Add($"Sync failed: {ex.Message}");
        }

        result.Errors = errors.ToArray();
        return Task.FromResult(result);
    }

    private string GetFirstName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 ? parts[0] : "";
    }

    private string GetLastName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : "";
    }
}