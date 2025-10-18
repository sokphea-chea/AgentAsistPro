using System;

namespace InsuranceAgentBot.Models;

public class Policy
{
    public string PolicyNumber { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty; // Home, Auto, Life, Health, etc.
    public decimal Premium { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime RenewalDate { get; set; }
    public string Status { get; set; } = string.Empty; // Active, Expired, Cancelled
    public decimal CoverageAmount { get; set; }
    public string ClientName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}