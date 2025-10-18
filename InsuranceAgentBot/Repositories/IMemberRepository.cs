using System.Threading.Tasks;
using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Repositories;

public interface IMemberRepository
{
    Task<Member?> FindMemberByChatIdAsync(long chatId);
    Task AddMemberAsync(Member member);
    Task<Member[]> GetAllMembersAsync();
    Task UpdateMemberAsync(Member member);
    Task<bool> DeleteMemberAsync(long chatId);
}