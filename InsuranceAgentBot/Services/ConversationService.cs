using InsuranceAgentBot.Models;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using Telegram.Bot.Types.ReplyMarkups;

namespace InsuranceAgentBot.Services;

public class ConversationService
{
    private readonly ILogger<ConversationService> _logger;
    private readonly ConcurrentDictionary<long, UserConversation> _conversations = new();

    public ConversationService(ILogger<ConversationService> logger)
    {
        _logger = logger;
    }

    public void StartConversation(long chatId, ConversationType type, string context = "")
    {
        var conversation = new UserConversation
        {
            ChatId = chatId,
            Type = type,
            Step = 0,
            StartTime = DateTime.UtcNow,
            Context = context,
            Data = new Dictionary<string, object>()
        };

        _conversations[chatId] = conversation;
        _logger.LogInformation("Started {Type} conversation for chat {ChatId}", type, chatId);
    }

    public UserConversation? GetConversation(long chatId)
    {
        return _conversations.TryGetValue(chatId, out var conversation) ? conversation : null;
    }

    public void UpdateConversationData(long chatId, string key, object value)
    {
        if (_conversations.TryGetValue(chatId, out var conversation))
        {
            conversation.Data[key] = value;
            conversation.LastUpdateTime = DateTime.UtcNow;
        }
    }

    public object? GetConversationData(long chatId, string key)
    {
        if (_conversations.TryGetValue(chatId, out var conversation))
        {
            return conversation.Data.TryGetValue(key, out var value) ? value : null;
        }
        return null;
    }

    public void SetConversationData(long chatId, string key, object? value)
    {
        if (_conversations.TryGetValue(chatId, out var conversation))
        {
            if (value == null)
            {
                conversation.Data.Remove(key);
            }
            else
            {
                conversation.Data[key] = value;
            }
            conversation.LastUpdateTime = DateTime.UtcNow;
        }
    }

    public void AdvanceConversation(long chatId)
    {
        if (_conversations.TryGetValue(chatId, out var conversation))
        {
            conversation.Step++;
            conversation.LastUpdateTime = DateTime.UtcNow;
        }
    }

    public void EndConversation(long chatId)
    {
        if (_conversations.TryRemove(chatId, out var conversation))
        {
            _logger.LogInformation("Ended {Type} conversation for chat {ChatId} after {Steps} steps", 
                conversation.Type, chatId, conversation.Step);
        }
    }

    public void CleanupExpiredConversations()
    {
        var expiredTime = DateTime.UtcNow.AddMinutes(-30); // 30 minute timeout
        var expiredChats = _conversations
            .Where(kv => kv.Value.LastUpdateTime < expiredTime)
            .Select(kv => kv.Key)
            .ToList();

        foreach (var chatId in expiredChats)
        {
            _conversations.TryRemove(chatId, out _);
        }

        if (expiredChats.Any())
        {
            _logger.LogInformation("Cleaned up {Count} expired conversations", expiredChats.Count);
        }
    }

    // Keyboard builders for different conversation types
    public static InlineKeyboardMarkup GetMainMenuKeyboard()
    {
        return GetLocalizedMainMenuKeyboard(LanguageService.SupportedLanguage.English);
    }

