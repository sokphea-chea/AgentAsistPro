using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Repositories;

public interface IFollowUpRepository
{
    Task<FollowUp[]> GetAllFollowUpsAsync();
    Task<FollowUp[]> GetFollowUpsByAgentAsync(long agentChatId);
    Task<FollowUp[]> GetPendingFollowUpsAsync();
    Task<FollowUp[]> GetFollowUpsDueAsync(DateTime date);
    Task<FollowUp?> GetFollowUpAsync(int id);
    Task AddFollowUpAsync(FollowUp followUp);
    Task UpdateFollowUpAsync(FollowUp followUp);
    Task DeleteFollowUpAsync(int id);
    Task MarkFollowUpCompletedAsync(int id);
}