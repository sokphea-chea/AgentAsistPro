using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Repositories;

public class JsonMemberRepository : IMemberRepository
{
    private const string FilePath = "members.json";
    private readonly List<Member> _members;

    public JsonMemberRepository()
    {
        if (File.Exists(FilePath))
        {
            var json = File.ReadAllText(FilePath);
            _members = JsonSerializer.Deserialize<List<Member>>(json) ?? new List<Member>();
        }
        else
        {
            _members = new List<Member>();
        }
    }

    public Task<Member?> FindMemberByChatIdAsync(long chatId)
    {
        return Task.FromResult(_members.FirstOrDefault(m => m.ChatId == chatId));
    }

    public async Task AddMemberAsync(Member member)
    {
        _members.Add(member);
        await SaveToFileAsync();
    }

    public Task<Member[]> GetAllMembersAsync()
    {
        return Task.FromResult(_members.ToArray());
    }

    public async Task UpdateMemberAsync(Member member)
    {
        var existingMember = _members.FirstOrDefault(m => m.ChatId == member.ChatId);
        if (existingMember != null)
        {
            var index = _members.IndexOf(existingMember);
            _members[index] = member;
            await SaveToFileAsync();
        }
    }

    public async Task<bool> DeleteMemberAsync(long chatId)
    {
        var member = _members.FirstOrDefault(m => m.ChatId == chatId);
        if (member != null)
        {
            _members.Remove(member);
            await SaveToFileAsync();
            return true;
        }
        return false;
    }

    private async Task SaveToFileAsync()
    {
        var json = JsonSerializer.Serialize(_members, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(FilePath, json);
    }
}