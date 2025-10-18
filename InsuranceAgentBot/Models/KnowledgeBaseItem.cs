namespace InsuranceAgentBot.Models;

public class KnowledgeBaseItem
{
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public string[] Keywords { get; set; } = Array.Empty<string>();
    public string Category { get; set; } = string.Empty;
    public string[] Tags { get; set; } = Array.Empty<string>();
    public string SearchableText { get; set; } = string.Empty;
    public double ImportanceScore { get; set; } = 1.0;
}
