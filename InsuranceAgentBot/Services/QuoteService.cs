namespace InsuranceAgentBot.Services;

public class QuoteService
{
    public decimal CalculatePremium(int age, bool isSmoker, string gender)
    {
        decimal premium = 50; // Base premium

        if (age > 40)
        {
            premium += 20;
        }

        if (isSmoker)
        {
            premium += 30;
        }

        if (gender.ToLower() == "male")
        {
            premium += 10;
        }

        return premium;
    }
}
