using System.Text.Json;
using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Repositories;

public class JsonFollowUpRepository : IFollowUpRepository
{
    private readonly string _filePath;
    private List<FollowUp> _followUps;
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private int _nextId = 1;

    public JsonFollowUpRepository()
    {
        _filePath = Path.Combine(Directory.GetCurrentDirectory(), "followups.json");
        _followUps = LoadFollowUps();
        _nextId = _followUps.Count > 0 ? _followUps.Max(f => f.Id) + 1 : 1;
    }

    public async Task<FollowUp[]> GetAllFollowUpsAsync()
    {
        await _semaphore.WaitAsync();
        try
        {
            return _followUps.ToArray();
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task<FollowUp[]> GetFollowUpsByAgentAsync(long agentChatId)
    {
        await _semaphore.WaitAsync();
        try
        {
            return _followUps.Where(f => f.AgentChatId == agentChatId).ToArray();
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task<FollowUp[]> GetPendingFollowUpsAsync()
    {
        await _semaphore.WaitAsync();
        try
        {
            return _followUps.Where(f => !f.IsCompleted).ToArray();
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task<FollowUp[]> GetFollowUpsDueAsync(DateTime date)
    {
        await _semaphore.WaitAsync();
        try
        {
            return _followUps.Where(f => !f.IsCompleted && f.ScheduledDate.Date <= date.Date).ToArray();
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task<FollowUp?> GetFollowUpAsync(int id)
    {
        await _semaphore.WaitAsync();
        try
        {
            return _followUps.FirstOrDefault(f => f.Id == id);
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task AddFollowUpAsync(FollowUp followUp)
    {
        await _semaphore.WaitAsync();
        try
        {
            followUp.Id = _nextId++;
            _followUps.Add(followUp);
            await SaveFollowUpsAsync();
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task UpdateFollowUpAsync(FollowUp followUp)
    {
        await _semaphore.WaitAsync();
        try
        {
            var index = _followUps.FindIndex(f => f.Id == followUp.Id);
            if (index >= 0)
            {
                _followUps[index] = followUp;
                await SaveFollowUpsAsync();
            }
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task DeleteFollowUpAsync(int id)
    {
        await _semaphore.WaitAsync();
        try
        {
            var followUp = _followUps.FirstOrDefault(f => f.Id == id);
            if (followUp != null)
            {
                _followUps.Remove(followUp);
                await SaveFollowUpsAsync();
            }
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task MarkFollowUpCompletedAsync(int id)
    {
        await _semaphore.WaitAsync();
        try
        {
            var followUp = _followUps.FirstOrDefault(f => f.Id == id);
            if (followUp != null)
            {
                followUp.IsCompleted = true;
                await SaveFollowUpsAsync();
            }
        }
        finally
        {
            _semaphore.Release();
        }
    }

    private List<FollowUp> LoadFollowUps()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                var json = File.ReadAllText(_filePath);
                return JsonSerializer.Deserialize<List<FollowUp>>(json) ?? new List<FollowUp>();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading follow-ups: {ex.Message}");
        }
        return new List<FollowUp>();
    }

    private async Task SaveFollowUpsAsync()
    {
        try
        {
            var json = JsonSerializer.Serialize(_followUps, new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync(_filePath, json);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error saving follow-ups: {ex.Message}");
        }
    }
}