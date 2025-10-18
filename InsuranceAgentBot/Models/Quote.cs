namespace InsuranceAgentBot.Models;

public class Quote
{
    public int Age { get; set; }
    public bool IsSmoker { get; set; }
    public string Gender { get; set; } = string.Empty;
    public decimal Premium { get; set; }
}