    public static InlineKeyboardMarkup GetLocalizedMainMenuKeyboard(LanguageService.SupportedLanguage language)
    {
        var content = LanguageService.GetLocalizedContent(language);
        
        return new InlineKeyboardMarkup(new[]
        {
            // === LEAD & CLIENT MANAGEMENT ===
            new[]
            {
                InlineKeyboardButton.WithCallbackData($"🎯 {content.LeadManagement}", "menu_leads"),
                InlineKeyboardButton.WithCallbackData($"🔍 {content.SearchClient}", "menu_search")
            },
            // === SALES & POLICIES ===
            new[]
            {
                InlineKeyboardButton.WithCallbackData($"💰 {content.GenerateQuote}", "menu_quote"),
                InlineKeyboardButton.WithCallbackData($"📊 Quote History", "menu_quote_history")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData($"�📋 {content.ManagePolicies}", "menu_policies")
            },
            // === CLAIMS & APPOINTMENTS ===
            new[]
            {
                InlineKeyboardButton.WithCallbackData($"🏥 {content.ProcessClaims}", "menu_claims"),
                InlineKeyboardButton.WithCallbackData($"📅 {content.ScheduleAppointment}", "menu_appointment")
            },
            // === FOLLOW-UPS & PERFORMANCE ===
            new[]
            {
                InlineKeyboardButton.WithCallbackData($"🔔 {content.Followups}", "menu_followups"),
                InlineKeyboardButton.WithCallbackData($"📊 {content.Performance}", "menu_performance")
            },
            // === TOOLS & RESOURCES ===
            new[]
            {
                InlineKeyboardButton.WithCallbackData($"🧠 {content.KnowledgeBase}", "menu_kb"),
                InlineKeyboardButton.WithCallbackData($"📱 {content.UploadDocument}", "menu_upload")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData($"🔗 {content.CRMStatus}", "menu_crm"),
                InlineKeyboardButton.WithCallbackData($"ℹ️ {content.HelpSupport}", "menu_help")
            },
            // === SETTINGS ===
            new[]
            {
                InlineKeyboardButton.WithCallbackData("⚙️ Settings", "menu_settings")
            }
        });
    }

    public static InlineKeyboardMarkup GetQuickActionsKeyboard()
    {
        // Return the same inline keyboard as main menu for consistency
        return GetMainMenuKeyboard();
    }

    public static ReplyKeyboardRemove RemoveReplyKeyboard()
    {
        return new ReplyKeyboardRemove();
    }

    public static InlineKeyboardMarkup GetYesNoKeyboard(string action)
    {
        return new InlineKeyboardMarkup(new[]
        {
            InlineKeyboardButton.WithCallbackData("✅ Yes", $"confirm_{action}_yes"),
            InlineKeyboardButton.WithCallbackData("❌ No", $"confirm_{action}_no")
        });
    }

    public static InlineKeyboardMarkup GetFollowUpOptionsKeyboard(string context)
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📅 3 Days", $"followup_{context}_3"),
                InlineKeyboardButton.WithCallbackData("📅 1 Week", $"followup_{context}_7")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📅 2 Weeks", $"followup_{context}_14"),
                InlineKeyboardButton.WithCallbackData("📅 1 Month", $"followup_{context}_30")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("⚙️ Custom", $"followup_{context}_custom"),
                InlineKeyboardButton.WithCallbackData("❌ Skip", "followup_skip")
            }
        });
    }

    public static InlineKeyboardMarkup GetPerformancePeriodKeyboard()
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📅 Today", "perf_today"),
                InlineKeyboardButton.WithCallbackData("📅 Yesterday", "perf_yesterday")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📅 This Week", "perf_week"),
                InlineKeyboardButton.WithCallbackData("📅 Last Week", "perf_lastweek")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📅 This Month", "perf_month"),
                InlineKeyboardButton.WithCallbackData("📅 Last Month", "perf_lastmonth")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📅 Last 7 Days", "perf_7days"),
                InlineKeyboardButton.WithCallbackData("📅 Last 30 Days", "perf_30days")
            }
        });
    }
}

public class UserConversation
{
    public long ChatId { get; set; }
    public ConversationType Type { get; set; }
    public int Step { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime LastUpdateTime { get; set; } = DateTime.UtcNow;
    public string Context { get; set; } = string.Empty;
    public Dictionary<string, object> Data { get; set; } = new();
}

public enum ConversationType
{
    AddLead,
    GenerateQuote,
    ScheduleAppointment,
    SearchClient,
    SetFollowUp,
    AskQuestion,
    CrmSync,
    CustomFollowUp,
    ManagePolicies,
    ProcessClaim,
    ViewPolicies,
    CreatePolicy,
    UpdatePolicy,
    FileClaim,
    UpdateClaim,
    SearchClaim,
    CheckClaimStatus,
    SearchLead,
    
    // Registration & Account Management
    MemberRegistration,
    MemberVerification,
    MemberProfileUpdate,
    MemberUnlinking,
    MemberAuthentication
}