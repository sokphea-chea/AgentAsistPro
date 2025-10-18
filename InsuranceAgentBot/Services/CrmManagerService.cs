using InsuranceAgentBot.Models;
using InsuranceAgentBot.Services.CRM;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace InsuranceAgentBot.Services;

public class CrmManagerService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly IConfiguration _configuration;
    private readonly ILogger<CrmManagerService> _logger;
    private ICrmService? _activeCrmService;

    public CrmManagerService(IServiceProvider serviceProvider, IConfiguration configuration, ILogger<CrmManagerService> logger)
    {
        _serviceProvider = serviceProvider;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<ICrmService?> GetActiveCrmServiceAsync()
    {
        if (_activeCrmService != null)
            return _activeCrmService;

        var crmProvider = _configuration["CrmSettings:Provider"];
        
        _activeCrmService = crmProvider?.ToLowerInvariant() switch
        {
            "salesforce" => _serviceProvider.GetService<SalesforceCrmService>(),
            "hubspot" => _serviceProvider.GetService<HubSpotCrmService>(), // We'll create this if needed
            "mock" => _serviceProvider.GetService<MockCrmService>(),
            _ => _serviceProvider.GetService<MockCrmService>() // Default to mock
        };

        if (_activeCrmService != null)
        {
            var isConfigured = await _activeCrmService.IsConfiguredAsync();
            if (!isConfigured)
            {
                _logger.LogWarning("CRM service {Provider} is not properly configured", crmProvider);
                _activeCrmService = _serviceProvider.GetService<MockCrmService>(); // Fallback to mock
            }
        }

        return _activeCrmService;
    }

    public async Task<bool> IsCrmEnabledAsync()
    {
        var crmService = await GetActiveCrmServiceAsync();
        return crmService != null && await crmService.IsConfiguredAsync();
    }

    public async Task<CrmSyncResult> SyncLeadToCrmAsync(Lead lead)
    {
        var crmService = await GetActiveCrmServiceAsync();
        if (crmService == null)
        {
            return new CrmSyncResult
            {
                Success = false,
                Errors = new[] { "CRM service not available" }
            };
        }

        try
        {
            var success = await crmService.SyncLeadAsync(lead);
            return new CrmSyncResult
            {
                Success = success,
                LeadsCreated = success ? 1 : 0,
                Summary = success ? "Lead synced successfully to CRM" : "Failed to sync lead to CRM"
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error syncing lead to CRM");
            return new CrmSyncResult
            {
                Success = false,
                Errors = new[] { ex.Message }
            };
        }
    }

    public async Task<CrmSyncResult> SyncAllDataAsync(long agentChatId)
    {
        var crmService = await GetActiveCrmServiceAsync();
        if (crmService == null)
        {
            return new CrmSyncResult
            {
                Success = false,
                Errors = new[] { "CRM service not available" }
            };
        }

        try
        {
            return await crmService.SyncAllDataAsync(agentChatId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during full CRM sync");
            return new CrmSyncResult
            {
                Success = false,
                Errors = new[] { ex.Message }
            };
        }
    }

    public async Task<CrmContact[]> SearchContactsAsync(string query)
    {
        var crmService = await GetActiveCrmServiceAsync();
        if (crmService == null)
            return Array.Empty<CrmContact>();

        try
        {
            return await crmService.SearchContactsAsync(query);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching CRM contacts");
            return Array.Empty<CrmContact>();
        }
    }

    public async Task<string> GetCrmStatusAsync()
    {
        var crmService = await GetActiveCrmServiceAsync();
        var provider = _configuration["CrmSettings:Provider"] ?? "None";
        
        if (crmService == null)
        {
            return $"🔴 CRM: Not configured (Provider: {provider})";
        }

        var isConfigured = await crmService.IsConfiguredAsync();
        var status = isConfigured ? "🟢 Connected" : "🟡 Configured but not connected";
        
        return $"{status} CRM: {provider}";
    }
}

// Placeholder for HubSpot implementation
public class HubSpotCrmService : ICrmService
{
    public Task<bool> IsConfiguredAsync() => Task.FromResult(false);
    public Task<CrmContact> CreateContactAsync(CreateContactRequest request) => throw new NotImplementedException();
    public Task<CrmContact?> GetContactAsync(string contactId) => throw new NotImplementedException();
    public Task<CrmContact[]> SearchContactsAsync(string query) => throw new NotImplementedException();
    public Task<CrmLead> CreateLeadAsync(CreateLeadRequest request) => throw new NotImplementedException();
    public Task<CrmLead?> GetLeadAsync(string leadId) => throw new NotImplementedException();
    public Task<CrmOpportunity> CreateOpportunityAsync(CreateOpportunityRequest request) => throw new NotImplementedException();
    public Task<CrmActivity> LogActivityAsync(CreateActivityRequest request) => throw new NotImplementedException();
    public Task<CrmContact> UpdateContactAsync(string contactId, UpdateContactRequest request) => throw new NotImplementedException();
    public Task<bool> SyncLeadAsync(Lead lead) => throw new NotImplementedException();
    public Task<CrmSyncResult> SyncAllDataAsync(long agentChatId) => throw new NotImplementedException();
}