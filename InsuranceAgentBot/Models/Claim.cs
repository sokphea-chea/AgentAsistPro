using System;

namespace InsuranceAgentBot.Models;

public class Claim
{
    public string ClaimNumber { get; set; } = string.Empty;
    public string ClientName { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty; // Auto, Property, Medical, etc.
    public decimal Amount { get; set; }
    public DateTime DateFiled { get; set; }
    public string Status { get; set; } = string.Empty; // Submitted, Under Review, Approved, Denied, Paid
    public DateTime LastUpdateDate { get; set; }
    public string Description { get; set; } = string.Empty;
    public string PolicyNumber { get; set; } = string.Empty;
    public long AgentChatId { get; set; }
}
