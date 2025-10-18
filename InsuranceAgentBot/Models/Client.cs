using System.Collections.Generic;

namespace InsuranceAgentBot.Models;

public class Client
{
    public long AgentChatId { get; set; }
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public List<Policy> Policies { get; set; } = new();
}