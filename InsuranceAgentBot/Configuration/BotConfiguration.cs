namespace InsuranceAgentBot.Configuration; // Namespace remains the same, but file moves

public class BotConfiguration
{
    public string BotToken { get; init; } = string.Empty;
    public long TestChatId { get; init; } = 0; // For testing follow-up reminders with mock data
}
