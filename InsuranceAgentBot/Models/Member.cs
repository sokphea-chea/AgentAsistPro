namespace InsuranceAgentBot.Models;

public class Member
{
    public long ChatId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Email { get; set; }
    
    // Registration & Identity
    public string? LicenseNumber { get; set; }
    public string? AgencyCode { get; set; }
    public string? AgencyName { get; set; }
    public string? ManagerEmail { get; set; }
    
    // Contact Information
    public string? PhoneNumber { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? ZipCode { get; set; }
    
    // Account Status & Security
    public MemberStatus Status { get; set; } = MemberStatus.PendingRegistration;
    public DateTime RegistrationDate { get; set; } = DateTime.UtcNow;
    public DateTime? VerificationDate { get; set; }
    public DateTime? LastActiveDate { get; set; }
    public string? SecurityPin { get; set; } // Hashed PIN for verification
    
    // System Information
    public string? TelegramUsername { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public int RegistrationStep { get; set; } = 0;
    
    // Professional Information
    public string? Specializations { get; set; } // Comma-separated list
    public DateTime? LicenseExpirationDate { get; set; }
    public string? NpnNumber { get; set; } // National Producer Number
    
    // Preferences & Settings
    public bool NotificationsEnabled { get; set; } = true;
    public string? TimeZone { get; set; }
    public string? PreferredLanguage { get; set; } = "English";
}

public enum MemberStatus
{
    PendingRegistration = 0,
    PendingVerification = 1,
    Active = 2,
    Suspended = 3,
    Inactive = 4,
    Deactivated = 5
}