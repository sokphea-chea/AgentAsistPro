using System.Collections.Concurrent;

namespace InsuranceAgentBot.Services;

/// <summary>
/// Service to prevent duplicate actions caused by multiple button clicks or slow network conditions
/// </summary>
public class ActionDeduplicationService
{
    private readonly ConcurrentDictionary<string, DateTime> _recentActions = new();
    private readonly TimeSpan _deduplicationWindow = TimeSpan.FromSeconds(3); // 3 seconds window
    private readonly ILogger<ActionDeduplicationService> _logger;
    private readonly Timer _cleanupTimer;

    public ActionDeduplicationService(ILogger<ActionDeduplicationService> logger)
    {
        _logger = logger;
        
        // Clean up old entries every 30 seconds
        _cleanupTimer = new Timer(CleanupOldEntries, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
    }

    /// <summary>
    /// Check if an action should be processed or if it's a duplicate
    /// </summary>
    /// <param name="userId">User ID performing the action</param>
    /// <param name="action">Action identifier (callback data or command)</param>
    /// <returns>True if action should be processed, False if it's a duplicate</returns>
    public bool ShouldProcessAction(long userId, string action)
    {
        var actionKey = $"{userId}:{action}";
        var now = DateTime.UtcNow;

        // Check if this action was recently performed
        if (_recentActions.TryGetValue(actionKey, out var lastActionTime))
        {
            var timeSinceLastAction = now - lastActionTime;
            
            if (timeSinceLastAction < _deduplicationWindow)
            {
                _logger.LogInformation("Duplicate action detected for user {UserId}, action {Action}. Last action was {TimeSince} ago", 
                    userId, action, timeSinceLastAction);
                return false; // Duplicate action, don't process
            }
        }

        // Record this action
        _recentActions[actionKey] = now;
        return true; // New action, should be processed
    }

    /// <summary>
    /// Get a unique action key for operations that create records
    /// </summary>
    /// <param name="userId">User ID</param>
    /// <param name="action">Action type</param>
    /// <param name="context">Additional context (e.g., lead ID, policy number)</param>
    /// <returns>Unique action key for this specific operation</returns>
    public string GetUniqueActionKey(long userId, string action, string? context = null)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var baseKey = context != null ? $"{action}_{context}" : action;
        return $"{userId}:{baseKey}:{timestamp}";
    }

    /// <summary>
    /// Check if a record creation action should be processed
    /// </summary>
    /// <param name="userId">User ID</param>
    /// <param name="recordType">Type of record being created (lead, policy, etc.)</param>
    /// <param name="recordData">Identifying data for the record</param>
    /// <returns>True if creation should proceed, False if it's a duplicate</returns>
    public bool ShouldCreateRecord(long userId, string recordType, string recordData)
    {
        var actionKey = $"{userId}:create_{recordType}:{recordData.GetHashCode()}";
        var now = DateTime.UtcNow;

        // Use longer window for record creation (10 seconds)
        var creationWindow = TimeSpan.FromSeconds(10);

        if (_recentActions.TryGetValue(actionKey, out var lastCreationTime))
        {
            var timeSinceLastCreation = now - lastCreationTime;
            
            if (timeSinceLastCreation < creationWindow)
            {
                _logger.LogWarning("Duplicate record creation attempt detected for user {UserId}, type {RecordType}. Last attempt was {TimeSince} ago", 
                    userId, recordType, timeSinceLastCreation);
                return false; // Duplicate creation attempt
            }
        }

        // Record this creation attempt
        _recentActions[actionKey] = now;
        return true; // Allow creation
    }

    /// <summary>
    /// Mark an action as completed (for long-running operations)
    /// </summary>
    /// <param name="userId">User ID</param>
    /// <param name="action">Action identifier</param>
    public void CompleteAction(long userId, string action)
    {
        var actionKey = $"{userId}:{action}";
        _recentActions.TryRemove(actionKey, out _);
        
        _logger.LogDebug("Action completed and removed from tracking: {ActionKey}", actionKey);
    }

    /// <summary>
    /// Clear all actions for a specific user (e.g., when they log out)
    /// </summary>
    /// <param name="userId">User ID to clear actions for</param>
    public void ClearUserActions(long userId)
    {
        var userPrefix = $"{userId}:";
        var keysToRemove = _recentActions.Keys.Where(k => k.StartsWith(userPrefix)).ToList();
        
        foreach (var key in keysToRemove)
        {
            _recentActions.TryRemove(key, out _);
        }
        
        _logger.LogInformation("Cleared {Count} actions for user {UserId}", keysToRemove.Count, userId);
    }

    /// <summary>
    /// Get statistics about current tracking
    /// </summary>
    /// <returns>Dictionary with tracking statistics</returns>
    public Dictionary<string, object> GetStatistics()
    {
        return new Dictionary<string, object>
        {
            { "TotalTrackedActions", _recentActions.Count },
            { "DeduplicationWindowSeconds", _deduplicationWindow.TotalSeconds },
            { "UniqueUsers", _recentActions.Keys.Select(k => k.Split(':')[0]).Distinct().Count() }
        };
    }

    private void CleanupOldEntries(object? state)
    {
        try
        {
            var cutoffTime = DateTime.UtcNow - TimeSpan.FromMinutes(5); // Remove entries older than 5 minutes
            var keysToRemove = new List<string>();

            foreach (var kvp in _recentActions)
            {
                if (kvp.Value < cutoffTime)
                {
                    keysToRemove.Add(kvp.Key);
                }
            }

            foreach (var key in keysToRemove)
            {
                _recentActions.TryRemove(key, out _);
            }

            if (keysToRemove.Count > 0)
            {
                _logger.LogDebug("Cleaned up {Count} old action entries", keysToRemove.Count);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during action deduplication cleanup");
        }
    }

    public void Dispose()
    {
        _cleanupTimer?.Dispose();
    }
}