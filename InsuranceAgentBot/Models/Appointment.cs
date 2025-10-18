using System;

namespace InsuranceAgentBot.Models;

public class Appointment
{
    public long AgentChatId { get; set; }
    public string ClientName { get; set; } = string.Empty;
    public DateTime AppointmentDate { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
}
