namespace InsuranceAgentBot.Models;

public class FollowUp
{
    public int Id { get; set; }
    public long AgentChatId { get; set; }
    public string LeadName { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty; // For existing clients
    public FollowUpType Type { get; set; }
    public DateTime ScheduledDate { get; set; }
    public string Notes { get; set; } = string.Empty;
    public bool IsCompleted { get; set; }
    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
    public string OriginalContext { get; set; } = string.Empty; // Quote details, lead info, etc.
    public List<RescheduleHistory> RescheduleHistory { get; set; } = new List<RescheduleHistory>();
}

public class RescheduleHistory
{
    public DateTime RescheduledDate { get; set; }
    public DateTime PreviousScheduledDate { get; set; }
    public DateTime NewScheduledDate { get; set; }
    public FollowUpRescheduleReason Reason { get; set; }
    public string Notes { get; set; } = string.Empty;
}

public enum FollowUpType
{
    Lead,
    Quote,
    Policy,
    General
}

public enum FollowUpRescheduleReason
{
    ClientRequested,        // Client asked to reschedule
    ClientUnavailable,      // Client couldn't be reached
    AgentScheduleConflict,  // Agent has scheduling conflict
    NeedMoreInformation,    // Need additional info before follow-up
    WaitingForDocuments,    // Waiting for client documents
    MarketResearch,         // Need time for market research/quotes
    HolidaysWeekend,       // Holidays or weekend timing
    Other                   // Custom reason
}