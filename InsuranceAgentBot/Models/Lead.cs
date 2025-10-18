namespace InsuranceAgentBot.Models;

public class Lead
{
    public int Id { get; set; }
    public long AgentChatId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; } = DateTime.UtcNow;
    public DateTime LastContactDate { get; set; }
    public LeadStatus Status { get; set; } = LeadStatus.New;
    public LeadSource Source { get; set; } = LeadSource.Other;
    public LeadPriority Priority { get; set; } = LeadPriority.Warm;
    public List<InsuranceType> InsuranceInterests { get; set; } = new List<InsuranceType>();
    public string Notes { get; set; } = string.Empty;
    public List<LeadInteraction> InteractionHistory { get; set; } = new List<LeadInteraction>();
    public decimal EstimatedValue { get; set; } = 0;
    public DateTime? ExpectedCloseDate { get; set; }
    public bool IsConverted { get; set; } = false;
    public DateTime? ConvertedDate { get; set; }
    public string ConvertedToPolicy { get; set; } = string.Empty;
}

public class LeadInteraction
{
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public LeadInteractionType Type { get; set; }
    public string Notes { get; set; } = string.Empty;
    public string Outcome { get; set; } = string.Empty;
    public DateTime? NextFollowUp { get; set; }
}

public enum LeadStatus
{
    New,           // Just created, not contacted yet
    Contacted,     // Initial contact made
    Qualified,     // Lead shows genuine interest and meets criteria
    QuoteSent,     // Quote has been provided
    Negotiating,   // In discussion/negotiation phase
    ClosedWon,     // Successfully converted to policy
    ClosedLost,    // Lost the opportunity
    Nurturing,     // Long-term nurturing required
    Unresponsive   // Not responding to contacts
}

public enum LeadSource
{
    Website,       // Online inquiries
    Referral,      // Referred by existing clients
    ColdCall,      // Cold calling campaigns
    SocialMedia,   // Social media marketing
    EmailCampaign, // Email marketing
    NetworkingEvent, // Business networking
    Advertisement, // Paid advertising
    WalkIn,        // Walk-in customers
    PartnerReferral, // Partner/broker referrals
    Other          // Other sources
}

public enum LeadPriority
{
    Hot,    // High priority, immediate attention
    Warm,   // Medium priority, follow up soon
    Cold    // Low priority, long-term nurturing
}

public enum LeadInteractionType
{
    PhoneCall,
    Email,
    Meeting,
    QuoteSent,
    FollowUp,
    Proposal,
    Contract,
    Other
}

public enum InsuranceType
{
    Life,
    Auto,
    Home,
    Health,
    Business,
    Travel,
    Disability,
    Umbrella,
    Motorcycle,
    Boat
}
