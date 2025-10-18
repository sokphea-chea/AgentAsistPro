using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Repositories; // Namespace remains the same, but file moves

public class MockClientRepository : IClientRepository
{
    private readonly List<Client> _clients;

    public MockClientRepository()
    {
        // Initialize with life insurance mock data
        _clients = new List<Client>
        {
            new Client
            {
                Id = 1,
                Name = "John Doe",
                PhoneNumber = "5551234567",
                Email = "john.doe@email.com",
                AgentChatId = 0, // Default for demo - will be updated when agent registers
                Policies = new List<Policy>
                {
                    new Policy 
                    { 
                        PolicyNumber = "TERM/2024/001",
                        Type = "Term Life Insurance",
                        Premium = 185.50m,
                        StartDate = new DateTime(2024, 3, 15),
                        EndDate = new DateTime(2044, 3, 15),
                        RenewalDate = new DateTime(2025, 3, 15),
                        Status = "Active",
                        CoverageAmount = 500000m,
                        ClientName = "John Doe",
                        Description = "20-year term life insurance policy, non-smoker rates"
                    },
                    new Policy 
                    { 
                        PolicyNumber = "WHOLE/2022/987",
                        Type = "Whole Life Insurance",
                        Premium = 425.75m,
                        StartDate = new DateTime(2022, 6, 1),
                        EndDate = new DateTime(2072, 6, 1),
                        RenewalDate = new DateTime(2025, 6, 1),
                        Status = "Active",
                        CoverageAmount = 750000m,
                        ClientName = "John Doe",
                        Description = "Whole life insurance with cash value component and dividends"
                    }
                }
            },
            new Client
            {
                Id = 2,
                Name = "Jane Smith",
                PhoneNumber = "5559876543",
                Email = "jane.smith@email.com",
                Policies = new List<Policy>
                {
                    new Policy 
                    { 
                        PolicyNumber = "TERM/2023/112",
                        Type = "Term Life Insurance",
                        Premium = 95.00m,
                        StartDate = new DateTime(2023, 2, 20),
                        EndDate = new DateTime(2033, 2, 20),
                        RenewalDate = new DateTime(2025, 2, 20),
                        Status = "Active",
                        CoverageAmount = 300000m,
                        ClientName = "Jane Smith",
                        Description = "10-year level term life insurance policy, preferred health rates"
                    },
                    new Policy 
                    { 
                        PolicyNumber = "UNIV/2024/445",
                        Type = "Universal Life Insurance",
                        Premium = 285.50m,
                        StartDate = new DateTime(2024, 1, 1),
                        EndDate = new DateTime(2074, 1, 1),
                        RenewalDate = new DateTime(2025, 1, 1),
                        Status = "Active",
                        CoverageAmount = 600000m,
                        ClientName = "Jane Smith",
                        Description = "Universal life insurance with flexible premiums and investment options"
                    }
                }
            },
            new Client
            {
                Id = 3,
                Name = "Michael Johnson",
                PhoneNumber = "5552468135",
                Email = "michael.johnson@email.com",
                Policies = new List<Policy>
                {
                    new Policy 
                    { 
                        PolicyNumber = "GROUP/2024/321",
                        Type = "Group Life Insurance",
                        Premium = 125.00m,
                        StartDate = new DateTime(2024, 3, 1),
                        EndDate = new DateTime(2025, 3, 1),
                        RenewalDate = new DateTime(2025, 3, 1),
                        Status = "Active",
                        CoverageAmount = 250000m,
                        ClientName = "Michael Johnson",
                        Description = "Group term life insurance through employer, basic coverage"
                    },
                    new Policy 
                    { 
                        PolicyNumber = "SUPPL/2024/567",
                        Type = "Supplemental Life Insurance",
                        Premium = 85.30m,
                        StartDate = new DateTime(2024, 5, 15),
                        EndDate = new DateTime(2025, 5, 15),
                        RenewalDate = new DateTime(2025, 5, 15),
                        Status = "Active",
                        CoverageAmount = 150000m,
                        ClientName = "Michael Johnson",
                        Description = "Additional voluntary life insurance to supplement group coverage"
                    }
                }
            },
            new Client
            {
                Id = 4,
                Name = "Sarah Wilson",
                PhoneNumber = "5558642097",
                Email = "sarah.wilson@email.com",
                Policies = new List<Policy>
                {
                    new Policy 
                    { 
                        PolicyNumber = "CHILD/2024/789",
                        Type = "Child Life Insurance",
                        Premium = 25.00m,
                        StartDate = new DateTime(2024, 10, 1),
                        EndDate = new DateTime(2044, 10, 1),
                        RenewalDate = new DateTime(2025, 10, 1),
                        Status = "Active",
                        CoverageAmount = 50000m,
                        ClientName = "Sarah Wilson",
                        Description = "Child life insurance policy with guaranteed insurability options"
                    },
                    new Policy 
                    { 
                        PolicyNumber = "TERM/2023/456",
                        Type = "Term Life Insurance",
                        Premium = 155.50m,
                        StartDate = new DateTime(2023, 9, 1),
                        EndDate = new DateTime(2038, 9, 1),
                        RenewalDate = new DateTime(2025, 9, 1),
                        Status = "Active",
                        CoverageAmount = 400000m,
                        ClientName = "Sarah Wilson",
                        Description = "15-year term life insurance with decreasing benefit to match mortgage"
                    }
                }
            },
            new Client
            {
                Id = 5,
                Name = "Robert Chen",
                PhoneNumber = "5553692581",
                Email = "robert.chen@email.com",
                Policies = new List<Policy>
                {
                    new Policy 
                    { 
                        PolicyNumber = "VAR/2024/654",
                        Type = "Variable Life Insurance",
                        Premium = 380.25m,
                        StartDate = new DateTime(2024, 1, 1),
                        EndDate = new DateTime(2074, 1, 1),
                        RenewalDate = new DateTime(2025, 1, 1),
                        Status = "Active",
                        CoverageAmount = 1000000m,
                        ClientName = "Robert Chen",
                        Description = "Variable life insurance with investment sub-accounts for wealth building"
                    },
                    new Policy 
                    { 
                        PolicyNumber = "WHOLE/2023/888",
                        Type = "Whole Life Insurance",
                        Premium = 295.00m,
                        StartDate = new DateTime(2023, 4, 1),
                        EndDate = new DateTime(2073, 4, 1),
                        RenewalDate = new DateTime(2025, 4, 1),
                        Status = "Active",
                        CoverageAmount = 750000m,
                        ClientName = "Robert Chen",
                        Description = "Participating whole life insurance with annual dividends and cash value"
                    }
                }
            },
            new Client
            {
                Id = 6,
                Name = "Emily Davis",
                PhoneNumber = "5557531486",
                Email = "emily.davis@email.com",
                Policies = new List<Policy>
                {
                    new Policy 
                    { 
                        PolicyNumber = "ANNUITY/2024/999",
                        Type = "Life Annuity",
                        Premium = 1200.00m,
                        StartDate = new DateTime(2024, 7, 1),
                        EndDate = new DateTime(2074, 7, 1),
                        RenewalDate = new DateTime(2025, 7, 1),
                        Status = "Active",
                        CoverageAmount = 500000m,
                        ClientName = "Emily Davis",
                        Description = "Deferred life annuity with guaranteed income starting at age 65"
                    },
                    new Policy 
                    { 
                        PolicyNumber = "FINAL/2024/333",
                        Type = "Final Expense Insurance",
                        Premium = 45.50m,
                        StartDate = new DateTime(2024, 1, 1),
                        EndDate = new DateTime(2074, 1, 1),
                        RenewalDate = new DateTime(2025, 1, 1),
                        Status = "Active",
                        CoverageAmount = 15000m,
                        ClientName = "Emily Davis",
                        Description = "Final expense insurance to cover burial and funeral costs"
                    },
                    new Policy 
                    { 
                        PolicyNumber = "INDEXED/2022/123",
                        Type = "Indexed Universal Life",
                        Premium = 310.00m,
                        StartDate = new DateTime(2022, 12, 1),
                        EndDate = new DateTime(2072, 12, 1),
                        RenewalDate = new DateTime(2025, 12, 1),
                        Status = "Active",
                        CoverageAmount = 350000m,
                        ClientName = "Emily Davis",
                        Description = "Indexed universal life with market-linked growth potential"
                    }
                }
            }
        };
    }

