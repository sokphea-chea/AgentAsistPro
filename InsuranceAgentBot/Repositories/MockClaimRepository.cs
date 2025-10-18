using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Repositories;

public class MockClaimRepository : IClaimRepository
{
    private readonly List<Claim> _claims;

    public MockClaimRepository()
    {
        _claims = new List<Claim>
        {
            new Claim 
            { 
                ClaimNumber = "CLAIM/2024/001", 
                ClientName = "John Doe", 
                Type = "Death Benefit Claim",
                Amount = 500000.00m,
                DateFiled = new DateTime(2024, 10, 5),
                Status = "Approved", 
                LastUpdateDate = new DateTime(2024, 10, 10),
                Description = "Death benefit claim - natural causes, all documentation verified",
                PolicyNumber = "TERM/2024/001",
                AgentChatId = 0 // Will be set when agent registers
            },
            new Claim 
            { 
                ClaimNumber = "CLAIM/2024/002", 
                ClientName = "Jane Smith", 
                Type = "Accidental Death Benefit",
                Amount = 600000.00m,
                DateFiled = new DateTime(2024, 10, 12),
                Status = "Under Review", 
                LastUpdateDate = new DateTime(2024, 10, 15),
                Description = "Accidental death claim - awaiting police report and medical examiner findings",
                PolicyNumber = "UNIV/2024/445",
                AgentChatId = 0
            },
            new Claim 
            { 
                ClaimNumber = "CLAIM/2024/003", 
                ClientName = "Michael Johnson", 
                Type = "Disability Waiver of Premium",
                Amount = 0.00m,
                DateFiled = new DateTime(2024, 9, 28),
                Status = "Approved", 
                LastUpdateDate = new DateTime(2024, 10, 8),
                Description = "Waiver of premium benefit due to total disability - medical documentation approved",
                PolicyNumber = "GROUP/2024/321",
                AgentChatId = 0
            },
            new Claim 
            { 
                ClaimNumber = "CLAIM/2024/004", 
                ClientName = "Sarah Wilson", 
                Type = "Cash Value Loan",
                Amount = 25000.00m,
                DateFiled = new DateTime(2024, 10, 18),
                Status = "Submitted", 
                LastUpdateDate = new DateTime(2024, 10, 18),
                Description = "Policy loan against cash value for emergency medical expenses",
                PolicyNumber = "TERM/2023/456",
                AgentChatId = 0
            },
            new Claim 
            { 
                ClaimNumber = "CLAIM/2024/005", 
                ClientName = "Emily Davis", 
                Type = "Terminal Illness Benefit",
                Amount = 175000.00m,
                DateFiled = new DateTime(2024, 10, 1),
                Status = "Pending", 
                LastUpdateDate = new DateTime(2024, 10, 14),
                Description = "Accelerated death benefit claim - terminal diagnosis, awaiting final medical reports",
                PolicyNumber = "INDEXED/2022/123",
                AgentChatId = 0
            },
            new Claim 
            { 
                ClaimNumber = "CLAIM/2024/006", 
                ClientName = "Robert Chen", 
                Type = "Surrender Value Claim",
                Amount = 85000.00m,
                DateFiled = new DateTime(2024, 9, 15),
                Status = "Paid", 
                LastUpdateDate = new DateTime(2024, 10, 5),
                Description = "Policy surrender - cash value payout processed successfully",
                PolicyNumber = "WHOLE/2023/888",
                AgentChatId = 0
            }
        };
    }

    public Task<Claim?> FindClaimAsync(string query)
    {
        var claim = _claims.FirstOrDefault(c => c.ClaimNumber.Equals(query, StringComparison.OrdinalIgnoreCase) || c.ClientName.Contains(query, StringComparison.OrdinalIgnoreCase));
        return Task.FromResult(claim);
    }

    public Task<IEnumerable<Claim>> GetClaimsAsync(long agentChatId)
    {
        return Task.FromResult(_claims.Where(c => c.AgentChatId == agentChatId || c.AgentChatId == 0)); // 0 means available to all agents
    }

    public Task<IEnumerable<Claim>> GetAllClaimsAsync()
    {
        return Task.FromResult(_claims.AsEnumerable());
    }

    public Task<IEnumerable<Claim>> GetAllClaimsAsync(long agentChatId)
    {
        return Task.FromResult(_claims.Where(c => c.AgentChatId == agentChatId || c.AgentChatId == 0).AsEnumerable());
    }

    public Task AddClaimAsync(Claim claim)
    {
        // If no claim number provided, generate one
        if (string.IsNullOrEmpty(claim.ClaimNumber))
        {
            claim.ClaimNumber = $"CLAIM/{DateTime.Now.Year}/{_claims.Count + 1:D3}";
        }
        _claims.Add(claim);
        return Task.CompletedTask;
    }

    public Task UpdateClaimAsync(Claim claim)
    {
        var existingClaim = _claims.FirstOrDefault(c => c.ClaimNumber == claim.ClaimNumber);
        if (existingClaim != null)
        {
            existingClaim.Status = claim.Status;
            existingClaim.LastUpdateDate = DateTime.UtcNow;
            existingClaim.Amount = claim.Amount;
            existingClaim.Description = claim.Description;
        }
        return Task.CompletedTask;
    }
}
