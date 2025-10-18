using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Services.CRM;

public interface ICrmService
{
    Task<bool> IsConfiguredAsync();
    Task<CrmContact> CreateContactAsync(CreateContactRequest request);
    Task<CrmContact?> GetContactAsync(string contactId);
    Task<CrmContact[]> SearchContactsAsync(string query);
    Task<CrmLead> CreateLeadAsync(CreateLeadRequest request);
    Task<CrmLead?> GetLeadAsync(string leadId);
    Task<CrmOpportunity> CreateOpportunityAsync(CreateOpportunityRequest request);
    Task<CrmActivity> LogActivityAsync(CreateActivityRequest request);
    Task<CrmContact> UpdateContactAsync(string contactId, UpdateContactRequest request);
    Task<bool> SyncLeadAsync(Lead lead);
    Task<CrmSyncResult> SyncAllDataAsync(long agentChatId);
}

public class CrmContact
{
    public string Id { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    public Dictionary<string, object> CustomFields { get; set; } = new();
}

public class CrmLead
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public decimal EstimatedValue { get; set; }
    public DateTime CreatedDate { get; set; }
    public Dictionary<string, object> CustomFields { get; set; } = new();
}

public class CrmOpportunity
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Stage { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateTime CloseDate { get; set; }
    public string ContactId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

public class CrmActivity
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTime ActivityDate { get; set; }
    public string ContactId { get; set; } = string.Empty;
    public string LeadId { get; set; } = string.Empty;
}

public class CreateContactRequest
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public Dictionary<string, object> CustomFields { get; set; } = new();
}

public class CreateLeadRequest
{
    public string Title { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Company { get; set; } = string.Empty;
    public string Source { get; set; } = "Telegram Bot";
    public decimal EstimatedValue { get; set; }
    public Dictionary<string, object> CustomFields { get; set; } = new();
}

public class CreateOpportunityRequest
{
    public string Name { get; set; } = string.Empty;
    public string ContactId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateTime CloseDate { get; set; }
    public string Description { get; set; } = string.Empty;
}

public class CreateActivityRequest
{
    public string Type { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTime ActivityDate { get; set; } = DateTime.UtcNow;
    public string ContactId { get; set; } = string.Empty;
    public string LeadId { get; set; } = string.Empty;
}

public class UpdateContactRequest
{
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Company { get; set; }
    public Dictionary<string, object>? CustomFields { get; set; }
}

public class CrmSyncResult
{
    public bool Success { get; set; }
    public int ContactsCreated { get; set; }
    public int LeadsCreated { get; set; }
    public int ActivitiesLogged { get; set; }
    public string[] Errors { get; set; } = Array.Empty<string>();
    public string Summary { get; set; } = string.Empty;
}