    public Task<Client?> FindClientAsync(string query, long agentChatId)
    {
        // First try to find client for specific agent
        var client = _clients.FirstOrDefault(c => c.AgentChatId == agentChatId && (c.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || c.PhoneNumber == query || c.Policies.Any(p => p.PolicyNumber.Equals(query, StringComparison.OrdinalIgnoreCase))));
        
        // For demo purposes, if no agent-specific client found, search all clients
        if (client == null)
        {
            client = _clients.FirstOrDefault(c => c.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || c.PhoneNumber == query || c.Policies.Any(p => p.PolicyNumber.Equals(query, StringComparison.OrdinalIgnoreCase)));
        }
        
        return Task.FromResult(client);
    }

    public Task<IEnumerable<Client>> GetAllClientsAsync(long agentChatId)
    {
        // For demo purposes, return all clients if no specific clients found for this agent
        var agentClients = _clients.Where(c => c.AgentChatId == agentChatId);
        if (!agentClients.Any())
        {
            // Return all demo clients for testing
            return Task.FromResult(_clients.AsEnumerable());
        }
        return Task.FromResult(agentClients);
    }

    public Task<IEnumerable<Client>> GetAllClientsAsync()
    {
        return Task.FromResult(_clients.AsEnumerable());
    }
}