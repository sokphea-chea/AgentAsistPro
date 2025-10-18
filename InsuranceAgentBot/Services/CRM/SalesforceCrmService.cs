using InsuranceAgentBot.Models;
using InsuranceAgentBot.Services.CRM;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace InsuranceAgentBot.Services.CRM;

public class SalesforceCrmService : ICrmService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<SalesforceCrmService> _logger;
    private readonly IConfiguration _configuration;
    private string? _accessToken;
    private string? _instanceUrl;
    private DateTime _tokenExpiry = DateTime.MinValue;

    // Configuration keys
    private const string SalesforceConfigSection = "Salesforce";
    private const string ClientIdKey = "ClientId";
    private const string ClientSecretKey = "ClientSecret";
    private const string UsernameKey = "Username";
    private const string PasswordKey = "Password";
    private const string SecurityTokenKey = "SecurityToken";
    private const string LoginUrlKey = "LoginUrl";

    public SalesforceCrmService(HttpClient httpClient, ILogger<SalesforceCrmService> logger, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _logger = logger;
        _configuration = configuration;
    }

    public Task<bool> IsConfiguredAsync()
    {
        var config = _configuration.GetSection(SalesforceConfigSection);
        var clientId = config[ClientIdKey];
        var clientSecret = config[ClientSecretKey];
        var username = config[UsernameKey];
        var password = config[PasswordKey];

        return Task.FromResult(!string.IsNullOrEmpty(clientId) && 
                              !string.IsNullOrEmpty(clientSecret) && 
                              !string.IsNullOrEmpty(username) && 
                              !string.IsNullOrEmpty(password));
    }

    private async Task<bool> EnsureAuthenticatedAsync()
    {
        if (!string.IsNullOrEmpty(_accessToken) && _tokenExpiry > DateTime.UtcNow.AddMinutes(-5))
        {
            return true;
        }

        try
        {
            var config = _configuration.GetSection(SalesforceConfigSection);
            var loginUrl = config[LoginUrlKey] ?? "https://login.salesforce.com";
            
            var authRequest = new
            {
                grant_type = "password",
                client_id = config[ClientIdKey],
                client_secret = config[ClientSecretKey],
                username = config[UsernameKey],
                password = config[PasswordKey] + config[SecurityTokenKey] // Password + Security Token
            };

            var content = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("grant_type", authRequest.grant_type),
                new KeyValuePair<string, string>("client_id", authRequest.client_id ?? ""),
                new KeyValuePair<string, string>("client_secret", authRequest.client_secret ?? ""),
                new KeyValuePair<string, string>("username", authRequest.username ?? ""),
                new KeyValuePair<string, string>("password", authRequest.password ?? "")
            });

            var response = await _httpClient.PostAsync($"{loginUrl}/services/oauth2/token", content);
            
            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var tokenResponse = JsonSerializer.Deserialize<SalesforceTokenResponse>(responseContent);
                
                if (tokenResponse != null)
                {
                    _accessToken = tokenResponse.access_token;
                    _instanceUrl = tokenResponse.instance_url;
                    _tokenExpiry = DateTime.UtcNow.AddSeconds(3600); // Assume 1 hour expiry
                    
                    _httpClient.DefaultRequestHeaders.Clear();
                    _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {_accessToken}");
                    
                    return true;
                }
            }
            
            _logger.LogError("Salesforce authentication failed: {StatusCode}", response.StatusCode);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error authenticating with Salesforce");
            return false;
        }
    }

    public async Task<CrmContact> CreateContactAsync(CreateContactRequest request)
    {
        if (!await EnsureAuthenticatedAsync())
            throw new InvalidOperationException("Failed to authenticate with Salesforce");

        var salesforceContact = new
        {
            FirstName = request.FirstName,
            LastName = request.LastName,
            Email = request.Email,
            Phone = request.Phone,
            Account = new { Name = request.Company }
        };

        var json = JsonSerializer.Serialize(salesforceContact);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync($"{_instanceUrl}/services/data/v57.0/sobjects/Contact", content);
        
        if (response.IsSuccessStatusCode)
        {
            var responseContent = await response.Content.ReadAsStringAsync();
            var createResponse = JsonSerializer.Deserialize<SalesforceCreateResponse>(responseContent);
            
            return new CrmContact
            {
                Id = createResponse?.id ?? "",
                FirstName = request.FirstName,
                LastName = request.LastName,
                Email = request.Email,
                Phone = request.Phone,
                Company = request.Company,
                CreatedDate = DateTime.UtcNow,
                CustomFields = request.CustomFields
            };
        }

        throw new Exception($"Failed to create contact in Salesforce: {response.StatusCode}");
    }

    public async Task<CrmContact?> GetContactAsync(string contactId)
    {
        if (!await EnsureAuthenticatedAsync())
            return null;

        try
        {
            var response = await _httpClient.GetAsync($"{_instanceUrl}/services/data/v57.0/sobjects/Contact/{contactId}");
            
            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var salesforceContact = JsonSerializer.Deserialize<SalesforceContact>(responseContent);
                
                if (salesforceContact != null)
                {
                    return new CrmContact
                    {
                        Id = salesforceContact.Id ?? "",
                        FirstName = salesforceContact.FirstName ?? "",
                        LastName = salesforceContact.LastName ?? "",
                        Email = salesforceContact.Email ?? "",
                        Phone = salesforceContact.Phone ?? "",
                        CreatedDate = DateTime.Parse(salesforceContact.CreatedDate ?? DateTime.UtcNow.ToString())
                    };
                }
            }
            
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving contact from Salesforce");
            return null;
        }
    }

    public async Task<CrmContact[]> SearchContactsAsync(string query)
    {
        if (!await EnsureAuthenticatedAsync())
            return Array.Empty<CrmContact>();

        try
        {
            var soqlQuery = $"SELECT Id, FirstName, LastName, Email, Phone, CreatedDate FROM Contact WHERE Name LIKE '%{query}%' OR Email LIKE '%{query}%' LIMIT 10";
            var encodedQuery = Uri.EscapeDataString(soqlQuery);
            
            var response = await _httpClient.GetAsync($"{_instanceUrl}/services/data/v57.0/query?q={encodedQuery}");
            
            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                var searchResponse = JsonSerializer.Deserialize<SalesforceQueryResponse<SalesforceContact>>(responseContent);
                
                return searchResponse?.records?.Select(c => new CrmContact
                {
                    Id = c.Id ?? "",
                    FirstName = c.FirstName ?? "",
                    LastName = c.LastName ?? "",
                    Email = c.Email ?? "",
                    Phone = c.Phone ?? "",
                    CreatedDate = DateTime.Parse(c.CreatedDate ?? DateTime.UtcNow.ToString())
                }).ToArray() ?? Array.Empty<CrmContact>();
            }
            
            return Array.Empty<CrmContact>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching contacts in Salesforce");
            return Array.Empty<CrmContact>();
        }
    }

    public async Task<CrmLead> CreateLeadAsync(CreateLeadRequest request)
    {
        if (!await EnsureAuthenticatedAsync())
            throw new InvalidOperationException("Failed to authenticate with Salesforce");

        var salesforceLead = new
        {
            FirstName = request.FirstName,
            LastName = request.LastName,
            Email = request.Email,
            Phone = request.Phone,
            Company = string.IsNullOrEmpty(request.Company) ? "Unknown" : request.Company,
            Status = "Open - Not Contacted",
            LeadSource = request.Source,
            Title = request.Title
        };

        var json = JsonSerializer.Serialize(salesforceLead);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await _httpClient.PostAsync($"{_instanceUrl}/services/data/v57.0/sobjects/Lead", content);
        
        if (response.IsSuccessStatusCode)
        {
            var responseContent = await response.Content.ReadAsStringAsync();
            var createResponse = JsonSerializer.Deserialize<SalesforceCreateResponse>(responseContent);
            
            return new CrmLead
            {
                Id = createResponse?.id ?? "",
                Title = request.Title,
                FirstName = request.FirstName,
                LastName = request.LastName,
                Email = request.Email,
                Phone = request.Phone,
                Company = request.Company,
                Status = "Open - Not Contacted",
                EstimatedValue = request.EstimatedValue,
                CreatedDate = DateTime.UtcNow,
                CustomFields = request.CustomFields
            };
        }

        throw new Exception($"Failed to create lead in Salesforce: {response.StatusCode}");
    }

    public Task<CrmLead?> GetLeadAsync(string leadId)
    {
        // Implementation similar to GetContactAsync but for Lead object
        throw new NotImplementedException("GetLeadAsync not yet implemented for Salesforce");
    }

    public Task<CrmOpportunity> CreateOpportunityAsync(CreateOpportunityRequest request)
    {
        // Implementation for creating Salesforce Opportunities
        throw new NotImplementedException("CreateOpportunityAsync not yet implemented for Salesforce");
    }

    public Task<CrmActivity> LogActivityAsync(CreateActivityRequest request)
    {
        // Implementation for creating Salesforce Tasks or Events
        throw new NotImplementedException("LogActivityAsync not yet implemented for Salesforce");
    }

    public Task<CrmContact> UpdateContactAsync(string contactId, UpdateContactRequest request)
    {
        // Implementation for updating Salesforce Contacts
        throw new NotImplementedException("UpdateContactAsync not yet implemented for Salesforce");
    }

    public async Task<bool> SyncLeadAsync(Lead lead)
    {
        try
        {
            var createRequest = new CreateLeadRequest
            {
                Title = "Insurance Prospect",
                FirstName = GetFirstName(lead.Name),
                LastName = GetLastName(lead.Name),
                Email = lead.Email,
                Phone = lead.PhoneNumber,
                Company = "Insurance Prospect",
                Source = "Telegram Bot",
                EstimatedValue = 0
            };

            await CreateLeadAsync(createRequest);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to sync lead to Salesforce");
            return false;
        }
    }

    public Task<CrmSyncResult> SyncAllDataAsync(long agentChatId)
    {
        // Implementation for bulk sync
        throw new NotImplementedException("SyncAllDataAsync not yet implemented for Salesforce");
    }

    private string GetFirstName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 ? parts[0] : "";
    }

    private string GetLastName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : "Unknown";
    }
}

// Salesforce API response models
public class SalesforceTokenResponse
{
    public string? access_token { get; set; }
    public string? instance_url { get; set; }
    public string? id { get; set; }
    public string? token_type { get; set; }
    public string? issued_at { get; set; }
    public string? signature { get; set; }
}

public class SalesforceCreateResponse
{
    public string? id { get; set; }
    public bool success { get; set; }
    public object[]? errors { get; set; }
}

public class SalesforceContact
{
    public string? Id { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? CreatedDate { get; set; }
}

public class SalesforceQueryResponse<T>
{
    public int totalSize { get; set; }
    public bool done { get; set; }
    public T[]? records { get; set; }
}