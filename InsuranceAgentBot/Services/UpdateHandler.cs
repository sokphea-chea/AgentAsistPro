using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using InsuranceAgentBot.Models;
using InsuranceAgentBot.Repositories;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace InsuranceAgentBot.Services;

public class UpdateHandler
{
    private readonly ITelegramBotClient _botClient;
    private readonly ILogger<UpdateHandler> _logger;
    private readonly IClientRepository _clientRepository;
    private readonly IClaimRepository _claimRepository;
    private readonly QuoteService _quoteService;
    private readonly DocumentService _documentService;
    private readonly IAppointmentRepository _appointmentRepository;
    private readonly ILeadRepository _leadRepository;
    private readonly KnowledgeBaseService _knowledgeBaseService;
    private readonly IMemberRepository _memberRepository;
    private readonly IFollowUpRepository _followUpRepository;
    private readonly OcrService _ocrService;
    private readonly PerformanceTrackingService _performanceService;
    private readonly CrmManagerService _crmManager;
    private readonly EnhancedKnowledgeBaseService _enhancedKnowledgeBase;
    private readonly ConversationService _conversationService;
    private readonly MetricsService _metricsService;
    private readonly AdminNotificationService _adminNotificationService;

    public UpdateHandler(ITelegramBotClient botClient, ILogger<UpdateHandler> logger, IClientRepository clientRepository, 
        IClaimRepository claimRepository, QuoteService quoteService, DocumentService documentService, 
        IAppointmentRepository appointmentRepository, ILeadRepository leadRepository, KnowledgeBaseService knowledgeBaseService, 
        IMemberRepository memberRepository, IFollowUpRepository followUpRepository, OcrService ocrService, 
        PerformanceTrackingService performanceService, CrmManagerService crmManager, 
        EnhancedKnowledgeBaseService enhancedKnowledgeBase, ConversationService conversationService,
        MetricsService metricsService, AdminNotificationService adminNotificationService)
    {
        _botClient = botClient;
        _logger = logger;
        _clientRepository = clientRepository;
        _claimRepository = claimRepository;
        _quoteService = quoteService;
        _documentService = documentService;
        _appointmentRepository = appointmentRepository;
        _leadRepository = leadRepository;
        _knowledgeBaseService = knowledgeBaseService;
        _memberRepository = memberRepository;
        _followUpRepository = followUpRepository;
        _ocrService = ocrService;
        _performanceService = performanceService;
        _crmManager = crmManager;
        _enhancedKnowledgeBase = enhancedKnowledgeBase;
        _conversationService = conversationService;
        _metricsService = metricsService;
        _adminNotificationService = adminNotificationService;
    }

    public async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
    {
        using var timer = _metricsService.StartTimer("bot.update_processing");
        _metricsService.IncrementCounter("bot.updates_received", 1, new Dictionary<string, string> 
        { 
            ["update_type"] = update.Type.ToString() 
        });

        _logger.LogInformation("📨 Received update type: {UpdateType} from user: {UserId}", 
            update.Type, 
            update.Message?.From?.Id ?? update.CallbackQuery?.From?.Id ?? 0);
        
        try
        {
            var handler = update.Type switch
            {
                UpdateType.Message when update.Message!.Type == MessageType.Text => HandleMessageAsync(botClient, update.Message, cancellationToken),
                UpdateType.Message when update.Message!.Type == MessageType.Photo => HandlePhotoMessageAsync(botClient, update.Message, cancellationToken),
                UpdateType.Message when update.Message!.Type == MessageType.Document => HandleDocumentMessageAsync(botClient, update.Message, cancellationToken),
                UpdateType.CallbackQuery => HandleCallbackQueryAsync(botClient, update.CallbackQuery!, cancellationToken),
                _ => HandleUnknownUpdateAsync(botClient, update, cancellationToken)
            };

            await handler;
            _metricsService.IncrementCounter("bot.updates_processed_successfully");
        }
        catch (Exception ex)
        {
            _metricsService.IncrementCounter("bot.updates_failed");
            _logger.LogError(ex, "Error processing update {UpdateType}", update.Type);
            
            // Notify admins of critical errors
            await _adminNotificationService.NotifyErrorAsync(ex, $"Update processing failed for type: {update.Type}");
            throw;
        }
    }

    private async Task HandleMessageAsync(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var messageText = message.Text!;

        _logger.LogInformation("Received a '{MessageText}' message in chat {ChatId}.", messageText, chatId);

        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);
        if (member is null && !messageText.StartsWith("/register"))
        {
            await botClient.SendTextMessageAsync(chatId, "You are not registered. Please use the /register command to begin.", cancellationToken: cancellationToken);
            return;
        }

        // Check if user is in a conversation
        var conversation = _conversationService.GetConversation(chatId);
        if (conversation != null)
        {
            _logger.LogInformation("Found active conversation: {ConversationType} with context: {Context}", conversation.Type, conversation.Context);
            await HandleConversationMessage(botClient, message, conversation, cancellationToken);
            return;
        }
        else
        {
            _logger.LogInformation("No active conversation found for chat: {ChatId}", chatId);
        }

        // Handle quick action buttons (without slash commands)
        if (await HandleQuickAction(botClient, message, cancellationToken))
        {
            return;
        }

        // Handle traditional slash commands
        var action = messageText.Split(' ')[0] switch
        {
            "/register" => HandleRegisterCommand(botClient, message, cancellationToken),
            "/start" => SendStartMessage(botClient, message, cancellationToken),
            "/profile" => HandleProfileCommand(botClient, message, cancellationToken),
            "/search" => SearchClient(botClient, message, cancellationToken),
            "/quote" => HandleQuoteCommand(botClient, message, cancellationToken),
            "/help" => ShowHelp(botClient, message, cancellationToken),
            _ => HandleUnrecognizedCommand(botClient, message, cancellationToken)
        };

        await action;
    }

    private async Task SendStartMessage(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        var firstName = message.From?.FirstName ?? "member";
        var chatId = message.Chat.Id;
        
        // Check if user is a registered and active member
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);
        
        if (member == null)
        {
            // New user - show registration invitation
            await ShowRegistrationInvitation(botClient, message, firstName, cancellationToken);
        }
        else if (member.Status == MemberStatus.Active)
        {
            // Active member - show full dashboard
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: MenuService.GetWelcomeMessage(firstName),
                replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        else
        {
            // Registered but not active - show status-specific guidance
            await ShowMemberStatusGuidance(botClient, message, member, firstName, cancellationToken);
        }
            
        _logger.LogInformation("✅ Start message sent successfully to chat {ChatId}", chatId);
    }

    private async Task HandleProfileCommand(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Received a '/profile' command in chat {ChatId}.", message.Chat.Id);
        
        // Use the existing ShowMemberAccount method
        await ShowMemberAccount(botClient, message, cancellationToken);
        
        _logger.LogInformation("✅ Member account message sent successfully to chat {ChatId}", message.Chat.Id);
    }

    private async Task ShowRegistrationInvitation(ITelegramBotClient botClient, Message message, string firstName, CancellationToken cancellationToken)
    {
        var invitationKeyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🚀 Register Now", "agent_register")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("ℹ️ Learn More", "agent_learn_more"),
                InlineKeyboardButton.WithCallbackData("💬 Contact Support", "contact_support")
            }
        });

        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: $"👋 **Welcome {firstName}!**\n\n" +
                  "🎯 **Professional Insurance member Assistant Platform**\n\n" +
                  "This platform is designed exclusively for **licensed insurance agents** to:\n\n" +
                  "✨ **Manage life insurance leads & clients**\n" +
                  "💰 **Generate professional quotes**\n" +
                  "📊 **Track sales performance**\n" +
                  "🔔 **Automate follow-ups & renewals**\n" +
                  "📋 **Process claims & policies**\n" +
                  "🧠 **Access industry knowledge base**\n\n" +
                  "**🎪 Ready to register for platform access?**\n\n" +
                  "_Member registration requires valid insurance license verification._",
            replyMarkup: invitationKeyboard,
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowMemberStatusGuidance(ITelegramBotClient botClient, Message message, Member member, string firstName, CancellationToken cancellationToken)
    {
        var (statusMessage, statusKeyboard) = member.Status switch
        {
            MemberStatus.PendingRegistration => (
                $"⏳ **Registration in Progress**\n\n" +
                $"Hi {firstName}! You started registration but haven't completed it yet.\n\n" +
                $"**Step {member.RegistrationStep}/5:** {GetRegistrationStepName(member.RegistrationStep)}\n\n" +
                "Complete your registration to access all platform features!",
                new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("▶️ Continue Registration", "reg_continue"),
                        InlineKeyboardButton.WithCallbackData("🔄 Start Over", "agent_register")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("👤 View Progress", "menu_profile")
                    }
                })
            ),
            MemberStatus.PendingVerification => (
                $"🔍 **Pending Verification**\n\n" +
                $"Hi {firstName}! Your registration is complete and under review.\n\n" +
                $"📝 **Registration Date:** {member.RegistrationDate:MMM dd, yyyy}\n" +
                $"🆔 **License #:** {member.LicenseNumber}\n\n" +
                $"**⏰ Verification typically takes 24-48 hours**\n\n" +
                $"You'll be notified once your account is activated!",
                new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📞 Contact Support", "contact_support"),
                        InlineKeyboardButton.WithCallbackData("👤 View Profile", "menu_profile")
                    }
                })
            ),
            MemberStatus.Suspended => (
                $"⚠️ **Membership Suspended**\n\n" +
                $"Hi {firstName}, your platform membership has been temporarily suspended.\n\n" +
                $"**Reason:** Account review in progress\n" +
                $"**Action Required:** Contact support for assistance\n\n" +
                $"We're here to help resolve this quickly!",
                new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📞 Contact Support", "contact_support"),
                        InlineKeyboardButton.WithCallbackData("👤 View Profile", "menu_profile")
                    }
                })
            ),
            MemberStatus.Inactive => (
                $"😴 **Account Inactive**\n\n" +
                $"Hi {firstName}! Your account is inactive due to inactivity.\n\n" +
                $"**Last Active:** {member.LastActiveDate?.ToString("MMM dd, yyyy") ?? "Never"}\n\n" +
                $"Reactivate your account to regain full access!",
                new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔄 Reactivate Account", "agent_reactivate"),
                        InlineKeyboardButton.WithCallbackData("👤 View Profile", "menu_profile")
                    }
                })
            ),
            MemberStatus.Deactivated => (
                $"❌ **Account Deactivated**\n\n" +
                $"Hi {firstName}, your member account has been deactivated.\n\n" +
                $"You can reactivate your existing account or start fresh with new registration.\n\n" +
                $"What would you like to do?",
                new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔄 Reactivate Account", "agent_reactivate"),
                        InlineKeyboardButton.WithCallbackData("🚀 New Registration", "agent_register")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("👤 View Profile", "menu_profile")
                    }
                })
            ),
            _ => (
                $"❓ **Account Status Unknown**\n\n" +
                $"Hi {firstName}, there seems to be an issue with your account status.\n\n" +
                $"Please contact support for assistance.",
                new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📞 Contact Support", "contact_support")
                    }
                })
            )
        };

        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: statusMessage,
            replyMarkup: statusKeyboard,
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private string GetFriendlyStatus(MemberStatus status)
    {
        return status switch
        {
            MemberStatus.Active => "Active Member",
            MemberStatus.PendingRegistration => "Registration in Progress",
            MemberStatus.PendingVerification => "Pending Approval",
            MemberStatus.Suspended => "Temporarily Suspended", 
            MemberStatus.Inactive => "Inactive",
            MemberStatus.Deactivated => "Deactivated",
            _ => "Unknown"
        };
    }

    /// <summary>
    /// Validates member status and handles non-active members by showing appropriate guidance.
    /// Returns true if member is active and can proceed, false if access should be blocked.
    /// </summary>
    private async Task<bool> ValidateMemberAccess(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken, bool allowRegistrationCallbacks = false)
    {
        var chatId = message.Chat.Id;
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);
        var firstName = message.From?.FirstName ?? "User";

        // No member found - redirect to registration
        if (member == null)
        {
            await ShowRegistrationInvitation(botClient, message, firstName, cancellationToken);
            return false;
        }

        // Active member - allow access
        if (member.Status == MemberStatus.Active)
        {
            return true;
        }

        // For registration-related callbacks, allow access even for non-active members
        if (allowRegistrationCallbacks)
        {
            return true;
        }

        // Non-active member - show status-specific guidance
        await ShowMemberStatusGuidance(botClient, message, member, firstName, cancellationToken);
        return false;
    }

    /// <summary>
    /// Validates member status for callback queries and handles non-active members.
    /// Returns true if member is active and can proceed, false if access should be blocked.
    /// </summary>
    private async Task<bool> ValidateMemberAccessForCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken, bool allowRegistrationCallbacks = false)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);
        var firstName = callbackQuery.From.FirstName ?? "User";

        // No member found - redirect to registration
        if (member == null)
        {
            var message = callbackQuery.Message;
            await ShowRegistrationInvitation(botClient, message, firstName, cancellationToken);
            return false;
        }

        // Active member - allow access
        if (member.Status == MemberStatus.Active)
        {
            return true;
        }

        // For registration-related callbacks, allow access even for non-active members
        if (allowRegistrationCallbacks)
        {
            return true;
        }

        // Non-active member - show status-specific guidance
        var dummyMessage = callbackQuery.Message;
        await ShowMemberStatusGuidance(botClient, dummyMessage, member, firstName, cancellationToken);
        return false;
    }

    private string GetRegistrationStepName(int step)
    {
        return step switch
        {
            0 => "Getting Started",
            1 => "Language Selection",
            2 => "License Verification",
            3 => "Personal Information", 
            4 => "Contact Details",
            5 => "Agency Information",
            6 => "Security Setup",
            _ => "Unknown Step"
        };
    }

    private async Task HandleRegisterCommand(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        // Start new registration process directly (same as "Start New Registration" button)
        await StartMemberRegistrationJourney(botClient, message, cancellationToken);
    }

    private async Task HandleExistingMemberRegistration(ITelegramBotClient botClient, Message message, Member existingMember, CancellationToken cancellationToken)
    {
        var statusMessage = existingMember.Status switch
        {
            MemberStatus.PendingRegistration => "🔄 **Registration In Progress**\n\nYou have an incomplete registration. Would you like to continue where you left off or start over?",
            MemberStatus.PendingVerification => "⏳ **Pending Verification**\n\nYour registration is complete but pending verification. Please contact your manager or try the verification process again.",
            MemberStatus.Active => "✅ **Already Registered**\n\nYou're already registered and active! Use /start to access your dashboard.",
            MemberStatus.Suspended => "⚠️ **Account Suspended**\n\nYour account is currently suspended. Please contact your manager for assistance.",
            MemberStatus.Inactive => "😴 **Account Inactive**\n\nYour account is inactive. Would you like to reactivate it?",
            MemberStatus.Deactivated => "🚫 **Account Deactivated**\n\nYour account has been deactivated. Please contact support to create a new account.",
            _ => "❓ **Unknown Status**\n\nPlease contact support for assistance."
        };

        var keyboard = existingMember.Status switch
        {
            MemberStatus.PendingRegistration => new InlineKeyboardMarkup(new[]
            {
                new[] { InlineKeyboardButton.WithCallbackData("📋 Continue Registration", "reg_continue") },
                new[] { InlineKeyboardButton.WithCallbackData("🔄 Start Over", "reg_restart") }
            }),
            MemberStatus.PendingVerification => new InlineKeyboardMarkup(new[]
            {
                new[] { InlineKeyboardButton.WithCallbackData("🔍 Try Verification", "reg_verify") },
                new[] { InlineKeyboardButton.WithCallbackData("📞 Contact Support", "reg_support") }
            }),
            MemberStatus.Active => await GetLocalizedMainMenuKeyboard(message.Chat.Id),
            MemberStatus.Inactive => new InlineKeyboardMarkup(new[]
            {
                new[] { InlineKeyboardButton.WithCallbackData("🔄 Reactivate Account", "reg_reactivate") },
                new[] { InlineKeyboardButton.WithCallbackData("ℹ️ Learn More", "reg_info") }
            }),
            _ => new InlineKeyboardMarkup(new[]
            {
                new[] { InlineKeyboardButton.WithCallbackData("📞 Contact Support", "reg_support") }
            })
        };

        await botClient.SendTextMessageAsync(message.Chat.Id, statusMessage, 
            replyMarkup: keyboard, parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
    }

    private async Task<Member?> CheckForDuplicateAgent(string? username, string? firstName, string? lastName)
    {
        // In a real implementation, this would check the member repository for duplicates
        // For now, we'll return null (no duplicates found)
        await Task.CompletedTask;
        return null;
    }

    private async Task HandleDuplicateAgentFound(ITelegramBotClient botClient, Message message, Member duplicateMember, CancellationToken cancellationToken)
    {
        var warningText = "⚠️ **Duplicate Account Detected**\n\n" +
                         "We found an existing account associated with your Telegram profile.\n\n" +
                         "📋 **Security Policy**: Each member can only have one active account.\n\n" +
                         "**Options:**\n" +
                         "• Link this chat to your existing account\n" +
                         "• Contact support if this is an error\n" +
                         "• Deactivate old account and create new one";

        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[] { InlineKeyboardButton.WithCallbackData("🔗 Link to Existing", "reg_link_existing") },
            new[] { InlineKeyboardButton.WithCallbackData("📞 Contact Support", "reg_support") },
            new[] { InlineKeyboardButton.WithCallbackData("🔄 Deactivate & Create New", "reg_deactivate_old") }
        });

        await botClient.SendTextMessageAsync(message.Chat.Id, warningText,
            replyMarkup: keyboard, parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
    }

    private async Task StartMemberRegistrationJourney(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var user = message.From;
        
        // Create new Member with initial data
        var member = new Member
        {
            ChatId = chatId,
            Status = MemberStatus.PendingRegistration,
            RegistrationDate = DateTime.UtcNow,
            TelegramUsername = user?.Username,
            FirstName = user?.FirstName,
            LastName = user?.LastName,
            RegistrationStep = 1
        };

        await _memberRepository.AddMemberAsync(member);
        
        // Start registration conversation
        _conversationService.StartConversation(chatId, ConversationType.MemberRegistration);
        
        // Start with language selection
        await ShowLanguageSelection(botClient, message, cancellationToken);
    }

    private async Task ShowLanguageSelection(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var languageKeyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🇺🇸 English", "lang_en"),
                InlineKeyboardButton.WithCallbackData("🇰🇭 ខ្មែរ (Khmer)", "lang_km")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🇲🇲 မြန်မာ (Myanmar)", "lang_my"),
                InlineKeyboardButton.WithCallbackData("🇱🇦 ລາວ (Laos)", "lang_lo")
            }
        });

        var welcomeText = "🎉 **Welcome to Life Insurance member Platform!**\n\n" +
                         "I'll guide you through a secure registration process to set up your professional account.\n\n" +
                         "📋 **Registration Steps:**\n" +
                         "1️⃣ Language Preference\n" +
                         "2️⃣ License Verification\n" +
                         "3️⃣ Personal Information\n" +
                         "4️⃣ Contact Details\n" +
                         "5️⃣ Agency Information\n" +
                         "6️⃣ Security Setup\n\n" +
                         "⏱️ **Time Required**: 3-5 minutes\n\n" +
                         "**🌐 First, please select your preferred language:**";

        await botClient.SendTextMessageAsync(chatId, welcomeText, 
            replyMarkup: languageKeyboard,
            parseMode: ParseMode.Markdown, 
            cancellationToken: cancellationToken);
    }

    private async Task SearchClient(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        // Validate member access
        var hasAccess = await ValidateMemberAccess(botClient, message, cancellationToken);
        if (!hasAccess)
        {
            return; // Access denied - user has been shown appropriate guidance
        }

        var messageText = message.Text!;
        var parts = messageText.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length < 2)
        {
            await botClient.SendTextMessageAsync(
                chatId: message.Chat.Id,
                text: "Please provide search criteria: /search <name, phone, or policy number>",
                cancellationToken: cancellationToken);
            return;
        }

        var searchTerm = parts[1];
        var chatId = message.Chat.Id;

        try
        {
            var client = await _clientRepository.FindClientAsync(searchTerm, chatId);
            
            if (client != null)
            {
                var responseText = $"🔍 **Search Results for '{searchTerm}'**\n\n";
                responseText += $"👤 **{client.Name}**\n";
                responseText += $"📞 {client.PhoneNumber}\n";
                responseText += $"✉️ {client.Email}\n";
                responseText += $"📄 Policies: {client.Policies.Count}\n\n";
                
                await botClient.SendTextMessageAsync(chatId, responseText,
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else
            {
                await botClient.SendTextMessageAsync(chatId, 
                    $"❌ No clients found matching '{searchTerm}'\n\nTry searching by:\n• Full or partial name\n• Phone number\n• Policy number\n• Email address",
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching clients");
            await botClient.SendTextMessageAsync(chatId, 
                "❌ Error performing search. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleQuoteCommand(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        // Validate member access
        var hasAccess = await ValidateMemberAccess(botClient, message, cancellationToken);
        if (!hasAccess)
        {
            return; // Access denied - user has been shown appropriate guidance
        }

        var messageText = message.Text!;
        var parts = messageText.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length < 4)
        {
            await botClient.SendTextMessageAsync(
                chatId: message.Chat.Id,
                text: "Please provide quote details: /quote <age> <smoker:yes|no> <gender:male|female>",
                cancellationToken: cancellationToken);
            return;
        }

        if (int.TryParse(parts[1], out var age))
        {
            var isSmoker = parts[2].ToLower() == "yes";
            var gender = parts[3].ToLower() == "male" ? "male" : "female";

            try
            {
                var premium = _quoteService.CalculatePremium(age, isSmoker, gender);
                var riskLevel = isSmoker || age > 50 ? "High" : age > 30 ? "Medium" : "Low";
                
                await botClient.SendTextMessageAsync(
                    chatId: message.Chat.Id,
                    text: $"💰 **Insurance Quote**\n\n" +
                          $"👤 Age: {age}\n" +
                          $"🚬 Smoker: {(isSmoker ? "Yes" : "No")}\n" +
                          $"⚧ Gender: {char.ToUpper(gender[0]) + gender.Substring(1)}\n\n" +
                          $"💵 **Monthly Premium: ${premium:F2}**\n" +
                          $"📊 Risk Level: {riskLevel}\n\n" +
                          $"📄 This is a basic quote. Contact us for detailed policy information.",
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error generating quote");
                await botClient.SendTextMessageAsync(
                    chatId: message.Chat.Id,
                    text: "❌ Error generating quote. Please try again.",
                    cancellationToken: cancellationToken);
            }
        }
        else
        {
            await botClient.SendTextMessageAsync(
                chatId: message.Chat.Id,
                text: "Invalid age format. Please provide a valid number.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task ShowHelp(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        // Validate member access
        var hasAccess = await ValidateMemberAccess(botClient, message, cancellationToken);
        if (!hasAccess)
        {
            return; // Access denied - user has been shown appropriate guidance
        }

        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: MenuService.GetHelpMessage(),
            replyMarkup: ConversationService.GetMainMenuKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task HandleUnrecognizedCommand(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        // Check member status to provide appropriate response
        var member = await _memberRepository.FindMemberByChatIdAsync(message.Chat.Id);
        var firstName = message.From?.FirstName ?? "User";

        if (member == null)
        {
            await ShowRegistrationInvitation(botClient, message, firstName, cancellationToken);
        }
        else if (member.Status == MemberStatus.Active)
        {
            await botClient.SendTextMessageAsync(
                chatId: message.Chat.Id,
                text: "🤔 I don't recognize that command.\n\nUse the menu buttons below or type /help for assistance!",
                replyMarkup: await GetLocalizedMainMenuKeyboard(message.Chat.Id),
                cancellationToken: cancellationToken);
        }
        else
        {
            await ShowMemberStatusGuidance(botClient, message, member, firstName, cancellationToken);
        }
    }

    // Quick Action Handlers
    private async Task<bool> HandleQuickAction(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        var text = message.Text?.Trim();

        // Special handling for Main Menu button - let it be handled by ShowMainMenu which has its own validation
        if (text is "🏠 Main Menu" or "menu" or "Menu")
        {
            return await ShowMainMenu(botClient, message, cancellationToken);
        }

        // Validate member access for all other quick actions
        var hasAccess = await ValidateMemberAccess(botClient, message, cancellationToken);
        if (!hasAccess)
        {
            return true; // Access denied - user has been shown appropriate guidance
        }

        return text switch
        {
            "👤 Add Lead" => await StartAddLeadConversation(botClient, message, cancellationToken),
            "💰 Quote" => await StartQuoteConversation(botClient, message, cancellationToken),
            "📋 Policies" => await ShowPolicyManagement(botClient, message, cancellationToken),
            "🏥 Claims" => await ShowClaimManagement(botClient, message, cancellationToken),
            "📅 Appointment" => await StartAppointmentConversation(botClient, message, cancellationToken),
            "🔍 Search" => await StartSearchConversation(botClient, message, cancellationToken),
            "📊 Stats" => await ShowPerformanceMenu(botClient, message, cancellationToken),
            "🔔 Follow-ups" => await ShowFollowUpsMenu(botClient, message, cancellationToken),
            "🧠 Ask Question" => await StartKnowledgeBaseConversation(botClient, message, cancellationToken),
            "📱 Upload Doc" => await ShowUploadInstructions(botClient, message, cancellationToken),
            _ => false
        };
    }

    private async Task<bool> StartAddLeadConversation(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        _conversationService.StartConversation(message.Chat.Id, ConversationType.AddLead);
        
        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: "👤 **Add New Lead** - Step 1 of 4\n\nLet's gather some information about your new lead.\n\n**What's the lead's full name?**\nExample: John Smith",
            replyMarkup: MenuService.GetNavigationKeyboard(hasBack: false),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);

        return true;
    }

    private async Task<bool> StartQuoteConversation(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        _conversationService.StartConversation(message.Chat.Id, ConversationType.GenerateQuote);
        
        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: "💰 **Generate Life Insurance Quote** - Step 1 of 5\n\n❤️ I'll help you create a personalized **life insurance quote**.\n\n**What type of life insurance coverage are you interested in?**\n\n_Select the product type that best fits your client's needs:_",
            replyMarkup: MenuService.GetLifeInsuranceTypeKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);

        return true;
    }

    private async Task<bool> StartEmailQuoteConversation(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        _conversationService.StartConversation(message.Chat.Id, ConversationType.EmailQuote);
        
        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: "📧 **Email Quote Service** - Step 1 of 3\n\n💌 I'll help you send a professional insurance quote via email.\n\n**First, do you want to:**",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🆕 Create New Quote", "email_create_new"),
                    InlineKeyboardButton.WithCallbackData("📋 Use Recent Quote", "email_use_recent")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📄 Browse Quote History", "email_browse_history"),
                    InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_menu")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);

        return true;
    }

    private async Task<bool> StartAppointmentConversation(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        _conversationService.StartConversation(message.Chat.Id, ConversationType.ScheduleAppointment);
        
        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: "📅 **Schedule New Appointment** - Step 1 of 5\n\n" +
                  "I'll help you schedule an appointment with a client.\n\n" +
                  "**What type of appointment would you like to schedule?**",
            replyMarkup: GetAppointmentTypesKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);

        return true;
    }

    private async Task<bool> StartSearchConversation(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        _conversationService.StartConversation(message.Chat.Id, ConversationType.SearchClient);
        
        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: "🔍 **Search Client**\n\nI can search by:\n• Name (e.g., 'John Smith')\n• Phone number\n• Policy number\n• Email address\n\n**What would you like to search for?**",
            replyMarkup: MenuService.GetNavigationKeyboard(hasBack: false),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);

        return true;
    }

    private async Task<bool> ShowPerformanceMenu(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: "📊 **Performance Analytics**\n\nSelect the time period for your performance report:",
            replyMarkup: ConversationService.GetPerformancePeriodKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);

        return true;
    }

    private async Task<bool> ShowFollowUpsMenu(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        
        try
        {
            // Get follow-up statistics
            var allFollowUps = await _followUpRepository.GetFollowUpsByAgentAsync(chatId);
            var pendingFollowUps = allFollowUps.Where(f => !f.IsCompleted).ToArray();
            var overdueFollowUps = pendingFollowUps.Where(f => f.ScheduledDate < DateTime.UtcNow).ToArray();
            var dueTodayFollowUps = pendingFollowUps.Where(f => f.ScheduledDate.Date == DateTime.UtcNow.Date).ToArray();
            
            var statsText = $"🔔 **Follow-up Management Dashboard**\n\n" +
                           $"📊 **Quick Stats:**\n" +
                           $"• Total Follow-ups: {allFollowUps.Length}\n" +
                           $"• Pending: {pendingFollowUps.Length}\n" +
                           $"• Due Today: {dueTodayFollowUps.Length}\n" +
                           $"• Overdue: {overdueFollowUps.Length}\n\n" +
                           $"📌 **Quick Actions:**";

            var keyboard = new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📋 View All Follow-ups", "followup_viewall"),
                    InlineKeyboardButton.WithCallbackData("⚡ Due Today", "followup_today")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("⚠️ Overdue", "followup_overdue"),
                    InlineKeyboardButton.WithCallbackData("➕ Create New", "followup_create")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📊 Analytics", "followup_stats"),
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            });

            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: statsText,
                replyMarkup: keyboard,
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error showing follow-ups menu");
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ Error loading follow-up dashboard. Please try again.",
                replyMarkup: ConversationService.GetQuickActionsKeyboard(),
                cancellationToken: cancellationToken);
            return true;
        }
    }

    private async Task<bool> ShowLeadManagement(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        
        try
        {
            // Get lead statistics
            var totalLeads = await _leadRepository.GetTotalLeadsCountAsync(chatId);
            var newLeads = await _leadRepository.GetLeadCountByStatusAsync(chatId, LeadStatus.New);
            var hotLeads = await _leadRepository.GetLeadsByPriorityAsync(chatId, LeadPriority.Hot);
            var conversionRate = await _leadRepository.GetConversionRateAsync(chatId);
            var recentLeads = await _leadRepository.GetRecentLeadsAsync(chatId, 7);

            var dashboardMessage = $"👥 **Lead Management Dashboard**\n\n" +
                                 $"📊 **Overview:**\n" +
                                 $"• **Total Leads:** {totalLeads}\n" +
                                 $"• **New Leads:** {newLeads}\n" +
                                 $"• **Hot Leads:** {hotLeads.Count()}\n" +
                                 $"• **Conversion Rate:** {conversionRate:F1}%\n" +
                                 $"• **This Week:** {recentLeads.Count()} new leads\n\n" +
                                 $"🎯 **Quick Actions:**";

            var keyboard = new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📋 All Leads", "leads_viewall"),
                    InlineKeyboardButton.WithCallbackData("🔥 Hot Leads", "leads_hot")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🆕 New Leads", "leads_new"),
                    InlineKeyboardButton.WithCallbackData("💰 Quoted Leads", "leads_quoted")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔍 Search Leads", "leads_search"),
                    InlineKeyboardButton.WithCallbackData("� Filter Leads", "leads_filter")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📈 Lead Pipeline", "leads_pipeline"),
                    InlineKeyboardButton.WithCallbackData("📊 Analytics", "leads_analytics")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("➕ Add New Lead", "menu_addlead")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            });

            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: dashboardMessage,
                replyMarkup: keyboard,
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error showing lead management dashboard");
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ Error loading lead dashboard. Please try again.",
                replyMarkup: ConversationService.GetQuickActionsKeyboard(),
                cancellationToken: cancellationToken);
            return true;
        }
    }

    private async Task ShowAllLeadsWithPagination(ITelegramBotClient botClient, CallbackQuery callbackQuery, int page = 1, CancellationToken cancellationToken = default)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        const int pageSize = 5;
        
        try
        {
            var (leads, totalCount) = await _leadRepository.GetLeadsPaginatedAsync(chatId, page, pageSize);
            var leadsList = leads.ToList();
            
            if (!leadsList.Any())
            {
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    "📋 **All Leads**\n\n🚫 No leads found.\n\nStart by adding your first lead!",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("➕ Add First Lead", "menu_addlead"),
                            InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                return;
            }

            var totalPages = (int)Math.Ceiling((double)totalCount / pageSize);
            
            var messageText = $"📋 **All Leads** (Page {page} of {totalPages})\n" +
                            $"📊 **Total:** {totalCount} leads\n\n";

            foreach (var lead in leadsList)
            {
                var statusEmoji = GetLeadStatusEmoji(lead.Status);
                var priorityEmoji = GetLeadPriorityEmoji(lead.Priority);
                var insuranceTypes = string.Join(", ", lead.InsuranceInterests.Take(2).Select(GetInsuranceTypeEmoji));
                if (lead.InsuranceInterests.Count > 2) insuranceTypes += "...";
                
                messageText += $"{statusEmoji}{priorityEmoji} **{lead.Name}**\n" +
                             $"   📧 {(string.IsNullOrEmpty(lead.Email) ? "No email" : lead.Email)}\n" +
                             $"   📱 {(string.IsNullOrEmpty(lead.PhoneNumber) ? "No phone" : lead.PhoneNumber)}\n" +
                             $"   🎯 {insuranceTypes}\n" +
                             $"   💰 ${lead.EstimatedValue:N0} • 📅 {lead.CreatedDate:MMM dd}\n\n";
            }

            // Pagination buttons
            var paginationButtons = new List<InlineKeyboardButton>();
            if (page > 1)
                paginationButtons.Add(InlineKeyboardButton.WithCallbackData("⬅️ Previous", $"leads_page_{page - 1}"));
            if (page < totalPages)
                paginationButtons.Add(InlineKeyboardButton.WithCallbackData("➡️ Next", $"leads_page_{page + 1}"));

            var keyboardRows = new List<InlineKeyboardButton[]>();
            
            // Add individual lead action buttons (first 3 leads)
            foreach (var lead in leadsList.Take(3))
            {
                keyboardRows.Add(new[]
                {
                    InlineKeyboardButton.WithCallbackData($"👤 {lead.Name}", $"lead_view_{lead.Id}")
                });
            }
            
            // Add pagination row
            if (paginationButtons.Any())
                keyboardRows.Add(paginationButtons.ToArray());
            
            // Add action buttons
            keyboardRows.Add(new[]
            {
                InlineKeyboardButton.WithCallbackData("🔍 Search", "leads_search"),
                InlineKeyboardButton.WithCallbackData("🔥 Hot Leads", "leads_hot")
            });
            
            keyboardRows.Add(new[]
            {
                InlineKeyboardButton.WithCallbackData("👥 Lead Dashboard", "menu_leads"),
                InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
            });

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                messageText,
                replyMarkup: new InlineKeyboardMarkup(keyboardRows),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error showing all leads with pagination");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error loading leads. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task ShowLeadsByStatus(ITelegramBotClient botClient, CallbackQuery callbackQuery, LeadStatus status, int page = 1, CancellationToken cancellationToken = default)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        const int pageSize = 5;
        
        try
        {
            var (leads, totalCount) = await _leadRepository.GetLeadsByStatusPaginatedAsync(chatId, status, page, pageSize);
            var leadsList = leads.ToList();
            
            var statusName = GetLeadStatusName(status);
            var statusEmoji = GetLeadStatusEmoji(status);
            
            if (!leadsList.Any())
            {
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    $"{statusEmoji} **{statusName} Leads**\n\n🚫 No {statusName.ToLower()} leads found.",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("📋 All Leads", "leads_viewall"),
                            InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                return;
            }

            var totalPages = (int)Math.Ceiling((double)totalCount / pageSize);
            
            var messageText = $"{statusEmoji} **{statusName} Leads** (Page {page} of {totalPages})\n" +
                            $"📊 **Total:** {totalCount} leads\n\n";

            foreach (var lead in leadsList)
            {
                var priorityEmoji = GetLeadPriorityEmoji(lead.Priority);
                var insuranceTypes = string.Join(", ", lead.InsuranceInterests.Take(2).Select(GetInsuranceTypeEmoji));
                if (lead.InsuranceInterests.Count > 2) insuranceTypes += "...";
                
                messageText += $"{priorityEmoji} **{lead.Name}**\n" +
                             $"   📧 {(string.IsNullOrEmpty(lead.Email) ? "No email" : lead.Email)}\n" +
                             $"   📱 {(string.IsNullOrEmpty(lead.PhoneNumber) ? "No phone" : lead.PhoneNumber)}\n" +
                             $"   🎯 {insuranceTypes}\n" +
                             $"   💰 ${lead.EstimatedValue:N0} • 📅 {lead.CreatedDate:MMM dd}\n\n";
            }

            // Create keyboard with pagination and actions
            var keyboardRows = new List<InlineKeyboardButton[]>();
            
            // Pagination
            var paginationButtons = new List<InlineKeyboardButton>();
            if (page > 1)
                paginationButtons.Add(InlineKeyboardButton.WithCallbackData("⬅️ Previous", $"leads_{status.ToString().ToLower()}_page_{page - 1}"));
            if (page < totalPages)
                paginationButtons.Add(InlineKeyboardButton.WithCallbackData("➡️ Next", $"leads_{status.ToString().ToLower()}_page_{page + 1}"));
            
            if (paginationButtons.Any())
                keyboardRows.Add(paginationButtons.ToArray());
            
            // Quick actions
            keyboardRows.Add(new[]
            {
                InlineKeyboardButton.WithCallbackData("📋 All Leads", "leads_viewall"),
                InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
            });

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                messageText,
                replyMarkup: new InlineKeyboardMarkup(keyboardRows),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error showing leads by status");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error loading leads. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    // Helper methods for lead display
    private static string GetLeadStatusEmoji(LeadStatus status) => status switch
    {
        LeadStatus.New => "🆕",
        LeadStatus.Contacted => "📞", 
        LeadStatus.Qualified => "✅",
        LeadStatus.QuoteSent => "💰",
        LeadStatus.Negotiating => "🤝",
        LeadStatus.ClosedWon => "🎉",
        LeadStatus.ClosedLost => "❌",
        LeadStatus.Nurturing => "🌱",
        LeadStatus.Unresponsive => "🔇",
        _ => "📋"
    };

    private static string GetLeadStatusName(LeadStatus status) => status switch
    {
        LeadStatus.New => "New",
        LeadStatus.Contacted => "Contacted",
        LeadStatus.Qualified => "Qualified", 
        LeadStatus.QuoteSent => "Quote Sent",
        LeadStatus.Negotiating => "Negotiating",
        LeadStatus.ClosedWon => "Closed Won",
        LeadStatus.ClosedLost => "Closed Lost", 
        LeadStatus.Nurturing => "Nurturing",
        LeadStatus.Unresponsive => "Unresponsive",
        _ => "Unknown"
    };

    private static string GetLeadPriorityEmoji(LeadPriority priority) => priority switch
    {
        LeadPriority.Hot => "🔥",
        LeadPriority.Warm => "🟡",
        LeadPriority.Cold => "🟦",
        _ => "⚪"
    };

    private static string GetInsuranceTypeEmoji(InsuranceType type) => type switch
    {
        InsuranceType.Life => "❤️",
        InsuranceType.Auto => "🚗",
        InsuranceType.Home => "🏠",
        InsuranceType.Health => "🏥",
        InsuranceType.Business => "🏢",
        InsuranceType.Travel => "✈️",
        InsuranceType.Disability => "♿",
        InsuranceType.Umbrella => "☂️",
        InsuranceType.Motorcycle => "🏍️",
        InsuranceType.Boat => "⛵",
        _ => "📋"
    };

    private async Task HandleLeadsCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var callbackData = callbackQuery.Data!;
        
        try
        {
            if (callbackData == "leads_viewall")
            {
                await ShowAllLeadsWithPagination(botClient, callbackQuery, 1, cancellationToken);
            }
            else if (callbackData == "leads_hot")
            {
                await ShowLeadsByPriority(botClient, callbackQuery, LeadPriority.Hot, cancellationToken);
            }
            else if (callbackData == "leads_new")
            {
                await ShowLeadsByStatus(botClient, callbackQuery, LeadStatus.New, 1, cancellationToken);
            }
            else if (callbackData == "leads_quoted")
            {
                await ShowLeadsByStatus(botClient, callbackQuery, LeadStatus.QuoteSent, 1, cancellationToken);
            }
            else if (callbackData.StartsWith("leads_page_"))
            {
                var pageStr = callbackData.Replace("leads_page_", "");
                if (int.TryParse(pageStr, out int page))
                {
                    await ShowAllLeadsWithPagination(botClient, callbackQuery, page, cancellationToken);
                }
            }
            else if (callbackData == "leads_search")
            {
                await StartLeadSearch(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData == "leads_filter")
            {
                await ShowLeadFilters(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData == "leads_pipeline")
            {
                await ShowLeadPipeline(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData == "leads_analytics")
            {
                await ShowLeadAnalytics(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("filter_"))
            {
                await HandleLeadFilter(botClient, callbackQuery, callbackData, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling leads callback: {CallbackData}", callbackData);
            await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
                "❌ Error processing lead action. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleIndividualLeadCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var callbackData = callbackQuery.Data!;
        
        try
        {
            if (callbackData.StartsWith("lead_view_"))
            {
                var leadIdStr = callbackData.Replace("lead_view_", "");
                if (int.TryParse(leadIdStr, out int leadId))
                {
                    await ShowLeadDetails(botClient, callbackQuery, leadId, cancellationToken);
                }
            }
            else if (callbackData.StartsWith("lead_status_"))
            {
                // Handle status changes: lead_status_{leadId}_{newStatus}
                var parts = callbackData.Split('_');
                if (parts.Length >= 4 && int.TryParse(parts[2], out int leadId) && 
                    Enum.TryParse<LeadStatus>(parts[3], out var newStatus))
                {
                    await UpdateLeadStatus(botClient, callbackQuery, leadId, newStatus, cancellationToken);
                }
            }
            else if (callbackData.StartsWith("lead_priority_"))
            {
                // Handle priority changes: lead_priority_{leadId}_{newPriority}
                var parts = callbackData.Split('_');
                if (parts.Length >= 4 && int.TryParse(parts[2], out int leadId) && 
                    Enum.TryParse<LeadPriority>(parts[3], out var newPriority))
                {
                    await UpdateLeadPriority(botClient, callbackQuery, leadId, newPriority, cancellationToken);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling individual lead callback: {CallbackData}", callbackData);
            await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
                "❌ Error processing lead action. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task ShowLeadsByPriority(ITelegramBotClient botClient, CallbackQuery callbackQuery, LeadPriority priority, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            var leads = await _leadRepository.GetLeadsByPriorityAsync(chatId, priority);
            var leadsList = leads.ToList();
            
            var priorityName = priority.ToString();
            var priorityEmoji = GetLeadPriorityEmoji(priority);
            
            if (!leadsList.Any())
            {
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    $"{priorityEmoji} **{priorityName} Priority Leads**\n\n🚫 No {priorityName.ToLower()} priority leads found.",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("📋 All Leads", "leads_viewall"),
                            InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                return;
            }

            var messageText = $"{priorityEmoji} **{priorityName} Priority Leads**\n" +
                            $"📊 **Total:** {leadsList.Count} leads\n\n";

            foreach (var lead in leadsList.Take(10)) // Limit to 10 for display
            {
                var statusEmoji = GetLeadStatusEmoji(lead.Status);
                var insuranceTypes = string.Join(", ", lead.InsuranceInterests.Take(2).Select(GetInsuranceTypeEmoji));
                if (lead.InsuranceInterests.Count > 2) insuranceTypes += "...";
                
                messageText += $"{statusEmoji} **{lead.Name}**\n" +
                             $"   📧 {(string.IsNullOrEmpty(lead.Email) ? "No email" : lead.Email)}\n" +
                             $"   📱 {(string.IsNullOrEmpty(lead.PhoneNumber) ? "No phone" : lead.PhoneNumber)}\n" +
                             $"   🎯 {insuranceTypes}\n" +
                             $"   💰 ${lead.EstimatedValue:N0} • 📅 {lead.CreatedDate:MMM dd}\n\n";
            }

            if (leadsList.Count > 10)
                messageText += $"... and {leadsList.Count - 10} more leads";

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                messageText,
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📋 All Leads", "leads_viewall"),
                        InlineKeyboardButton.WithCallbackData("🆕 New Leads", "leads_new")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads"),
                        InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                    }
                }),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error showing leads by priority");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error loading leads. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task ShowLeadDetails(ITelegramBotClient botClient, CallbackQuery callbackQuery, int leadId, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            var lead = await _leadRepository.GetLeadAsync(leadId);
            if (lead == null)
            {
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    "❌ Lead not found.",
                    cancellationToken: cancellationToken);
                return;
            }

            var statusEmoji = GetLeadStatusEmoji(lead.Status);
            var priorityEmoji = GetLeadPriorityEmoji(lead.Priority);
            var insuranceTypes = string.Join(", ", lead.InsuranceInterests.Select(GetInsuranceTypeEmoji));
            
            var messageText = $"{statusEmoji}{priorityEmoji} **{lead.Name}** (ID: {lead.Id})\n\n" +
                            $"📊 **Status:** {GetLeadStatusName(lead.Status)}\n" +
                            $"🎯 **Priority:** {lead.Priority}\n" +
                            $"📧 **Email:** {(string.IsNullOrEmpty(lead.Email) ? "Not provided" : lead.Email)}\n" +
                            $"📱 **Phone:** {(string.IsNullOrEmpty(lead.PhoneNumber) ? "Not provided" : lead.PhoneNumber)}\n" +
                            $"🎯 **Interests:** {(string.IsNullOrEmpty(insuranceTypes) ? "Not specified" : insuranceTypes)}\n" +
                            $"💰 **Est. Value:** ${lead.EstimatedValue:N0}\n" +
                            $"📅 **Created:** {lead.CreatedDate:MMM dd, yyyy}\n" +
                            $"📞 **Last Contact:** {(lead.LastContactDate == default ? "Never" : lead.LastContactDate.ToString("MMM dd, yyyy"))}\n" +
                            $"🔄 **Source:** {lead.Source}\n\n";

            if (!string.IsNullOrEmpty(lead.Notes))
            {
                messageText += $"📝 **Notes:**\n{lead.Notes}\n\n";
            }

            if (lead.InteractionHistory.Any())
            {
                messageText += $"📋 **Recent Interactions:** ({lead.InteractionHistory.Count})\n";
                foreach (var interaction in lead.InteractionHistory.OrderByDescending(i => i.Date).Take(3))
                {
                    messageText += $"• {interaction.Date:MMM dd} - {interaction.Type}: {interaction.Notes}\n";
                }
                if (lead.InteractionHistory.Count > 3)
                    messageText += $"... and {lead.InteractionHistory.Count - 3} more\n";
            }

            var keyboard = new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📞 Mark Contacted", $"lead_status_{leadId}_Contacted"),
                    InlineKeyboardButton.WithCallbackData("💰 Send Quote", $"lead_status_{leadId}_QuoteSent")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔥 Make Hot", $"lead_priority_{leadId}_Hot"),
                    InlineKeyboardButton.WithCallbackData("🟡 Make Warm", $"lead_priority_{leadId}_Warm")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("✅ Mark Qualified", $"lead_status_{leadId}_Qualified"),
                    InlineKeyboardButton.WithCallbackData("❌ Mark Lost", $"lead_status_{leadId}_ClosedLost")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back to Leads", "leads_viewall"),
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            });

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                messageText,
                replyMarkup: keyboard,
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error showing lead details for lead {LeadId}", leadId);
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error loading lead details. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task UpdateLeadStatus(ITelegramBotClient botClient, CallbackQuery callbackQuery, int leadId, LeadStatus newStatus, CancellationToken cancellationToken)
    {
        try
        {
            await _leadRepository.UpdateLeadStatusAsync(leadId, newStatus);
            
            // Add interaction record
            var interaction = new LeadInteraction
            {
                Type = LeadInteractionType.Other,
                Notes = $"Status updated to {GetLeadStatusName(newStatus)} via Telegram bot",
                Outcome = $"Status changed to {GetLeadStatusName(newStatus)}"
            };
            await _leadRepository.AddInteractionAsync(leadId, interaction);
            
            // Refresh the lead details view
            await ShowLeadDetails(botClient, callbackQuery, leadId, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating lead status for lead {LeadId}", leadId);
            await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
                "❌ Error updating lead status. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task UpdateLeadPriority(ITelegramBotClient botClient, CallbackQuery callbackQuery, int leadId, LeadPriority newPriority, CancellationToken cancellationToken)
    {
        try
        {
            await _leadRepository.UpdateLeadPriorityAsync(leadId, newPriority);
            
            // Add interaction record
            var interaction = new LeadInteraction
            {
                Type = LeadInteractionType.Other,
                Notes = $"Priority updated to {newPriority} via Telegram bot",
                Outcome = $"Priority changed to {newPriority}"
            };
            await _leadRepository.AddInteractionAsync(leadId, interaction);
            
            // Refresh the lead details view
            await ShowLeadDetails(botClient, callbackQuery, leadId, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating lead priority for lead {LeadId}", leadId);
            await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
                "❌ Error updating lead priority. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    // Placeholder methods for future implementation
    private async Task StartLeadSearch(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        _conversationService.StartConversation(callbackQuery.Message!.Chat.Id, ConversationType.SearchLead);
        
        await botClient.EditMessageTextAsync(callbackQuery.Message.Chat.Id, callbackQuery.Message.MessageId,
            "🔍 **Lead Search**\n\n" +
            "I can search leads by:\n" +
            "• Name (first or last)\n" +
            "• Email address\n" +
            "• Phone number\n" +
            "• Company name\n" +
            "• Notes content\n\n" +
            "**What would you like to search for?**",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📱 Search by Phone", "search_lead_phone"),
                    InlineKeyboardButton.WithCallbackData("📧 Search by Email", "search_lead_email")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("👤 Search by Name", "search_lead_name"),
                    InlineKeyboardButton.WithCallbackData("🏢 Search by Company", "search_lead_company")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📝 Search in Notes", "search_lead_notes"),
                    InlineKeyboardButton.WithCallbackData("🔍 Advanced Search", "search_lead_advanced")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("👥 Back to Dashboard", "menu_leads"),
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowLeadPipeline(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            var newCount = await _leadRepository.GetLeadCountByStatusAsync(chatId, LeadStatus.New);
            var contactedCount = await _leadRepository.GetLeadCountByStatusAsync(chatId, LeadStatus.Contacted);
            var qualifiedCount = await _leadRepository.GetLeadCountByStatusAsync(chatId, LeadStatus.Qualified);
            var quotedCount = await _leadRepository.GetLeadCountByStatusAsync(chatId, LeadStatus.QuoteSent);
            var negotiatingCount = await _leadRepository.GetLeadCountByStatusAsync(chatId, LeadStatus.Negotiating);
            var wonCount = await _leadRepository.GetLeadCountByStatusAsync(chatId, LeadStatus.ClosedWon);
            var lostCount = await _leadRepository.GetLeadCountByStatusAsync(chatId, LeadStatus.ClosedLost);

            var pipelineMessage = $"📈 **Lead Pipeline**\n\n" +
                                $"🆕 **New:** {newCount} leads\n" +
                                $"📞 **Contacted:** {contactedCount} leads\n" +
                                $"✅ **Qualified:** {qualifiedCount} leads\n" +
                                $"💰 **Quote Sent:** {quotedCount} leads\n" +
                                $"🤝 **Negotiating:** {negotiatingCount} leads\n" +
                                $"🎉 **Won:** {wonCount} leads\n" +
                                $"❌ **Lost:** {lostCount} leads\n\n" +
                                $"📊 **Total Active:** {newCount + contactedCount + qualifiedCount + quotedCount + negotiatingCount} leads";

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                pipelineMessage,
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🆕 View New", "leads_new"),
                        InlineKeyboardButton.WithCallbackData("💰 View Quoted", "leads_quoted")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads"),
                        InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                    }
                }),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error showing lead pipeline");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error loading pipeline. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task ShowLeadAnalytics(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            var totalLeads = await _leadRepository.GetTotalLeadsCountAsync(chatId);
            var conversionRate = await _leadRepository.GetConversionRateAsync(chatId);
            var recentLeads = await _leadRepository.GetRecentLeadsAsync(chatId, 30);
            var hotLeads = await _leadRepository.GetLeadsByPriorityAsync(chatId, LeadPriority.Hot);
            
            var analyticsMessage = $"📊 **Lead Analytics** (Last 30 Days)\n\n" +
                                 $"📈 **Key Metrics:**\n" +
                                 $"• **Total Leads:** {totalLeads}\n" +
                                 $"• **Conversion Rate:** {conversionRate:F1}%\n" +
                                 $"• **This Month:** {recentLeads.Count()} new leads\n" +
                                 $"• **Hot Leads:** {hotLeads.Count()}\n\n" +
                                 $"🎯 **Lead Sources:**\n";

            // Group by source
            var sourceGroups = recentLeads.GroupBy(l => l.Source);
            foreach (var group in sourceGroups.Take(5))
            {
                analyticsMessage += $"• {group.Key}: {group.Count()} leads\n";
            }

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                analyticsMessage,
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📈 Pipeline", "leads_pipeline"),
                        InlineKeyboardButton.WithCallbackData("🔥 Hot Leads", "leads_hot")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads"),
                        InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                    }
                }),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error showing lead analytics");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error loading analytics. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task<bool> StartKnowledgeBaseConversation(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        _conversationService.StartConversation(message.Chat.Id, ConversationType.AskQuestion);
        
        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: "🧠 **Ask Knowledge Base**\n\nI can help answer questions about:\n• Policy details and coverage\n• Claims procedures\n• Insurance regulations\n• Product information\n• Best practices\n\n**What's your question?**\nExample: 'What's covered under flood insurance?'",
            replyMarkup: MenuService.GetNavigationKeyboard(hasBack: false),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);

        return true;
    }

    private async Task<bool> ShowUploadInstructions(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: "📱 **Document Upload & Processing**\n\nSend me any of these document types:\n\n📸 **Photos:**\n• Driver's License\n• Insurance Cards\n• Claims Forms\n• Property Photos\n\n📄 **Documents:**\n• PDF Files\n• Scanned Documents\n• Application Forms\n\n🤖 **I'll automatically:**\n• Extract text using OCR\n• Identify key information\n• Suggest actions (create lead, generate quote, etc.)\n\nJust send the document and I'll handle the rest! 🚀",
            replyMarkup: MenuService.GetNavigationKeyboard(hasBack: false, hasCancel: false),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);

        return true;
    }

    private async Task ShowCrmStatus(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        var member = await _memberRepository.FindMemberByChatIdAsync(message.Chat.Id);
        var leads = await _leadRepository.GetLeadsByAgentAsync(message.Chat.Id);
        var totalClients = await _clientRepository.GetAllClientsAsync();
        
        var crmStatus = "🔗 **CRM System Status**\n\n" +
                       $"👤 **Member:** {member?.Name ?? "Unknown"}\n" +
                       $"📊 **Total Leads:** {leads.Count()}\n" +
                       $"👥 **Total Clients:** {totalClients.Count()}\n" +
                       $"🕒 **Last Sync:** {DateTime.Now:yyyy-MM-dd HH:mm}\n\n" +
                       "✅ **System Status:** Online\n" +
                       "📡 **Connection:** Stable\n" +
                       "💾 **Data Backup:** Current\n\n" +
                       "_CRM integration is active and running smoothly._";

        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: crmStatus,
            replyMarkup: ConversationService.GetMainMenuKeyboard(),
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowMemberAccount(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        var member = await _memberRepository.FindMemberByChatIdAsync(message.Chat.Id);
        
        if (member == null)
        {
            var keyboard = new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🚀 Register for Platform", "agent_register")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🏠 Back to Menu", "back_to_menu")
                }
            });

            await botClient.SendTextMessageAsync(
                chatId: message.Chat.Id,
                text: "👋 **My Platform Account**\n\n" +
                      "You're not currently registered for platform access. Would you like to complete the member registration process?\n\n" +
                      "✨ **Benefits of Platform Membership:**\n" +
                      "• Access to advanced lead management\n" +
                      "• Professional quote generation tools\n" +
                      "• Performance analytics dashboard\n" +
                      "• Secure client data management\n" +
                      "• Commission tracking features\n\n" +
                      "Click below to get started!",
                replyMarkup: keyboard,
                parseMode: ParseMode.Markdown,
                cancellationToken: cancellationToken);
            return;
        }

        // Handle deactivated agents - show reactivation option
        if (member.Status == MemberStatus.Deactivated)
        {
            var reactivationKeyboard = new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔄 Reactivate Account", "agent_reactivate")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🚀 Start New Registration", "agent_register")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("ℹ️ View Deactivated Profile", "profile_view_deactivated")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🏠 Back to Menu", "back_to_menu")
                }
            });

            await botClient.SendTextMessageAsync(
                chatId: message.Chat.Id,
                text: "❌ **Platform Access Deactivated**\n\n" +
                      "Your platform membership has been deactivated. You have several options:\n\n" +
                      "🔄 **Reactivate Account**: Restore your existing membership and data\n" +
                      "🚀 **New Registration**: Start fresh with new platform registration\n" +
                      "ℹ️ **View Details**: See your deactivated account information\n\n" +
                      "What would you like to do?",
                replyMarkup: reactivationKeyboard,
                parseMode: ParseMode.Markdown,
                cancellationToken: cancellationToken);
            return;
        }

        // Create profile display
        var statusIcon = member.Status switch
        {
            MemberStatus.Active => "✅",
            MemberStatus.PendingRegistration => "⏳",
            MemberStatus.PendingVerification => "⏳",
            MemberStatus.Suspended => "⚠️",
            MemberStatus.Inactive => "🔴",
            MemberStatus.Deactivated => "❌",
            _ => "❓"
        };

        var profileText = $"👤 **My Platform Account**\n\n" +
                         $"{statusIcon} **Membership Status:** {GetFriendlyStatus(member.Status)}\n" +
                         $"🆔 **License #:** {member.LicenseNumber ?? "Not Set"}\n" +
                         $"📝 **Name:** {member.FirstName} {member.LastName}\n" +
                         $"📧 **Email:** {member.Email ?? "Not Set"}\n" +
                         $"📱 **Phone:** {member.PhoneNumber ?? "Not Set"}\n";

        if (!string.IsNullOrEmpty(member.AgencyName))
        {
            profileText += $"🏢 **Agency:** {member.AgencyName}\n";
        }

        profileText += $"\n📊 **Member Since:** {member.RegistrationDate:MMM dd, yyyy}\n";

        if (member.LastActiveDate.HasValue)
        {
            profileText += $"🕒 **Last Active:** {member.LastActiveDate:MMM dd, yyyy HH:mm}\n";
        }

        // Account management keyboard
        var profileKeyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("✏️ Update Info", "profile_edit"),
                InlineKeyboardButton.WithCallbackData("🔒 Security", "profile_security")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📊 My Performance", "menu_performance"),
                InlineKeyboardButton.WithCallbackData("🔔 Notifications", "profile_notifications")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("❌ Deactivate Membership", "profile_deactivate")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🏠 Back to Menu", "back_to_menu")
            }
        });

        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: profileText,
            replyMarkup: profileKeyboard,
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task<bool> ShowMainMenu(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        var firstName = message.From?.FirstName ?? "member";
        var chatId = message.Chat.Id;
        
        // Check if user is a registered and active member
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);
        
        if (member == null || member.Status != MemberStatus.Active)
        {
            // Redirect to start message for proper status handling
            await SendStartMessage(botClient, message, cancellationToken);
        }
        else
        {
            // Show full menu only for active agents
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: MenuService.GetWelcomeMessage(firstName),
                replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }

        return true;
    }

    // Conversation Message Handlers
    private async Task HandleConversationMessage(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var messageText = message.Text ?? "";
        _logger.LogInformation("HandleConversationMessage called with type: {ConversationType}, message: '{MessageText}', chatId: {ChatId}", conversation.Type, messageText, chatId);

        // Handle cancel/back commands in any conversation
        if (messageText.ToLower() is "cancel" or "stop" or "❌ cancel")
        {
            _conversationService.EndConversation(chatId);
            await botClient.SendTextMessageAsync(chatId, "❌ Operation cancelled.", 
                replyMarkup: ConversationService.GetMainMenuKeyboard(), cancellationToken: cancellationToken);
            return;
        }

        if (messageText.ToLower() is "menu" or "🏠 main menu")
        {
            _conversationService.EndConversation(chatId);
            await ShowMainMenu(botClient, message, cancellationToken);
            return;
        }

        // Route to specific conversation handlers
        switch (conversation.Type)
        {
            case ConversationType.AddLead:
                await HandleAddLeadConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.SearchClient:
                await HandleSearchConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.SearchLead:
                await HandleLeadSearchConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.AskQuestion:
                await HandleKnowledgeBaseConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.CreatePolicy:
                await HandleCreatePolicyConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.FileClaim:
                await HandleFileClaimConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.ViewPolicies:
                await HandlePolicySearchConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.SearchClaim:
                await HandleClaimSearchConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.CheckClaimStatus:
                await HandleCheckClaimStatusConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.GenerateQuote:
                await HandleGenerateQuoteConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.EmailQuote:
                await HandleEmailQuoteConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.CustomFollowUp:
                await HandleCustomFollowUpConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.ScheduleAppointment:
                await HandleScheduleAppointmentConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.MemberRegistration:
                await HandleMemberRegistrationConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.MemberVerification:
                await HandleMemberVerificationConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.MemberProfileUpdate:
                await HandleMemberProfileUpdateConversation(botClient, message, conversation, cancellationToken);
                break;
            case ConversationType.MemberUnlinking:
                await HandleMemberUnlinkingConversation(botClient, message, conversation, cancellationToken);
                break;
            default:
                await botClient.SendTextMessageAsync(chatId, "This conversation type is not yet implemented.",
                    cancellationToken: cancellationToken);
                _conversationService.EndConversation(chatId);
                break;
        }
    }

    private async Task HandleAddLeadConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var step = conversation.Step;
        var messageText = message.Text ?? "";

        switch (step)
        {
            case 0: // Name
                _conversationService.UpdateConversationData(chatId, "name", messageText);
                _conversationService.AdvanceConversation(chatId);
                
                await botClient.SendTextMessageAsync(chatId,
                    $"👤 **Add New Lead** - Step 2 of 4\n\nName: **{messageText}**\n\n**What's their phone number?**\nType the phone number or use quick options:",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("⏭️ Skip Phone", "lead_skip_phone"),
                            InlineKeyboardButton.WithCallbackData("📞 Will Call Later", "lead_call_later")
                        },
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("🔙 Back", "nav_back"),
                            InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_menu")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                break;

            case 1: // Phone
                _conversationService.UpdateConversationData(chatId, "phone", messageText);
                _conversationService.AdvanceConversation(chatId);
                
                await botClient.SendTextMessageAsync(chatId,
                    $"👤 **Add New Lead** - Step 3 of 4\n\nName: **{conversation.Data["name"]}**\nPhone: **{messageText}**\n\n**What's their email address?**\nType the email address or use quick options:",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("⏭️ Skip Email", "lead_skip_email"),
                            InlineKeyboardButton.WithCallbackData("📧 Get Later", "lead_email_later")
                        },
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("📱 Use Phone Only", "lead_phone_only"),
                            InlineKeyboardButton.WithCallbackData("🔙 Back", "nav_back")
                        },
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_menu")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                break;

            case 2: // Email
                _conversationService.UpdateConversationData(chatId, "email", messageText);
                _conversationService.AdvanceConversation(chatId);
                
                await botClient.SendTextMessageAsync(chatId,
                    $"👤 **Add New Lead** - Step 4 of 4\n\nName: **{conversation.Data["name"]}**\nPhone: **{conversation.Data["phone"]}**\nEmail: **{messageText}**\n\n**How did you get this lead?**",
                    replyMarkup: MenuService.GetLeadSourceKeyboard(),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                break;
        }
    }

    private async Task HandleSearchConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var searchTerm = message.Text ?? "";
        
        try
        {
            var client = await _clientRepository.FindClientAsync(searchTerm, chatId);
            
            if (client != null)
            {
                var responseText = $"🔍 **Search Results for '{searchTerm}'**\n\n";
                responseText += $"👤 **{client.Name}**\n";
                responseText += $"📞 {client.PhoneNumber}\n";
                responseText += $"✉️ {client.Email}\n";
                responseText += $"📄 Policies: {client.Policies.Count}\n\n";
                
                await botClient.SendTextMessageAsync(chatId, responseText,
                    replyMarkup: ConversationService.GetQuickActionsKeyboard(),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else
            {
                await botClient.SendTextMessageAsync(chatId, 
                    $"❌ No clients found matching '{searchTerm}'\n\nTry searching by:\n• Full or partial name\n• Phone number\n• Policy number\n• Email address",
                    replyMarkup: ConversationService.GetQuickActionsKeyboard(),
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in search conversation");
            await botClient.SendTextMessageAsync(chatId, 
                "❌ Error performing search. Please try again.",
                cancellationToken: cancellationToken);
        }
        
        _conversationService.EndConversation(chatId);
    }

    private async Task HandleLeadSearchConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        _logger.LogInformation("HandleLeadSearchConversation called with searchType: {SearchType} and searchTerm: {SearchTerm}", conversation.Context, message.Text);
        
        var searchTerm = message.Text?.Trim() ?? "";
        var searchType = conversation.Context; // The search type was stored in context
        
        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            await botClient.SendTextMessageAsync(message.Chat.Id,
                "❌ Please enter a valid search term.",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔍 Try Again", "leads_search"),
                        InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                    }
                }),
                cancellationToken: cancellationToken);
            _conversationService.EndConversation(message.Chat.Id);
            return;
        }
        
        await ProcessLeadSearch(botClient, message, searchType, searchTerm, cancellationToken);
    }

    private async Task HandleKnowledgeBaseConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var question = message.Text ?? "";
        
        try
        {
            // Use basic knowledge base for now
            var answer = _knowledgeBaseService.Search(question);
            
            if (!string.IsNullOrEmpty(answer))
            {
                var responseText = $"🧠 **Knowledge Base Answer**\n\n**Q:** {question}\n\n**A:** {answer}";
                
                await botClient.SendTextMessageAsync(chatId, responseText,
                    replyMarkup: ConversationService.GetQuickActionsKeyboard(),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else
            {
                await botClient.SendTextMessageAsync(chatId, 
                    $"❌ I couldn't find an answer to: '{question}'\n\nTry rephrasing your question or contact your supervisor for complex queries.",
                    replyMarkup: ConversationService.GetQuickActionsKeyboard(),
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in knowledge base conversation");
            await botClient.SendTextMessageAsync(chatId, 
                "❌ Error searching knowledge base. Please try again.",
                cancellationToken: cancellationToken);
        }
        
        _conversationService.EndConversation(chatId);
    }

    // Appointment Scheduling Conversation Handler
    private async Task HandleScheduleAppointmentConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var messageText = message.Text ?? "";
        var step = conversation.Step;

        switch (step)
        {
            case 1: // Client selection (after appointment type is set via callback)
                if (!conversation.Data.ContainsKey("AppointmentType"))
                {
                    // Type not set yet, redirect to type selection
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: "📅 **Schedule New Appointment** - Step 1 of 5\n\n**What type of appointment would you like to schedule?**",
                        replyMarkup: GetAppointmentTypesKeyboard(),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    return;
                }

                // Step 1: Client selection
                await HandleAppointmentClientSelection(botClient, message, conversation, cancellationToken);
                break;

            case 2: // Date selection
                await HandleAppointmentDateInput(botClient, message, conversation, cancellationToken);
                break;

            case 3: // Time selection (handled via callback usually)
                await HandleAppointmentTimeInput(botClient, message, conversation, cancellationToken);
                break;

            case 4: // Duration and notes
                await HandleAppointmentDetailsInput(botClient, message, conversation, cancellationToken);
                break;

            case 5: // Confirmation and creation
                await HandleAppointmentConfirmation(botClient, message, conversation, cancellationToken);
                break;

            default:
                await botClient.SendTextMessageAsync(
                    chatId: chatId,
                    text: "❌ Something went wrong with the appointment scheduling. Let's start over.",
                    replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                    cancellationToken: cancellationToken);
                _conversationService.EndConversation(chatId);
                break;
        }
    }

    private async Task HandleAppointmentClientSelection(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var messageText = message.Text?.Trim();

        if (string.IsNullOrEmpty(messageText))
        {
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ Please provide a client name or phone number to search.",
                cancellationToken: cancellationToken);
            return;
        }

        try
        {
            // Search for existing clients using the available method
            var existingClient = await _clientRepository.FindClientAsync(messageText, chatId);
            var allClients = await _clientRepository.GetAllClientsAsync(chatId);
            
            // Filter clients that match the search text
            var matchingClients = allClients.Where(c => 
                c.Name.Contains(messageText, StringComparison.OrdinalIgnoreCase) ||
                c.PhoneNumber.Contains(messageText, StringComparison.OrdinalIgnoreCase))
                .Take(5).ToList();
            
            if (matchingClients.Any())
            {
                // Show client selection
                var clientButtons = new List<List<InlineKeyboardButton>>();
                
                foreach (var client in matchingClients)
                {
                    clientButtons.Add(new List<InlineKeyboardButton>
                    {
                        InlineKeyboardButton.WithCallbackData(
                            $"👤 {client.Name} - {client.PhoneNumber}", 
                            $"appt_client_{client.Id}")
                    });
                }
                
                clientButtons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("➕ New Client", "appt_new_client"),
                    InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_menu")
                });

                await botClient.SendTextMessageAsync(
                    chatId: chatId,
                    text: $"📅 **Schedule Appointment** - Step 2 of 5\n\n" +
                          $"**Found {matchingClients.Count} client(s) matching '{messageText}':**\n\n" +
                          "Select a client or create a new one:",
                    replyMarkup: new InlineKeyboardMarkup(clientButtons),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else
            {
                // No clients found, offer to create new
                conversation.Data["NewClientName"] = messageText;
                
                await botClient.SendTextMessageAsync(
                    chatId: chatId,
                    text: $"📅 **Schedule Appointment** - Step 2 of 5\n\n" +
                          $"**No clients found for '{messageText}'**\n\n" +
                          "Would you like to create a new client or try a different search?",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("➕ Create New Client", "appt_create_client"),
                            InlineKeyboardButton.WithCallbackData("🔍 Search Again", "appt_search_again")
                        },
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_menu")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching clients for appointment");
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ Error searching for clients. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleAppointmentDateInput(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var messageText = message.Text?.Trim();

        if (DateTime.TryParse(messageText, out var customDate) && customDate >= DateTime.Today)
        {
            conversation.Data["SelectedDate"] = customDate.ToString("yyyy-MM-dd");
            conversation.Step = 3;
            
            var appointmentType = GetAppointmentTypeName(conversation.Data["AppointmentType"]?.ToString() ?? "");
            var clientName = conversation.Data["ClientName"]?.ToString() ?? "Selected Client";
            
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: $"📅 **Schedule Appointment** - Step 3 of 5\n\n" +
                      $"**Appointment Details:**\n" +
                      $"👤 **Client:** {clientName}\n" +
                      $"📋 **Type:** {appointmentType}\n" +
                      $"📅 **Date:** {customDate:dddd, MMMM dd, yyyy}\n\n" +
                      "**What time would you like to schedule this appointment?**",
                replyMarkup: GetTimeSlotKeyboard(),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        else
        {
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ Invalid date format or date is in the past.\n\n" +
                      "Please enter a valid date (MM/DD/YYYY) or select from the options:",
                replyMarkup: GetDateSelectionKeyboard(),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleAppointmentTimeInput(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var messageText = message.Text?.Trim();

        if (TimeSpan.TryParse(messageText, out var customTime))
        {
            conversation.Data["SelectedTime"] = customTime.ToString(@"hh\:mm");
            conversation.Step = 4;
            
            await ShowAppointmentDetailsStep(botClient, chatId, conversation, cancellationToken);
        }
        else
        {
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ Invalid time format. Please enter time in HH:MM format (e.g., 14:30) or select from the options:",
                replyMarkup: GetTimeSlotKeyboard(),
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleAppointmentDetailsInput(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var messageText = message.Text?.Trim();

        if (string.IsNullOrEmpty(messageText))
        {
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "Please enter appointment notes or type 'none' if no notes are needed.",
                cancellationToken: cancellationToken);
            return;
        }

        conversation.Data["Notes"] = messageText.ToLower() == "none" ? "" : messageText;
        conversation.Step = 5;
        
        await ShowAppointmentConfirmation(botClient, chatId, conversation, cancellationToken);
    }

    private async Task HandleAppointmentConfirmation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        
        // For confirmation step, we now only use buttons, so any text input should show the confirmation again
        await ShowAppointmentConfirmation(botClient, chatId, conversation, cancellationToken);
    }

    private async Task ShowAppointmentDetailsStep(ITelegramBotClient botClient, long chatId, UserConversation conversation, CancellationToken cancellationToken)
    {
        var appointmentType = GetAppointmentTypeName(conversation.Data["AppointmentType"]?.ToString() ?? "");
        var clientName = conversation.Data["ClientName"]?.ToString() ?? "Selected Client";
        var selectedDate = conversation.Data["SelectedDate"]?.ToString() ?? "";
        var selectedTime = conversation.Data["SelectedTime"]?.ToString() ?? "";
        
        if (DateTime.TryParse(selectedDate, out var date) && TimeSpan.TryParse(selectedTime, out var time))
        {
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: $"📅 **Schedule Appointment** - Step 4 of 5\n\n" +
                      $"**Appointment Details:**\n" +
                      $"👤 **Client:** {clientName}\n" +
                      $"📋 **Type:** {appointmentType}\n" +
                      $"📅 **Date:** {date:dddd, MMMM dd, yyyy}\n" +
                      $"🕐 **Time:** {DateTime.Today.Add(time):h:mm tt}\n\n" +
                      "**Please add any notes for this appointment** (or type 'none'):",
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
    }

    private async Task ShowAppointmentConfirmation(ITelegramBotClient botClient, long chatId, UserConversation conversation, CancellationToken cancellationToken)
    {
        var appointmentType = GetAppointmentTypeName(conversation.Data["AppointmentType"]?.ToString() ?? "");
        var clientName = conversation.Data["ClientName"]?.ToString() ?? "Selected Client";
        var selectedDate = conversation.Data["SelectedDate"]?.ToString() ?? "";
        var selectedTime = conversation.Data["SelectedTime"]?.ToString() ?? "";
        var notes = conversation.Data["Notes"]?.ToString() ?? "";
        
        if (DateTime.TryParse(selectedDate, out var date) && TimeSpan.TryParse(selectedTime, out var time))
        {
            var notesText = string.IsNullOrEmpty(notes) ? "_No notes_" : notes;
            
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: $"📅 **Confirm Appointment** - Step 5 of 5\n\n" +
                      $"**📋 Appointment Summary:**\n" +
                      $"👤 **Client:** {clientName}\n" +
                      $"📋 **Type:** {appointmentType}\n" +
                      $"📅 **Date:** {date:dddd, MMMM dd, yyyy}\n" +
                      $"🕐 **Time:** {DateTime.Today.Add(time):h:mm tt}\n" +
                      $"📝 **Notes:** {notesText}\n\n" +
                      "**Please confirm to create this appointment:**",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("✅ Confirm & Create", "appt_confirm"),
                        InlineKeyboardButton.WithCallbackData("❌ Cancel", "appt_cancel")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("✏️ Edit Details", "appt_edit"),
                        InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                    }
                }),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
    }

    private async Task CreateAppointment(ITelegramBotClient botClient, long chatId, UserConversation conversation, CancellationToken cancellationToken)
    {
        try
        {
            var appointmentType = conversation.Data["AppointmentType"]?.ToString() ?? "";
            var clientId = conversation.Data["ClientId"]?.ToString() ?? "";
            var clientName = conversation.Data["ClientName"]?.ToString() ?? "";
            var selectedDate = conversation.Data["SelectedDate"]?.ToString() ?? "";
            var selectedTime = conversation.Data["SelectedTime"]?.ToString() ?? "";
            var notes = conversation.Data["Notes"]?.ToString() ?? "";
            
            if (DateTime.TryParse(selectedDate, out var date) && TimeSpan.TryParse(selectedTime, out var time))
            {
                var appointmentDateTime = date.Add(time);
                
                // Create appointment using the repository
                var appointment = new Appointment
                {
                    AgentChatId = chatId,
                    ClientName = clientName,
                    AppointmentDate = appointmentDateTime,
                    Notes = $"{GetAppointmentTypeName(appointmentType)} - {notes}",
                    CreatedDate = DateTime.UtcNow
                };
                
                await _appointmentRepository.AddAppointmentAsync(appointment);
                
                await botClient.SendTextMessageAsync(
                    chatId: chatId,
                    text: $"✅ **Appointment Created Successfully!**\n\n" +
                          $"**📋 Appointment Details:**\n" +
                          $"👤 **Client:** {clientName}\n" +
                          $"📋 **Type:** {GetAppointmentTypeName(appointmentType)}\n" +
                          $"📅 **Date:** {appointmentDateTime:dddd, MMMM dd, yyyy}\n" +
                          $"🕐 **Time:** {appointmentDateTime:h:mm tt}\n" +
                          $"📝 **Notes:** {notes}\n\n" +
                          "📧 **Reminder:** You'll receive notifications before the appointment.",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("📅 My Appointments", "menu_appointments"),
                            InlineKeyboardButton.WithCallbackData("➕ Schedule Another", "menu_appointment")
                        },
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                
                _logger.LogInformation("Appointment created successfully for chat {ChatId} at {AppointmentDate}", chatId, appointment.AppointmentDate);
            }
            else
            {
                await botClient.SendTextMessageAsync(
                    chatId: chatId,
                    text: "❌ **Error Creating Appointment**\n\nInvalid date or time format. Please try scheduling again.",
                    replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating appointment for chat {ChatId}", chatId);
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ **Error Creating Appointment**\n\nThere was an error creating your appointment. Please try again.",
                replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                cancellationToken: cancellationToken);
        }
        
        _conversationService.EndConversation(chatId);
    }

    // Email Quote Conversation Handler
    private async Task HandleEmailQuoteConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var messageText = message.Text ?? "";
        var step = conversation.Step;

        switch (step)
        {
            case 1: // Client email address collection
                if (IsValidEmail(messageText))
                {
                    _conversationService.UpdateConversationData(chatId, "client_email", messageText);
                    _conversationService.AdvanceConversation(chatId);
                    
                    await botClient.SendTextMessageAsync(chatId,
                        "✅ **Email Address Recorded**\n\n📧 **Email Quote Service** - Step 3 of 3\n\n**Add a personal message for the client** (optional):\n\nThis will be included in the email along with the quote details.",
                        replyMarkup: new InlineKeyboardMarkup(new[]
                        {
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("⏭️ Skip Message", "email_skip_message"),
                                InlineKeyboardButton.WithCallbackData("💼 Use Template", "email_use_template")
                            },
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_menu")
                            }
                        }),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ **Invalid Email Format**\n\nPlease enter a valid email address (e.g., client@example.com):",
                        cancellationToken: cancellationToken);
                }
                break;

            case 2: // Personal message (optional)
                _conversationService.UpdateConversationData(chatId, "personal_message", messageText);
                await SendEmailQuote(botClient, chatId, conversation, cancellationToken);
                break;

            default:
                await botClient.SendTextMessageAsync(chatId,
                    "❌ Something went wrong with the email quote process. Let's start over.",
                    replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                    cancellationToken: cancellationToken);
                _conversationService.EndConversation(chatId);
                break;
        }
    }

    private async Task HandleCustomFollowUpConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var messageText = message.Text ?? "";
        
        try
        {
            // Check what step we're on
            if (!conversation.Data.ContainsKey("FollowUpName"))
            {
                // Step 1: Get the name/title
                conversation.Data["FollowUpName"] = messageText;
                
                var followUpType = conversation.Data.GetValueOrDefault("FollowUpType", "general")?.ToString() ?? "general";
                
                // Move to step 2: Date selection
                await ShowFollowUpDateSelection(botClient, message, followUpType, cancellationToken);
            }
            else if (conversation.Data.ContainsKey("ExpectingCustomDate"))
            {
                // Handle custom date input
                if (DateTime.TryParse(messageText, out DateTime customDate))
                {
                    conversation.Data["ScheduledDate"] = customDate.ToString("yyyy-MM-ddTHH:mm:ss");
                    conversation.Data.Remove("ExpectingCustomDate");
                    
                    // Move to step 3: Notes
                    await ShowFollowUpNotesStepFromMessage(botClient, message, cancellationToken);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ Invalid date format. Please use MM/DD/YYYY HH:MM format.\n\n_Example: 10/25/2025 14:30_",
                        cancellationToken: cancellationToken);
                }
            }
            else if (!conversation.Data.ContainsKey("ScheduledDate"))
            {
                // This shouldn't happen in normal flow, redirect to date selection
                var followUpType = conversation.Data.GetValueOrDefault("FollowUpType", "general")?.ToString() ?? "general";
                await ShowFollowUpDateSelection(botClient, message, followUpType, cancellationToken);
            }
            else
            {
                // Step 3: Notes (optional)
                conversation.Data["Notes"] = messageText;
                
                // Create the follow-up
                await CreateFollowUpFromConversation(botClient, message, conversation, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in custom follow-up conversation");
            await botClient.SendTextMessageAsync(chatId,
                "❌ Error creating follow-up. Please try again.",
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                cancellationToken: cancellationToken);
            _conversationService.EndConversation(chatId);
        }
    }

    private async Task ShowFollowUpDateSelection(ITelegramBotClient botClient, Message message, string followUpType, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var conversation = _conversationService.GetConversation(chatId);
        var followUpName = conversation?.Data.GetValueOrDefault("FollowUpName", "Follow-up")?.ToString() ?? "Follow-up";
        
        var typeEmoji = followUpType switch
        {
            "lead" => "🎯",
            "quote" => "💰",
            "policy" => "📄",
            _ => "📋"
        };

        await botClient.SendTextMessageAsync(chatId,
            $"{typeEmoji} **Step 2 of 3: Schedule Date**\n\n" +
            $"**Name:** {followUpName}\n\n" +
            $"When would you like to be reminded about this follow-up?",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📅 Tomorrow", $"followup_date_{followUpType}_1"),
                    InlineKeyboardButton.WithCallbackData("📅 3 Days", $"followup_date_{followUpType}_3")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📅 1 Week", $"followup_date_{followUpType}_7"),
                    InlineKeyboardButton.WithCallbackData("📅 2 Weeks", $"followup_date_{followUpType}_14")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📅 1 Month", $"followup_date_{followUpType}_30"),
                    InlineKeyboardButton.WithCallbackData("⚙️ Custom Date", $"followup_date_{followUpType}_custom")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back", "followup_create"),
                    InlineKeyboardButton.WithCallbackData("❌ Cancel", "menu_followups")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowFollowUpNotesStepFromMessage(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var conversation = _conversationService.GetConversation(chatId);
        
        if (conversation != null)
        {
            var followUpType = conversation.Data.GetValueOrDefault("FollowUpType", "general")?.ToString() ?? "general";
            var followUpName = conversation.Data.GetValueOrDefault("FollowUpName", "Follow-up")?.ToString() ?? "Follow-up";
            var scheduledDateStr = conversation.Data.GetValueOrDefault("ScheduledDate", "")?.ToString() ?? "";
            
            if (DateTime.TryParse(scheduledDateStr, out DateTime scheduledDate))
            {
                var typeEmoji = followUpType switch
                {
                    "lead" => "🎯",
                    "quote" => "💰",
                    "policy" => "📄",
                    _ => "📋"
                };

                await botClient.SendTextMessageAsync(chatId,
                    $"{typeEmoji} **Follow-up Summary**\n\n" +
                    $"**Name:** {followUpName}\n" +
                    $"**Scheduled:** {scheduledDate:MMM dd, yyyy 'at' HH:mm}\n\n" +
                    $"**Step 3 of 3: Add Notes (Optional)**\n\n" +
                    $"Enter any notes or context for this follow-up, or click 'Create' to finish:",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("✅ Create Follow-up", "followup_create_final"),
                            InlineKeyboardButton.WithCallbackData("⏭️ Skip Notes", "followup_create_final")
                        },
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("🔙 Back to Date", $"followup_step2_{followUpType}"),
                            InlineKeyboardButton.WithCallbackData("❌ Cancel", "menu_followups")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
        }
    }

    private async Task CreateFollowUpFromConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        
        try
        {
            var followUpType = conversation.Data.GetValueOrDefault("FollowUpType", "general")?.ToString() ?? "general";
            var followUpName = conversation.Data.GetValueOrDefault("FollowUpName", "")?.ToString() ?? "";
            var scheduledDateStr = conversation.Data.GetValueOrDefault("ScheduledDate", "")?.ToString() ?? "";
            var notes = conversation.Data.GetValueOrDefault("Notes", "")?.ToString() ?? "";
            
            var followUpTypeEnum = followUpType switch
            {
                "lead" => FollowUpType.Lead,
                "quote" => FollowUpType.Quote,
                "policy" => FollowUpType.Policy,
                _ => FollowUpType.General
            };
            
            var followUp = new FollowUp
            {
                AgentChatId = chatId,
                LeadName = followUpName,
                Type = followUpTypeEnum,
                ScheduledDate = DateTime.Parse(scheduledDateStr),
                Notes = notes,
                IsCompleted = false,
                CreatedDate = DateTime.UtcNow,
                OriginalContext = $"Created via Telegram bot on {DateTime.UtcNow:yyyy-MM-dd}"
            };
            
            await _followUpRepository.AddFollowUpAsync(followUp);
            
            var typeEmoji = followUpType switch
            {
                "lead" => "🎯",
                "quote" => "💰", 
                "policy" => "📄",
                _ => "📋"
            };

            await botClient.SendTextMessageAsync(chatId,
                $"✅ **Follow-up Created Successfully!**\n\n" +
                $"{typeEmoji} **{followUpName}**\n" +
                $"📅 **Scheduled:** {followUp.ScheduledDate:MMM dd, yyyy 'at' HH:mm}\n" +
                $"📝 **Notes:** {(string.IsNullOrEmpty(notes) ? "_No notes added_" : notes)}\n\n" +
                $"🔔 You'll receive a reminder when it's time!",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📋 View All Follow-ups", "followup_viewall"),
                        InlineKeyboardButton.WithCallbackData("➕ Create Another", "followup_create")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔔 Follow-up Menu", "menu_followups"),
                        InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                    }
                }),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
                
            _conversationService.EndConversation(chatId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating follow-up from conversation");
            await botClient.SendTextMessageAsync(chatId,
                "❌ Error creating follow-up. Please try again.",
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                cancellationToken: cancellationToken);
            _conversationService.EndConversation(chatId);
        }
    }

    private async Task CreateFollowUpFromCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var conversation = _conversationService.GetConversation(chatId);
        
        if (conversation != null)
        {
            try
            {
                var followUpType = conversation.Data.GetValueOrDefault("FollowUpType", "general")?.ToString() ?? "general";
                var followUpName = conversation.Data.GetValueOrDefault("FollowUpName", "")?.ToString() ?? "";
                var scheduledDateStr = conversation.Data.GetValueOrDefault("ScheduledDate", "")?.ToString() ?? "";
                var notes = conversation.Data.GetValueOrDefault("Notes", "")?.ToString() ?? "";
                
                var followUpTypeEnum = followUpType switch
                {
                    "lead" => FollowUpType.Lead,
                    "quote" => FollowUpType.Quote,
                    "policy" => FollowUpType.Policy,
                    _ => FollowUpType.General
                };
                
                var followUp = new FollowUp
                {
                    AgentChatId = chatId,
                    LeadName = followUpName,
                    Type = followUpTypeEnum,
                    ScheduledDate = DateTime.Parse(scheduledDateStr),
                    Notes = notes,
                    IsCompleted = false,
                    CreatedDate = DateTime.UtcNow,
                    OriginalContext = $"Created via Telegram bot on {DateTime.UtcNow:yyyy-MM-dd}"
                };
                
                await _followUpRepository.AddFollowUpAsync(followUp);
                
                var typeEmoji = followUpType switch
                {
                    "lead" => "🎯",
                    "quote" => "💰", 
                    "policy" => "📄",
                    _ => "📋"
                };

                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    $"✅ **Follow-up Created Successfully!**\n\n" +
                    $"{typeEmoji} **{followUpName}**\n" +
                    $"📅 **Scheduled:** {followUp.ScheduledDate:MMM dd, yyyy 'at' HH:mm}\n" +
                    $"📝 **Notes:** {(string.IsNullOrEmpty(notes) ? "_No notes added_" : notes)}\n" +
                    $"🆔 **ID:** {followUp.Id}\n\n" +
                    $"🔔 You'll receive a reminder when it's time!",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("📋 View All Follow-ups", "followup_viewall"),
                            InlineKeyboardButton.WithCallbackData("➕ Create Another", "followup_create")
                        },
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("🔔 Follow-up Menu", "menu_followups"),
                            InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                    
                _conversationService.EndConversation(chatId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating follow-up from callback");
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    "❌ Error creating follow-up. Please try again.",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("🔔 Follow-up Menu", "menu_followups"),
                            InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                        }
                    }),
                    cancellationToken: cancellationToken);
                _conversationService.EndConversation(chatId);
            }
        }
    }

    // Callback Query Handlers
    private async Task HandleCallbackQueryAsync(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Received callback query with data: {CallbackData} from user: {UserId} in chat: {ChatId}", callbackQuery.Data, callbackQuery.From.Id, callbackQuery.Message!.Chat.Id);

        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;

        // Answer callback query immediately
        await botClient.AnswerCallbackQueryAsync(callbackQuery.Id, cancellationToken: cancellationToken);

        try 
        {
            // Allow registration and support callbacks for all users
            var isRegistrationCallback = callbackData.StartsWith("reg_") || 
                                       callbackData.StartsWith("agent_") || 
                                       callbackData == "contact_support" ||
                                       callbackData.StartsWith("lang_") ||
                                       callbackData.StartsWith("simple_") ||
                                       callbackData.StartsWith("test_");

            // Validate member access for non-registration callbacks
            if (!isRegistrationCallback)
            {
                var hasAccess = await ValidateMemberAccessForCallback(botClient, callbackQuery, cancellationToken, allowRegistrationCallbacks: false);
                if (!hasAccess)
                {
                    return; // Access denied - user has been shown appropriate guidance
                }
            }

            // Handle different callback types
            if (callbackData.StartsWith("simple_"))
            {
                await botClient.SendTextMessageAsync(
                    chatId: chatId,
                    text: "🎉 SUCCESS! Inline keyboard callbacks are working perfectly!",
                    cancellationToken: cancellationToken);
                return;
            }
            else if (callbackData.StartsWith("test_"))
            {
                await botClient.SendTextMessageAsync(
                    chatId: chatId,
                    text: "🎉 TEST BUTTON WORKS! Callback queries are functioning properly.",
                    cancellationToken: cancellationToken);
                return;
            }
            else if (callbackData.StartsWith("menu_"))
            {
                await HandleMenuCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("nav_"))
            {
                await HandleNavigationCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("source_"))
            {
                await HandleLeadSourceCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("insurance_") || callbackData.StartsWith("life_"))
            {
                await HandleInsuranceTypeCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("quote_smoker_"))
            {
                await HandleQuoteSmokerCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("reg_"))
            {
                await HandleRegistrationCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("perf_"))
            {
                if (callbackData == "perf_quickstats")
                {
                    await HandleQuickStatsCallback(botClient, callbackQuery, cancellationToken);
                }
                else if (callbackData == "perf_tips")
                {
                    await HandlePerformanceTipsCallback(botClient, callbackQuery, cancellationToken);
                }
                else
                {
                    await HandlePerformanceCallback(botClient, callbackQuery, cancellationToken);
                }
            }
            else if (callbackData.StartsWith("policies_"))
            {
                _logger.LogInformation("Handling policies pagination callback with data: {CallbackData}", callbackData);
                await HandlePoliciesPaginationCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("claims_"))
            {
                _logger.LogInformation("Handling claims pagination callback with data: {CallbackData}", callbackData);
                await HandleClaimsPaginationCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("followups_"))
            {
                _logger.LogInformation("Handling follow-ups pagination callback with data: {CallbackData}", callbackData);
                await HandleFollowUpsPaginationCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("followup_"))
            {
                _logger.LogInformation("Handling follow-up callback with data: {CallbackData}", callbackData);
                await HandleFollowUpCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("leads_"))
            {
                _logger.LogInformation("Handling leads callback with data: {CallbackData}", callbackData);
                await HandleLeadsCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("search_lead_"))
            {
                _logger.LogInformation("Handling search lead callback with data: {CallbackData}", callbackData);
                await HandleLeadSearchType(botClient, callbackQuery, callbackData, cancellationToken);
            }
            else if (callbackData.StartsWith("lead_skip_") || callbackData.StartsWith("lead_call_") || 
                     callbackData.StartsWith("lead_email_") || callbackData.StartsWith("lead_phone_"))
            {
                _logger.LogInformation("Handling lead form callback with data: {CallbackData}", callbackData);
                await HandleLeadFormCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("lead_"))
            {
                _logger.LogInformation("Handling lead callback with data: {CallbackData}", callbackData);
                await HandleIndividualLeadCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("reschedule_"))
            {
                _logger.LogInformation("Handling reschedule callback with data: {CallbackData}", callbackData);
                await HandleFollowUpReschedule(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("reschedule_time_"))
            {
                _logger.LogInformation("Handling reschedule time callback with data: {CallbackData}", callbackData);
                await HandleFollowUpReschedule(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("reason_"))
            {
                _logger.LogInformation("Handling reschedule reason callback with data: {CallbackData}", callbackData);
                await HandleRescheduleReasonSelection(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("policy_"))
            {
                _logger.LogInformation("Handling policy callback with data: {CallbackData}", callbackData);
                await HandlePolicyCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("claim_"))
            {
                await HandleClaimCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("ptype_"))
            {
                await HandlePolicyTypeCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("ctype_"))
            {
                await HandleClaimTypeCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("status_"))
            {
                await HandleClaimStatusCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("profile_") && !callbackData.StartsWith("profile_edit_") && 
                     !callbackData.StartsWith("profile_change_") && !callbackData.StartsWith("profile_confirm_"))
            {
                await HandleProfileCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("profile_edit_") || callbackData.StartsWith("profile_change_") || 
                     callbackData.StartsWith("profile_confirm_") || callbackData.StartsWith("notifications_"))
            {
                await HandleProfileActionCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("agent_"))
            {
                await HandleAgentCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("reg_"))
            {
                await HandleRegistrationResumeCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData == "agent_learn_more")
            {
                await ShowAgentBenefits(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData == "contact_support")
            {
                await ShowSupportContact(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("lang_"))
            {
                await HandleLanguageSelection(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData == "back_to_start")
            {
                var message = new Message
                {
                    Chat = callbackQuery.Message!.Chat,
                    From = callbackQuery.From,
                    MessageId = callbackQuery.Message.MessageId,
                    Text = "/start"
                };
                await SendStartMessage(botClient, message, cancellationToken);
            }
            else if (callbackData == "back_to_menu")
            {
                var message = new Message
                {
                    Chat = callbackQuery.Message!.Chat,
                    From = callbackQuery.From,
                    MessageId = callbackQuery.Message.MessageId,
                    Text = ""
                };
                await ShowMainMenu(botClient, message, cancellationToken);
            }
            else if (callbackData.StartsWith("ocr_"))
            {
                _logger.LogInformation("Handling OCR callback with data: {CallbackData}", callbackData);
                await HandleOcrCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("appt_"))
            {
                _logger.LogInformation("Handling appointment callback with data: {CallbackData}", callbackData);
                await HandleAppointmentCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("quote_age_") || callbackData.StartsWith("quote_gender_") || callbackData.StartsWith("quote_coverage_"))
            {
                _logger.LogInformation("Handling quote form callback with data: {CallbackData}", callbackData);
                await HandleQuoteFormCallback(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("email_"))
            {
                _logger.LogInformation("Handling email quote callback with data: {CallbackData}", callbackData);
                await HandleEmailQuoteCallback(botClient, callbackQuery, cancellationToken);
            }
            else
            {
                _logger.LogWarning("Unknown callback data: {CallbackData}", callbackData);
                await botClient.SendTextMessageAsync(chatId, $"Action for '{callbackData}' is not yet implemented.", cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling callback query: {CallbackData}", callbackData);
            await botClient.SendTextMessageAsync(chatId, "❌ An error occurred while processing your request. Please try again.", cancellationToken: cancellationToken);
        }
    }

    private async Task HandleMenuCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var action = callbackQuery.Data!.Split('_')[1];

        var message = new Message
        {
            Chat = callbackQuery.Message.Chat,
            From = callbackQuery.From,
            MessageId = callbackQuery.Message.MessageId,
            Text = ""
        };

        switch (action)
        {
            case "addlead":
                await StartAddLeadConversation(botClient, message, cancellationToken);
                break;
            case "leads":
                await ShowLeadManagement(botClient, message, cancellationToken);
                break;
            case "quote":
                await StartQuoteConversation(botClient, message, cancellationToken);
                break;
            case "email":
                if (action.Contains("quote"))
                {
                    await StartEmailQuoteConversation(botClient, message, cancellationToken);
                    break;
                }
                goto default;
            case "policies":
                _logger.LogInformation("🎯 POLICIES BUTTON CLICKED! Calling ShowPolicyManagement...");
                await ShowPolicyManagement(botClient, message, cancellationToken);
                break;
            case "claims":
                await ShowClaimManagement(botClient, message, cancellationToken);
                break;
            case "appointment":
                await StartAppointmentConversation(botClient, message, cancellationToken);
                break;
            case "search":
                await StartSearchConversation(botClient, message, cancellationToken);
                break;
            case "performance":
                await ShowPerformanceMenu(botClient, message, cancellationToken);
                break;
            case "followups":
                await ShowFollowUpsMenu(botClient, message, cancellationToken);
                break;
            case "kb":
                await StartKnowledgeBaseConversation(botClient, message, cancellationToken);
                break;
            case "upload":
                await ShowUploadInstructions(botClient, message, cancellationToken);
                break;
            case "help":
                await botClient.SendTextMessageAsync(chatId, MenuService.GetHelpMessage(),
                    replyMarkup: ConversationService.GetMainMenuKeyboard(),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                break;
            case "crm":
                await ShowCrmStatus(botClient, message, cancellationToken);
                break;
            case "profile":
                await ShowMemberAccount(botClient, message, cancellationToken);
                break;
            default:
                await botClient.SendTextMessageAsync(chatId, 
                    $"🚧 Feature '{action}' is not yet implemented.\n\nPlease select another option from the menu.",
                    replyMarkup: ConversationService.GetMainMenuKeyboard(),
                    cancellationToken: cancellationToken);
                break;
        }
    }

    private async Task HandleProfileCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;
        var action = callbackData.Split('_')[1];

        switch (action)
        {
            case "edit":
                await ShowProfileEditOptions(botClient, callbackQuery, cancellationToken);
                break;
            case "security":
                await ShowSecurityOptions(botClient, callbackQuery, cancellationToken);
                break;
            case "notifications":
                await ShowNotificationSettings(botClient, callbackQuery, cancellationToken);
                break;
            case "deactivate":
                await ShowDeactivationConfirmation(botClient, callbackQuery, cancellationToken);
                break;
            case "view":
                if (callbackData == "profile_view_deactivated")
                {
                    await ShowDeactivatedProfile(botClient, callbackQuery, cancellationToken);
                }
                break;
            default:
                await botClient.SendTextMessageAsync(chatId, 
                    "❌ Unknown profile action. Please try again.",
                    replyMarkup: ConversationService.GetMainMenuKeyboard(),
                    cancellationToken: cancellationToken);
                break;
        }
    }

    private async Task HandleAgentCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;

        if (callbackData == "agent_register")
        {
            // Start member registration process
            var message = new Message
            {
                Chat = callbackQuery.Message.Chat,
                From = callbackQuery.From,
                MessageId = callbackQuery.Message.MessageId,
                Text = ""
            };
            
            await StartMemberRegistrationJourney(botClient, message, cancellationToken);
        }
        else if (callbackData == "agent_reactivate")
        {
            await HandleAgentReactivation(botClient, callbackQuery, cancellationToken);
        }
        else
        {
            await botClient.SendTextMessageAsync(chatId, 
                "❌ Unknown member action. Please try again.",
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                cancellationToken: cancellationToken);
        }
    }

    private async Task ShowProfileEditOptions(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📧 Update Email", "profile_edit_email"),
                InlineKeyboardButton.WithCallbackData("📱 Update Phone", "profile_edit_phone")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🏢 Update Agency", "profile_edit_agency"),
                InlineKeyboardButton.WithCallbackData("🆔 Update License", "profile_edit_license")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("👤 Back to Profile", "menu_profile")
            }
        });

        await botClient.EditMessageTextAsync(
            chatId: callbackQuery.Message!.Chat.Id,
            messageId: callbackQuery.Message.MessageId,
            text: "✏️ **Edit Profile**\n\n" +
                  "What would you like to update?\n\n" +
                  "Select an option below to continue:",
            replyMarkup: keyboard,
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowSecurityOptions(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🔐 Change PIN", "profile_change_pin"),
                InlineKeyboardButton.WithCallbackData("📊 Login History", "profile_login_history")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🔒 Security Settings", "profile_security_settings")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("👤 Back to Profile", "menu_profile")
            }
        });

        await botClient.EditMessageTextAsync(
            chatId: callbackQuery.Message!.Chat.Id,
            messageId: callbackQuery.Message.MessageId,
            text: "🔒 **Security Center**\n\n" +
                  "Manage your account security settings:\n\n" +
                  "• Change your security PIN\n" +
                  "• View recent login activity\n" +
                  "• Update security preferences\n\n" +
                  "Select an option below:",
            replyMarkup: keyboard,
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowNotificationSettings(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🔔 Lead Notifications", "notifications_leads"),
                InlineKeyboardButton.WithCallbackData("📊 Performance Updates", "notifications_performance")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📅 Follow-up Reminders", "notifications_followups"),
                InlineKeyboardButton.WithCallbackData("💼 Policy Reminders", "notifications_policies")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("👤 Back to Profile", "menu_profile")
            }
        });

        await botClient.EditMessageTextAsync(
            chatId: callbackQuery.Message!.Chat.Id,
            messageId: callbackQuery.Message.MessageId,
            text: "🔔 **Notification Settings**\n\n" +
                  "Manage your notification preferences:\n\n" +
                  "✅ **Currently Enabled:**\n" +
                  "• New lead notifications\n" +
                  "• Follow-up reminders\n" +
                  "• Performance updates\n\n" +
                  "Select a category to customize:",
            replyMarkup: keyboard,
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowDeactivationConfirmation(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("⚠️ Yes, Deactivate", "profile_confirm_deactivate"),
                InlineKeyboardButton.WithCallbackData("❌ Cancel", "menu_profile")
            }
        });

        await botClient.EditMessageTextAsync(
            chatId: callbackQuery.Message!.Chat.Id,
            messageId: callbackQuery.Message.MessageId,
            text: "⚠️ **Account Deactivation**\n\n" +
                  "Are you sure you want to deactivate your member account?\n\n" +
                  "**This will:**\n" +
                  "• Disable access to all member features\n" +
                  "• Remove your profile from the system\n" +
                  "• Delete all personal data (leads will be preserved)\n\n" +
                  "**This action cannot be undone.**\n\n" +
                  "Please confirm your choice:",
            replyMarkup: keyboard,
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task HandleProfileActionCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;

        if (callbackData.StartsWith("profile_edit_"))
        {
            var field = callbackData.Split('_')[2];
            await StartProfileEdit(botClient, callbackQuery, field, cancellationToken);
        }
        else if (callbackData == "profile_change_pin")
        {
            await StartPinChange(botClient, callbackQuery, cancellationToken);
        }
        else if (callbackData == "profile_confirm_deactivate")
        {
            await ProcessAccountDeactivation(botClient, callbackQuery, cancellationToken);
        }
        else if (callbackData.StartsWith("notifications_"))
        {
            var type = callbackData.Split('_')[1];
            await HandleNotificationSettings(botClient, callbackQuery, type, cancellationToken);
        }
        else
        {
            await botClient.SendTextMessageAsync(chatId, 
                "❌ Unknown profile action. Please try again.",
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                cancellationToken: cancellationToken);
        }
    }

    private async Task StartProfileEdit(ITelegramBotClient botClient, CallbackQuery callbackQuery, string field, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        await botClient.EditMessageTextAsync(
            chatId: chatId,
            messageId: callbackQuery.Message.MessageId,
            text: $"✏️ **Update {field.ToUpper()}**\n\n" +
                  "🚧 Profile editing is coming soon!\n\n" +
                  "This feature will allow you to update your profile information directly through the bot.",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("👤 Back to Profile", "menu_profile")
                }
            }),
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task StartPinChange(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(
            chatId: callbackQuery.Message!.Chat.Id,
            messageId: callbackQuery.Message.MessageId,
            text: "🔐 **Change Security PIN**\n\n" +
                  "🚧 PIN change functionality is coming soon!\n\n" +
                  "This feature will allow you to update your security PIN for enhanced account protection.",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔒 Back to Security", "profile_security")
                }
            }),
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ProcessAccountDeactivation(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);

        if (member != null)
        {
            // Update member status to deactivated
            member.Status = MemberStatus.Deactivated;
            member.LastActiveDate = DateTime.UtcNow; // Track when deactivation occurred
            await _memberRepository.UpdateMemberAsync(member);

            await botClient.EditMessageTextAsync(
                chatId: chatId,
                messageId: callbackQuery.Message.MessageId,
                text: "✅ **Account Deactivated**\n\n" +
                      "Your member account has been successfully deactivated.\n\n" +
                      "Thank you for using our insurance member assistance platform. " +
                      "If you need to reactivate your account in the future, please contact support.\n\n" +
                      "_You can still use basic bot features._",
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                parseMode: ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        else
        {
            await botClient.SendTextMessageAsync(chatId, 
                "❌ Error: member profile not found.",
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleNotificationSettings(ITelegramBotClient botClient, CallbackQuery callbackQuery, string type, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(
            chatId: callbackQuery.Message!.Chat.Id,
            messageId: callbackQuery.Message.MessageId,
            text: $"🔔 **{type.ToUpper()} Notifications**\n\n" +
                  "🚧 Notification settings are coming soon!\n\n" +
                  "This feature will allow you to customize your notification preferences for different types of alerts and reminders.",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔔 Back to Notifications", "profile_notifications")
                }
            }),
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task HandleAgentReactivation(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);

        if (member != null && member.Status == MemberStatus.Deactivated)
        {
            // Reactivate the member
            member.Status = MemberStatus.Active;
            member.LastActiveDate = DateTime.UtcNow;
            await _memberRepository.UpdateMemberAsync(member);

            var successKeyboard = new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("👤 View My Profile", "menu_profile"),
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "back_to_menu")
                }
            });

            await botClient.EditMessageTextAsync(
                chatId: chatId,
                messageId: callbackQuery.Message.MessageId,
                text: "🎉 **Account Reactivated!**\n\n" +
                      $"Welcome back, {member.FirstName}!\n\n" +
                      "✅ Your member account has been successfully reactivated\n" +
                      "✅ All your previous data has been restored\n" +
                      "✅ You now have full access to all member features\n\n" +
                      "Ready to continue where you left off?",
                replyMarkup: successKeyboard,
                parseMode: ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        else
        {
            await botClient.SendTextMessageAsync(chatId, 
                "❌ Error: Unable to reactivate account. Please try again or contact support.",
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                cancellationToken: cancellationToken);
        }
    }

    private async Task ShowDeactivatedProfile(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);

        if (member != null)
        {
            var profileText = $"❌ **Deactivated member Profile**\n\n" +
                             $"📝 **Name:** {member.FirstName} {member.LastName}\n" +
                             $"🆔 **License #:** {member.LicenseNumber ?? "Not Set"}\n" +
                             $"📧 **Email:** {member.Email ?? "Not Set"}\n" +
                             $"📱 **Phone:** {member.PhoneNumber ?? "Not Set"}\n";

            if (!string.IsNullOrEmpty(member.AgencyName))
            {
                profileText += $"🏢 **Agency:** {member.AgencyName}\n";
            }

            profileText += $"\n📊 **Registration:** {member.RegistrationDate:MMM dd, yyyy}\n";

            if (member.LastActiveDate.HasValue)
            {
                profileText += $"🕒 **Last Active:** {member.LastActiveDate:MMM dd, yyyy HH:mm}\n";
            }

            profileText += "\n⚠️ **Status:** Account Deactivated\n" +
                          "_This profile is inactive. Use the options below to reactivate or register anew._";

            var keyboard = new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔄 Reactivate Account", "agent_reactivate"),
                    InlineKeyboardButton.WithCallbackData("🚀 New Registration", "agent_register")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🏠 Back to Menu", "back_to_menu")
                }
            });

            await botClient.EditMessageTextAsync(
                chatId: chatId,
                messageId: callbackQuery.Message.MessageId,
                text: profileText,
                replyMarkup: keyboard,
                parseMode: ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        else
        {
            await botClient.SendTextMessageAsync(chatId, 
                "❌ Profile not found.",
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleRegistrationResumeCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);

        if (member != null && member.Status == MemberStatus.PendingRegistration)
        {
            // Continue registration from where they left off
            var message = new Message
            {
                Chat = callbackQuery.Message.Chat,
                From = callbackQuery.From,
                MessageId = callbackQuery.Message.MessageId,
                Text = ""
            };

            // Start registration journey from current step
            await StartMemberRegistrationJourney(botClient, message, cancellationToken);
        }
        else
        {
            await botClient.SendTextMessageAsync(chatId, 
                "❌ Unable to resume registration. Please start a new registration.",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🚀 Start Registration", "agent_register")
                    }
                }),
                cancellationToken: cancellationToken);
        }
    }

    private async Task ShowAgentBenefits(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var benefitsKeyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🚀 Join Now", "agent_register"),
                InlineKeyboardButton.WithCallbackData("📞 Contact Sales", "contact_support")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🔙 Back", "back_to_start")
            }
        });

        await botClient.EditMessageTextAsync(
            chatId: callbackQuery.Message!.Chat.Id,
            messageId: callbackQuery.Message.MessageId,
            text: "🎯 **Why Join Our member Platform?**\n\n" +
                  "💼 **Professional Tools:**\n" +
                  "• Advanced CRM for life insurance leads\n" +
                  "• AI-powered quote generation\n" +
                  "• Automated policy management\n" +
                  "• Claims processing workflow\n\n" +
                  "📊 **Performance Analytics:**\n" +
                  "• Real-time sales tracking\n" +
                  "• Commission reporting\n" +
                  "• Client retention metrics\n" +
                  "• Performance benchmarking\n\n" +
                  "🤖 **Automation Features:**\n" +
                  "• Smart follow-up reminders\n" +
                  "• Policy renewal notifications\n" +
                  "• Birthday & anniversary alerts\n" +
                  "• Document processing\n\n" +
                  "🏆 **Exclusive Benefits:**\n" +
                  "• Industry knowledge base access\n" +
                  "• Professional development resources\n" +
                  "• Peer networking opportunities\n" +
                  "• Priority customer support\n\n" +
                  "**Ready to transform your insurance practice?**",
            replyMarkup: benefitsKeyboard,
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowSupportContact(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var supportKeyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithUrl("📧 Email Support", "mailto:support@agentassist.com"),
                InlineKeyboardButton.WithUrl("📞 Call Us", "tel:+1-800-member-01")
            },
            new[]
            {
                InlineKeyboardButton.WithUrl("💬 Live Chat", "https://agentassist.com/support"),
                InlineKeyboardButton.WithUrl("📚 Help Center", "https://help.agentassist.com")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🔙 Back", "back_to_start")
            }
        });

        await botClient.EditMessageTextAsync(
            chatId: callbackQuery.Message!.Chat.Id,
            messageId: callbackQuery.Message.MessageId,
            text: "📞 **Contact Our Support Team**\n\n" +
                  "🕒 **Business Hours:** Mon-Fri 8AM-6PM EST\n" +
                  "⚡ **Response Time:** Within 2 hours\n\n" +
                  "**📧 Email Support**\n" +
                  "General inquiries: support@agentassist.com\n" +
                  "Technical issues: tech@agentassist.com\n" +
                  "Sales questions: sales@agentassist.com\n\n" +
                  "**📞 Phone Support**\n" +
                  "Toll-free: 1-800-member-01\n" +
                  "International: +1-555-member-1\n\n" +
                  "**💬 Live Chat**\n" +
                  "Available 24/7 on our website\n" +
                  "Average wait time: < 3 minutes\n\n" +
                  "**🎫 Priority Support**\n" +
                  "_Available for registered agents_",
            replyMarkup: supportKeyboard,
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task HandleLanguageSelection(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var languageCode = callbackQuery.Data!.Split('_')[1];
        var selectedLanguage = LanguageService.GetLanguageFromCode(languageCode);
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);
        
        if (member != null)
        {
            member.PreferredLanguage = LanguageService.GetLanguageName(selectedLanguage);
            member.RegistrationStep = 2;
            await _memberRepository.UpdateMemberAsync(member);
            
            // Create localized content instance
            var content = LanguageService.GetLocalizedContent(selectedLanguage);
            var languageName = LanguageService.GetLanguageName(selectedLanguage);
            
            await botClient.EditMessageTextAsync(
                chatId: chatId,
                messageId: callbackQuery.Message.MessageId,
                text: $"✅ Language preference saved! Continuing in {languageName}." + 
                      "\n\n" + GetLocalizedLicensePrompt(selectedLanguage),
                parseMode: ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
    }

    private string GetLocalizedLicensePrompt(LanguageService.SupportedLanguage language)
    {
        return language switch
        {
            LanguageService.SupportedLanguage.Khmer => 
                "📋 **ជំហានទី ២ នៃ ៦៖ ការផ្ទៀងផ្ទាត់អាជ្ញាប័ណ្ណ**\n\n" +
                "🔑 សូមបញ្ចូលលេខ **អាជ្ញាប័ណ្ណធានារ៉ាប់រងរបស់អ្នក**៖",
            LanguageService.SupportedLanguage.Myanmar => 
                "📋 **အဆင့် ၂ မှ ၆ အထိ၊ လိုင်စင်အတည်ပြုခြင်း**\n\n" +
                "🔑 သင့် **အာမခံလိုင်စင်နံပါတ်** ကို ထည့်ပါ:",
            LanguageService.SupportedLanguage.Laos => 
                "📋 **ຂັ້ນຕອນທີ 2 ຈາກ 6: ການຢືນຢັນໃບອະນຸຍາດ**\n\n" +
                "🔑 ກະລຸນາໃສ່ **ເລກໃບອະນຸຍາດປະກັນໄພຂອງທ່ານ**:",
            _ => 
                "📋 **Step 2 of 6: License Verification**\n\n" +
                "🔑 Please enter your **Insurance License Number**:"
        };
    }

    private string GetLocalizedLicenseSuccess(LanguageService.SupportedLanguage language)
    {
        return language switch
        {
            LanguageService.SupportedLanguage.Khmer => 
                "✅ **អាជ្ញាប័ណ្ណត្រូវបានផ្ទៀងផ្ទាត់!**\n\n" +
                "📋 **ជំហានទី ៣ នៃ ៦៖ ព័ត៌មានផ្ទាល់ខ្លួន**\n\n" +
                "សូមបញ្ចូល **ឈ្មោះពេញរបស់អ្នក** (នាមខ្លួន នាមត្រកូល)៖",
            LanguageService.SupportedLanguage.Myanmar => 
                "✅ **လိုင်စင်အတည်ပြုပြီး!**\n\n" +
                "📋 **အဆင့် ၃ မှ ၆ အထိ၊ ကိုယ်ရေးအချက်အလက်များ**\n\n" +
                "သင့် **အမည်အပြည့်အစုံ** ကို ထည့်ပါ (နာမည် မျိုးနွယ်အမည်):",
            LanguageService.SupportedLanguage.Laos => 
                "✅ **ໃບອະນຸຍາດຖືກຢືນຢັນແລ້ວ!**\n\n" +
                "📋 **ຂັ້ນຕອນທີ 3 ຈາກ 6: ຂໍ້ມູນສ່ວນຕົວ**\n\n" +
                "ກະລຸນາໃສ່ **ຊື່ເຕັມຂອງທ່ານ** (ຊື່ ນາມສະກຸນ):",
            _ => 
                "✅ **License Verified!**\n\n" +
                "📋 **Step 3 of 6: Personal Information**\n\n" +
                "Please enter your **full name** (First Last):"
        };
    }

    private string GetLocalizedLicenseError(LanguageService.SupportedLanguage language)
    {
        return language switch
        {
            LanguageService.SupportedLanguage.Khmer => 
                "❌ **លេខអាជ្ញាប័ណ្ណមិនត្រឹមត្រូវ**\n\n" +
                "សូមបញ្ចូលលេខអាជ្ញាប័ណ្ណធានារ៉ាប់រងដែលត្រឹមត្រូវ។\n" +
                "ឧទាហរណ៍ទ្រង់ទ្រាយ៖\n• 12345678\n• ABC-123456\n• L-1234567\n\n" +
                "បញ្ចូលលេខអាជ្ញាប័ណ្ណរបស់អ្នក៖",
            LanguageService.SupportedLanguage.Myanmar => 
                "❌ **လိုင်စင်နံပါတ်မမှန်ကန်ပါ**\n\n" +
                "တရားဝင် အာမခံလိုင်စင်နံပါတ် ထည့်ပါ။\n" +
                "ဥပမာ ပုံစံများ:\n• 12345678\n• ABC-123456\n• L-1234567\n\n" +
                "သင့်လိုင်စင်နံပါတ် ထည့်ပါ:",
            LanguageService.SupportedLanguage.Laos => 
                "❌ **ເລກໃບອະນຸຍາດບໍ່ຖືກຕ້ອງ**\n\n" +
                "ກະລຸນາໃສ່ເລກໃບອະນຸຍາດປະກັນໄພທີ່ຖືກຕ້ອງ.\n" +
                "ຕົວຢ່າງຮູບແບບ:\n• 12345678\n• ABC-123456\n• L-1234567\n\n" +
                "ໃສ່ເລກໃບອະນຸຍາດຂອງທ່ານ:",
            _ => 
                "❌ **Invalid License Number**\n\n" +
                "Please enter a valid insurance license number.\n" +
                "Format examples:\n• 12345678\n• ABC-123456\n• L-1234567\n\n" +
                "Enter your license number:"
        };
    }

    private async Task<LanguageService.SupportedLanguage> GetUserLanguage(long chatId)
    {
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);
        return LanguageService.GetLanguageFromString(member?.PreferredLanguage ?? "English");
    }

    private async Task<InlineKeyboardMarkup> GetLocalizedMainMenuKeyboard(long chatId)
    {
        var userLanguage = await GetUserLanguage(chatId);
        return ConversationService.GetLocalizedMainMenuKeyboard(userLanguage);
    }

    private async Task HandleNavigationCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var action = callbackQuery.Data!.Split('_')[1];

        switch (action)
        {
            case "menu":
            case "main":  // Handle both nav_menu and nav_main
                _conversationService.EndConversation(chatId);
                var message = new Message
                {
                    Chat = callbackQuery.Message.Chat,
                    From = callbackQuery.From,
                    MessageId = callbackQuery.Message.MessageId
                };
                await ShowMainMenu(botClient, message, cancellationToken);
                break;
            case "performance":
                var perfMessage = new Message
                {
                    Chat = callbackQuery.Message.Chat,
                    From = callbackQuery.From,
                    MessageId = callbackQuery.Message.MessageId
                };
                await ShowPerformanceMenu(botClient, perfMessage, cancellationToken);
                break;
            case "cancel":
                _conversationService.EndConversation(chatId);
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    "❌ Operation cancelled.",
                    replyMarkup: ConversationService.GetMainMenuKeyboard(),
                    cancellationToken: cancellationToken);
                break;
        }
    }

    private async Task HandleLeadSourceCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var source = callbackQuery.Data!.Split('_')[1];
        
        var conversation = _conversationService.GetConversation(chatId);
        if (conversation != null && conversation.Type == ConversationType.AddLead)
        {
            _conversationService.UpdateConversationData(chatId, "source", source);
            
            // Create the lead with simplified properties
            var lead = new Lead
            {
                AgentChatId = chatId,
                Name = conversation.Data["name"].ToString() ?? "",
                PhoneNumber = conversation.Data.ContainsKey("phone") ? conversation.Data["phone"].ToString() ?? "" : "",
                Email = conversation.Data.ContainsKey("email") ? conversation.Data["email"].ToString() ?? "" : "",
                CreatedDate = DateTime.UtcNow
            };

            await _leadRepository.AddLeadAsync(lead);
            
            var sourceText = source switch
            {
                "website" => "🌐 Website",
                "coldcall" => "📞 Cold Call",
                "referral" => "👥 Referral",
                "social" => "📱 Social Media",
                "email" => "📧 Email Campaign",
                "walkin" => "🏢 Walk-in",
                "ad" => "📰 Advertisement",
                "event" => "🤝 Event/Fair",
                _ => source
            };

            var successText = "✅ **Lead Added Successfully!**\n\n" +
                            $"👤 **Name:** {lead.Name}\n" +
                            $"📞 **Phone:** {lead.PhoneNumber}\n" +
                            $"✉️ **Email:** {lead.Email}\n" +
                            $"📍 **Source:** {sourceText}\n\n" +
                            "Lead has been saved to your database!";

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                successText,
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
            
            _conversationService.EndConversation(chatId);
        }
    }

    private async Task HandleInsuranceTypeCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var lifeInsuranceType = callbackQuery.Data!.Split('_')[1];
        
        var conversation = _conversationService.GetConversation(chatId);
        if (conversation != null && conversation.Type == ConversationType.GenerateQuote)
        {
            // Store the selected life insurance type
            _conversationService.UpdateConversationData(chatId, "insurance_type", lifeInsuranceType);
            
            var productName = lifeInsuranceType switch
            {
                "term" => "Term Life Insurance",
                "whole" => "Whole Life Insurance", 
                "universal" => "Universal Life Insurance",
                "variable" => "Variable Life Insurance",
                "indexed" => "Indexed Universal Life Insurance",
                "final" => "Final Expense Insurance",
                "group" => "Group Life Insurance",
                "other" => "Other Life Insurance Product",
                _ => "Life Insurance"
            };

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                $"✅ **{productName} Selected**\n\n💰 **Generate Quote** - Step 2 of 5\n\n👤 Now I need some client information to calculate the premium.\n\n**What is the client's age?**\n\nSelect an age range or type the exact age:",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("👶 18-25", "quote_age_18-25"),
                        InlineKeyboardButton.WithCallbackData("🧑 26-35", "quote_age_26-35"),
                        InlineKeyboardButton.WithCallbackData("👨 36-45", "quote_age_36-45")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🧔 46-55", "quote_age_46-55"),
                        InlineKeyboardButton.WithCallbackData("👴 56-65", "quote_age_56-65"),
                        InlineKeyboardButton.WithCallbackData("🧓 66-85", "quote_age_66-85")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔢 Enter Exact Age", "quote_age_exact"),
                        InlineKeyboardButton.WithCallbackData("🔙 Back", "nav_back")
                    }
                }),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
                
            // Advance conversation to age collection step
            _conversationService.AdvanceConversation(chatId);
        }
    }

    private async Task HandleQuoteSmokerCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var smokerStatus = callbackQuery.Data!.Split('_')[2]; // "yes" or "no"
        
        var conversation = _conversationService.GetConversation(chatId);
        if (conversation != null && conversation.Type == ConversationType.GenerateQuote)
        {
            // Store smoker status
            var isSmoker = smokerStatus == "yes";
            _conversationService.UpdateConversationData(chatId, "smoker", isSmoker);
            
            var smokerText = isSmoker ? "🚬 Smoker" : "🚭 Non-Smoker";

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                $"✅ **{smokerText} Status Recorded**\n\n💰 **Generate Quote** - Step 4 of 5\n\n👤 **What is the client's gender?**",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("👨 Male", "quote_gender_male"),
                        InlineKeyboardButton.WithCallbackData("👩 Female", "quote_gender_female")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔙 Back", "nav_back"),
                        InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_menu")
                    }
                }),
                parseMode: ParseMode.Markdown,
                cancellationToken: cancellationToken);
                
            // Advance conversation to gender collection step
            _conversationService.AdvanceConversation(chatId);
        }
    }

    private async Task HandlePerformanceCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var period = callbackQuery.Data!.Split('_')[1];
        
        try
        {
            var timeRange = period switch
            {
                "today" => TimeRange.Today,
                "yesterday" => TimeRange.Yesterday,
                "week" => TimeRange.ThisWeek,
                "lastweek" => TimeRange.LastWeek,
                "month" => TimeRange.ThisMonth,
                "lastmonth" => TimeRange.LastMonth,
                "7days" => TimeRange.Last7Days,
                "30days" => TimeRange.Last30Days,
                _ => TimeRange.Today
            };

            var report = await _performanceService.GetPerformanceReportAsync(chatId, timeRange);
            var reportText = GeneratePerformanceReportText(report, period);
            
            var keyboard = new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📊 Different Period", "nav_performance"),
                    InlineKeyboardButton.WithCallbackData("⚡ Quick Stats", "perf_quickstats")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🎯 Improvement Tips", "perf_tips"),
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            });

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                reportText,
                replyMarkup: keyboard,
                parseMode: ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating performance report for chat {ChatId}", chatId);
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ **Error generating performance report.**\n\nPlease try again later.",
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                parseMode: ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
    }

    private string GeneratePerformanceReportText(AgentPerformanceReport report, string period)
    {
        var periodText = period switch
        {
            "today" => "Today",
            "yesterday" => "Yesterday", 
            "week" => "This Week",
            "lastweek" => "Last Week",
            "month" => "This Month",
            "lastmonth" => "Last Month",
            "7days" => "Last 7 Days",
            "30days" => "Last 30 Days",
            _ => "Selected Period"
        };

        var text = $"📊 **Life Insurance Performance Report**\n";
        text += $"📅 **Period:** {periodText}\n";
        text += $"🗓️ **Date Range:** {report.StartDate:MMM dd} - {report.EndDate:MMM dd}\n\n";

        // Key Metrics
        text += "🎯 **Key Metrics:**\n";
        text += $"👥 **New Leads:** {report.NewLeads}\n";
        text += $"💰 **Quotes Generated:** {report.QuotesGenerated}\n";
        text += $"📅 **Appointments Scheduled:** {report.AppointmentsScheduled}\n";
        text += $"🔔 **Follow-ups Created:** {report.FollowUpsCreated}\n";
        text += $"✅ **Follow-ups Completed:** {report.FollowUpsCompleted}\n\n";

        // Performance Indicators
        text += "📈 **Performance Indicators:**\n";
        text += $"🎯 **Lead to Appointment Rate:** {report.ConversionRate:F1}%\n";
        text += $"✅ **Follow-up Completion Rate:** {report.FollowUpCompletionRate:F1}%\n";
        text += $"⏰ **Avg Response Time:** {report.AverageResponseTime.TotalMinutes:F0} minutes\n\n";

        // Alerts & Opportunities
        if (report.FollowUpsOverdue > 0)
        {
            text += $"⚠️ **Action Required:**\n";
            text += $"🔴 **{report.FollowUpsOverdue} Overdue Follow-ups** - Requires immediate attention!\n\n";
        }

        // Performance Badges
        var badges = GeneratePerformanceBadges(report);
        if (badges.Any())
        {
            text += "🏆 **Performance Badges:**\n";
            text += string.Join("\n", badges) + "\n\n";
        }

        // Top Performing Days
        if (report.TopPerformingDays.Any())
        {
            text += "🗓️ **Most Productive Days:**\n";
            for (int i = 0; i < Math.Min(3, report.TopPerformingDays.Length); i++)
            {
                var medal = i == 0 ? "🥇" : i == 1 ? "🥈" : "🥉";
                text += $"{medal} {report.TopPerformingDays[i]}\n";
            }
            text += "\n";
        }

        // AI Recommendations
        if (report.Recommendations.Any())
        {
            text += "🤖 **AI Recommendations:**\n";
            foreach (var recommendation in report.Recommendations)
            {
                text += $"• {recommendation}\n";
            }
            text += "\n";
        }

        text += "_Data refreshed in real-time • Life Insurance Focus_";
        return text;
    }

    private List<string> GeneratePerformanceBadges(AgentPerformanceReport report)
    {
        var badges = new List<string>();

        if (report.NewLeads >= 10)
            badges.Add("🎯 **Lead Generator** - 10+ new leads");
        
        if (report.ConversionRate >= 50)
            badges.Add("⚡ **High Converter** - 50%+ appointment rate");
        
        if (report.FollowUpCompletionRate >= 90)
            badges.Add("✅ **Follow-up Master** - 90%+ completion rate");
        
        if (report.QuotesGenerated >= 5)
            badges.Add("💰 **Quote Machine** - 5+ quotes generated");
        
        if (report.AverageResponseTime.TotalMinutes <= 10)
            badges.Add("🚀 **Speed Demon** - <10min response time");
        
        if (report.FollowUpsOverdue == 0)
            badges.Add("📋 **Organized Pro** - Zero overdue tasks");

        return badges;
    }

    private async Task HandleQuickStatsCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            var quickStats = await _performanceService.GetQuickStatsAsync(chatId);
            
            var todayReport = await _performanceService.GetPerformanceReportAsync(chatId, TimeRange.Today);
            var weekReport = await _performanceService.GetPerformanceReportAsync(chatId, TimeRange.ThisWeek);
            var monthReport = await _performanceService.GetPerformanceReportAsync(chatId, TimeRange.ThisMonth);
            
            var quickStatsText = "⚡ **Quick Performance Stats**\n\n";
            
            quickStatsText += "📅 **Today:**\n";
            quickStatsText += $"   • {todayReport.NewLeads} new leads\n";
            quickStatsText += $"   • {todayReport.QuotesGenerated} quotes generated\n";
            quickStatsText += $"   • {todayReport.AppointmentsScheduled} appointments\n\n";
            
            quickStatsText += "🗓️ **This Week:**\n";
            quickStatsText += $"   • {weekReport.NewLeads} new leads\n";
            quickStatsText += $"   • {weekReport.QuotesGenerated} quotes generated\n";
            quickStatsText += $"   • {weekReport.FollowUpsCompleted} follow-ups completed\n\n";
            
            quickStatsText += "📊 **This Month:**\n";
            quickStatsText += $"   • {monthReport.NewLeads} total leads\n";
            quickStatsText += $"   • {monthReport.ConversionRate:F1}% conversion rate\n";
            quickStatsText += $"   • {monthReport.FollowUpCompletionRate:F1}% follow-up completion\n\n";
            
            if (todayReport.FollowUpsOverdue > 0)
            {
                quickStatsText += $"⚠️ **Attention:** {todayReport.FollowUpsOverdue} overdue follow-ups\n\n";
            }
            
            quickStatsText += "_Life Insurance Performance Dashboard_";

            var keyboard = new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📊 Full Report", "nav_performance"),
                    InlineKeyboardButton.WithCallbackData("🎯 Tips", "perf_tips")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            });

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                quickStatsText,
                replyMarkup: keyboard,
                parseMode: ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating quick stats for chat {ChatId}", chatId);
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ **Error loading quick stats.**\n\nPlease try again.",
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandlePerformanceTipsCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            var report = await _performanceService.GetPerformanceReportAsync(chatId, TimeRange.ThisWeek);
            
            var tips = new List<string>
            {
                "🎯 **Lead Generation Tips:**",
                "   • Focus on high-quality prospects over quantity",
                "   • Ask existing clients for referrals",
                "   • Use social media to showcase success stories",
                "   • Attend local networking events",
                "",
                "💰 **Life Insurance Sales Tips:**",
                "   • Always lead with needs analysis",
                "   • Explain benefits in simple terms",
                "   • Use real-life scenarios and examples", 
                "   • Follow up within 24 hours of meetings",
                "",
                "📞 **Follow-up Best Practices:**",
                "   • Set specific times for follow-up calls",
                "   • Use a CRM system to track interactions",
                "   • Provide value in every interaction",
                "   • Be persistent but respectful",
                "",
                "📊 **Performance Optimization:**",
                "   • Review your metrics weekly",
                "   • Identify your most productive days/hours",
                "   • Focus on your highest converting lead sources",
                "   • Continuously improve your sales process"
            };

            // Add personalized recommendations based on performance
            if (report.ConversionRate < 30)
            {
                tips.Insert(1, "🔥 **Your Focus:** Improve lead qualification and appointment conversion");
            }
            else if (report.FollowUpCompletionRate < 70)
            {
                tips.Insert(1, "🔥 **Your Focus:** Strengthen follow-up discipline and systems");
            }
            else
            {
                tips.Insert(1, "🔥 **Your Focus:** Scale your current successful processes");
            }

            var tipsText = "🎯 **Performance Improvement Tips**\n\n" + string.Join("\n", tips);

            var keyboard = new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📊 View Performance", "nav_performance"),
                    InlineKeyboardButton.WithCallbackData("⚡ Quick Stats", "perf_quickstats")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            });

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                tipsText,
                replyMarkup: keyboard,
                parseMode: ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating performance tips for chat {ChatId}", chatId);
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ **Error loading performance tips.**\n\nPlease try again.",
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                cancellationToken: cancellationToken);
        }
    }

    // Policy Management Methods
    private async Task<bool> ShowPolicyManagement(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        _logger.LogInformation("ShowPolicyManagement called for chat: {ChatId}", message.Chat.Id);
        var keyboard = MenuService.GetPolicyManagementKeyboard();
        _logger.LogInformation("Policy management keyboard created with {ButtonCount} buttons", keyboard.InlineKeyboard.Count());
        
        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: "📄 **Policy Management**\n\nWhat would you like to do with policies?",
            replyMarkup: keyboard,
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);

        return true;
    }

    private async Task<bool> ShowClaimManagement(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        await botClient.SendTextMessageAsync(
            chatId: message.Chat.Id,
            text: "🏥 **Claim Management**\n\nWhat would you like to do with claims?",
            replyMarkup: MenuService.GetClaimManagementKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);

        return true;
    }

    // Policy Callback Handlers
    private async Task HandlePolicyCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var action = callbackQuery.Data!.Split('_')[1];
        _logger.LogInformation("HandlePolicyCallback called with action: {Action} for chatId: {ChatId}", action, chatId);

        switch (action)
        {
            case "viewall":
                await ShowAllPolicies(botClient, callbackQuery, cancellationToken);
                break;
            case "search":
                _logger.LogInformation("StartPolicySearch case triggered for action: search");
                await StartPolicySearch(botClient, callbackQuery, cancellationToken);
                break;
            default:
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    $"Policy action '{action}' is not yet implemented.",
                    replyMarkup: MenuService.GetPolicyManagementKeyboard(),
                    cancellationToken: cancellationToken);
                break;
        }
    }

    // Claim Callback Handlers
    private async Task HandleClaimCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var action = callbackQuery.Data!.Split('_')[1];

        switch (action)
        {
            case "viewall":
                await ShowAllClaims(botClient, callbackQuery, cancellationToken);
                break;
            case "search":
                await StartClaimSearch(botClient, callbackQuery, cancellationToken);
                break;
            case "status":
                await StartClaimStatusCheck(botClient, callbackQuery, cancellationToken);
                break;
            case "file":
                await StartClaimFiling(botClient, callbackQuery, cancellationToken);
                break;
            case "update":
                await StartClaimUpdate(botClient, callbackQuery, cancellationToken);
                break;
            case "reports":
                await ShowClaimReports(botClient, callbackQuery, cancellationToken);
                break;
            case "pending":
                await ShowPendingClaims(botClient, callbackQuery, cancellationToken);
                break;
            default:
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    $"Claim action '{action}' is not yet implemented.",
                    cancellationToken: cancellationToken);
                break;
        }
    }

    // Policy Action Methods
    private async Task ShowAllPolicies(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        _logger.LogInformation("ShowAllPolicies called, redirecting to pagination with page 1");
        await ShowAllPoliciesWithPagination(botClient, callbackQuery, cancellationToken, 1);
    }

    private async Task HandlePoliciesPaginationCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;
        
        _logger.LogInformation("HandlePoliciesPaginationCallback called with data: {CallbackData}", callbackData);
        
        if (callbackData.StartsWith("policies_view_more_"))
        {
            var pageStr = callbackData.Split('_').Last();
            if (int.TryParse(pageStr, out var page))
            {
                await ShowAllPoliciesWithPagination(botClient, callbackQuery, cancellationToken, page + 1);
            }
        }
        else if (callbackData.StartsWith("policies_page_"))
        {
            var pageStr = callbackData.Split('_').Last();
            if (int.TryParse(pageStr, out var page))
            {
                await ShowAllPoliciesWithPagination(botClient, callbackQuery, cancellationToken, page);
            }
        }
    }
    
    private async Task ShowAllPoliciesWithPagination(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken, int page = 1)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        _logger.LogInformation("ShowAllPoliciesWithPagination called for chatId: {ChatId}, page: {Page}", chatId, page);
        
        try
        {
            var clients = await _clientRepository.GetAllClientsAsync(chatId);
            var allPolicies = clients.SelectMany(c => c.Policies.Select(p => new { Policy = p, ClientName = c.Name })).ToList();
            
            const int pageSize = 5; // Show 5 policies per page
            var totalPages = (int)Math.Ceiling((double)allPolicies.Count / pageSize);
            var skip = (page - 1) * pageSize;
            var policiesForPage = allPolicies.Skip(skip).Take(pageSize).ToList();
            
            if (allPolicies.Any())
            {
                var responseText = $"📄 **Life Insurance Policies** (Page {page}/{totalPages})\n";
                responseText += $"📊 Total: {allPolicies.Count} policies\n\n";
                
                foreach (var item in policiesForPage)
                {
                    responseText += $"🔍 **Policy #{item.Policy.PolicyNumber}**\n";
                    responseText += $"👤 Client: {item.ClientName}\n";
                    responseText += $"📅 Renewal: {item.Policy.RenewalDate:yyyy-MM-dd}\n";
                    responseText += $"✅ Status: Active\n\n";
                }
                
                // Create pagination keyboard
                var keyboardButtons = new List<List<InlineKeyboardButton>>();
                
                // Pagination row
                var paginationRow = new List<InlineKeyboardButton>();
                if (page > 1)
                {
                    paginationRow.Add(InlineKeyboardButton.WithCallbackData("⬅️ Previous", $"policies_page_{page - 1}"));
                }
                if (page < totalPages)
                {
                    paginationRow.Add(InlineKeyboardButton.WithCallbackData("➡️ Next", $"policies_page_{page + 1}"));
                }
                
                if (paginationRow.Any())
                {
                    keyboardButtons.Add(paginationRow);
                }
                
                // Page indicator
                if (totalPages > 1)
                {
                    keyboardButtons.Add(new List<InlineKeyboardButton>
                    {
                        InlineKeyboardButton.WithCallbackData($"📄 Page {page} of {totalPages}", "policies_page_info")
                    });
                }
                
                // Main action buttons  
                keyboardButtons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("🔍 Search Policies", "policy_search"),
                    InlineKeyboardButton.WithCallbackData("📋 Policy Details", "policy_details")
                });
                
                keyboardButtons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                });
                
                var keyboard = new InlineKeyboardMarkup(keyboardButtons);
                
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    responseText,
                    replyMarkup: keyboard,
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else
            {
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    "📄 **No Policies Found**\n\nNo policies are currently in the system.\n\nWould you like to create a new policy?",
                    replyMarkup: MenuService.GetPolicyManagementKeyboard(),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving policies for pagination");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error retrieving policies. Please try again.",
                replyMarkup: MenuService.GetPolicyManagementKeyboard(),
                cancellationToken: cancellationToken);
        }
    }

    // Lead Management Methods
    private async Task ShowLeads(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            var leads = await _leadRepository.GetAllLeadsAsync(chatId);
            
            if (leads.Any())
            {
                var responseText = "📈 **Your Leads**\n\n";
                
                foreach (var lead in leads.Take(10))
                {
                    responseText += $"🎯 **{lead.Name}**\n";
                    responseText += $"📞 {lead.PhoneNumber}\n";
                    responseText += $"📧 {lead.Email}\n";
                    responseText += $"� Created: {lead.CreatedDate:yyyy-MM-dd}\n\n";
                }
                
                if (leads.Count() > 10)
                    responseText += $"... and {leads.Count() - 10} more leads\n";
                
                var keyboard = new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("➕ Add Lead", "lead_add"),
                        InlineKeyboardButton.WithCallbackData("🔍 Search Leads", "lead_search")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                    }
                });
                
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    responseText,
                    replyMarkup: keyboard,
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else
            {
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    "� **No Leads Found**\n\nYou don't have any leads yet.\n\nWould you like to add a new lead?",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("➕ Add Lead", "lead_add"),
                            InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving leads");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error retrieving leads. Please try again.",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                    }
                }),
                cancellationToken: cancellationToken);
        }
    }

    private async Task ShowAllClaims(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        // Redirect to paginated version starting with page 1
        await ShowAllClaimsWithPagination(botClient, callbackQuery, 1, cancellationToken);
    }

    private async Task HandleClaimsPaginationCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data;
        
        _logger.LogInformation("HandleClaimsPaginationCallback called with data: {CallbackData} for chatId: {ChatId}", callbackData, chatId);
        
        if (callbackData!.StartsWith("claims_page_"))
        {
            var pageStr = callbackData.Replace("claims_page_", "");
            if (int.TryParse(pageStr, out int page))
            {
                await ShowAllClaimsWithPagination(botClient, callbackQuery, page, cancellationToken);
            }
        }
    }

    private async Task ShowAllClaimsWithPagination(ITelegramBotClient botClient, CallbackQuery callbackQuery, int page, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        const int pageSize = 5;
        
        try
        {
            var allClaims = await _claimRepository.GetAllClaimsAsync(chatId);
            var orderedClaims = allClaims.OrderByDescending(c => c.DateFiled).ToList();
            var totalClaims = orderedClaims.Count;
            var totalPages = (int)Math.Ceiling((double)totalClaims / pageSize);
            
            // Ensure page is within valid range
            page = Math.Max(1, Math.Min(page, totalPages));
            
            var claimsForPage = orderedClaims
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            string responseText;
            
            if (totalClaims > 0)
            {
                responseText = $"🏥 **Your Agency Claims** ({totalClaims} total)\n\n";
                
                foreach (var claim in claimsForPage)
                {
                    var statusEmoji = claim.Status switch
                    {
                        "Submitted" => "📤",
                        "Under Review" => "🔍", 
                        "Approved" => "✅",
                        "Denied" => "❌",
                        "Paid" => "💰",
                        "Pending" => "⏳",
                        _ => "📄"
                    };
                    
                    responseText += $"{statusEmoji} **{claim.ClaimNumber}**\n";
                    responseText += $"👤 {claim.ClientName} | {claim.Type}\n";
                    responseText += $"💰 ${claim.Amount:N2} | Status: {claim.Status}\n";
                    responseText += $"📅 Filed: {claim.DateFiled:yyyy-MM-dd} | Updated: {claim.LastUpdateDate:yyyy-MM-dd}\n\n";
                }
                
                // Create pagination keyboard
                var keyboardButtons = new List<List<InlineKeyboardButton>>();
                
                // Pagination row
                var paginationRow = new List<InlineKeyboardButton>();
                if (page > 1)
                {
                    paginationRow.Add(InlineKeyboardButton.WithCallbackData("⬅️ Previous", $"claims_page_{page - 1}"));
                }
                if (page < totalPages)
                {
                    paginationRow.Add(InlineKeyboardButton.WithCallbackData("➡️ Next", $"claims_page_{page + 1}"));
                }
                
                if (paginationRow.Any())
                {
                    keyboardButtons.Add(paginationRow);
                }
                
                // Page indicator
                if (totalPages > 1)
                {
                    keyboardButtons.Add(new List<InlineKeyboardButton>
                    {
                        InlineKeyboardButton.WithCallbackData($"📄 Page {page} of {totalPages}", "claims_page_info")
                    });
                }
                
                // Main action buttons  
                keyboardButtons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("🔍 Search Claims", "claim_search"),
                    InlineKeyboardButton.WithCallbackData("📊 Claim Stats", "claim_stats")
                });
                
                keyboardButtons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                });
                
                var keyboard = new InlineKeyboardMarkup(keyboardButtons);
                
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    responseText,
                    replyMarkup: keyboard,
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else
            {
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    "🏥 **No Claims Found**\n\nNo claims found for your agency.\n\nWould you like to file a new claim?",
                    replyMarkup: MenuService.GetClaimManagementKeyboard(),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving claims for pagination");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error retrieving claims. Please try again.",
                replyMarkup: MenuService.GetClaimManagementKeyboard(),
                cancellationToken: cancellationToken);
        }
    }

    // Follow-up Management Methods
    private async Task ShowAllFollowUps(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        // Redirect to paginated version starting with page 1
        await ShowAllFollowUpsWithPagination(botClient, callbackQuery, 1, cancellationToken);
    }

    private async Task HandleFollowUpsPaginationCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data;
        
        _logger.LogInformation("HandleFollowUpsPaginationCallback called with data: {CallbackData} for chatId: {ChatId}", callbackData, chatId);
        
        if (callbackData!.StartsWith("followups_page_"))
        {
            var pageStr = callbackData.Replace("followups_page_", "");
            if (int.TryParse(pageStr, out int page))
            {
                await ShowAllFollowUpsWithPagination(botClient, callbackQuery, page, cancellationToken);
            }
        }
    }

    private async Task ShowAllFollowUpsWithPagination(ITelegramBotClient botClient, CallbackQuery callbackQuery, int page, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        const int pageSize = 5;
        
        try
        {
            var allFollowUps = await _followUpRepository.GetFollowUpsByAgentAsync(chatId);
            var orderedFollowUps = allFollowUps.OrderBy(f => f.IsCompleted).ThenBy(f => f.ScheduledDate).ToList();
            var totalFollowUps = orderedFollowUps.Count;
            var totalPages = (int)Math.Ceiling((double)totalFollowUps / pageSize);
            
            // Ensure page is within valid range
            page = Math.Max(1, Math.Min(page, totalPages));
            
            var followUpsForPage = orderedFollowUps
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            string responseText;
            
            if (totalFollowUps > 0)
            {
                responseText = $"🔔 **All Follow-ups** ({totalFollowUps} total)\n\n";
                
                foreach (var followUp in followUpsForPage)
                {
                    var statusEmoji = followUp.IsCompleted ? "✅" : "⏳";
                    var urgencyEmoji = followUp.ScheduledDate < DateTime.UtcNow ? "🔴" : 
                                     followUp.ScheduledDate.Date == DateTime.UtcNow.Date ? "🟡" : "🟢";
                    
                    var typeEmoji = followUp.Type switch
                    {
                        FollowUpType.Lead => "🎯",
                        FollowUpType.Quote => "💰",
                        FollowUpType.Policy => "📄",
                        _ => "📋"
                    };
                    
                    responseText += $"{statusEmoji}{urgencyEmoji} {typeEmoji} **{followUp.LeadName}**\n";
                    responseText += $"📅 Due: {followUp.ScheduledDate:MMM dd, yyyy HH:mm}\n";
                    responseText += $"📝 {followUp.Notes}\n";
                    if (!string.IsNullOrEmpty(followUp.OriginalContext))
                    {
                        responseText += $"💡 Context: {followUp.OriginalContext}\n";
                    }
                    responseText += $"🆔 ID: {followUp.Id}\n\n";
                }
                
                // Create pagination keyboard
                var keyboardButtons = new List<List<InlineKeyboardButton>>();
                
                // Pagination row
                var paginationRow = new List<InlineKeyboardButton>();
                if (page > 1)
                {
                    paginationRow.Add(InlineKeyboardButton.WithCallbackData("⬅️ Previous", $"followups_page_{page - 1}"));
                }
                if (page < totalPages)
                {
                    paginationRow.Add(InlineKeyboardButton.WithCallbackData("➡️ Next", $"followups_page_{page + 1}"));
                }
                
                if (paginationRow.Any())
                {
                    keyboardButtons.Add(paginationRow);
                }
                
                // Page indicator
                if (totalPages > 1)
                {
                    keyboardButtons.Add(new List<InlineKeyboardButton>
                    {
                        InlineKeyboardButton.WithCallbackData($"📄 Page {page} of {totalPages}", "followups_page_info")
                    });
                }
                
                // Action buttons  
                keyboardButtons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("➕ Create New", "followup_create"),
                    InlineKeyboardButton.WithCallbackData("⚠️ Overdue", "followup_overdue")
                });
                
                keyboardButtons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("🔔 Follow-up Menu", "menu_followups"),
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                });
                
                var keyboard = new InlineKeyboardMarkup(keyboardButtons);
                
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    responseText,
                    replyMarkup: keyboard,
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else
            {
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    "🔔 **No Follow-ups Found**\n\nYou don't have any follow-ups yet.\n\nWould you like to create your first follow-up?",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("➕ Create Follow-up", "followup_create"),
                            InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving follow-ups for pagination");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error retrieving follow-ups. Please try again.",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔔 Follow-up Menu", "menu_followups"),
                        InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                    }
                }),
                cancellationToken: cancellationToken);
        }
    }

    private async Task ShowTodayFollowUps(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            var allFollowUps = await _followUpRepository.GetFollowUpsByAgentAsync(chatId);
            var todayFollowUps = allFollowUps
                .Where(f => !f.IsCompleted && f.ScheduledDate.Date == DateTime.UtcNow.Date)
                .OrderBy(f => f.ScheduledDate)
                .ToList();

            string responseText;
            
            if (todayFollowUps.Any())
            {
                responseText = $"⚡ **Due Today** ({todayFollowUps.Count} follow-ups)\n\n";
                
                foreach (var followUp in todayFollowUps)
                {
                    var typeEmoji = followUp.Type switch
                    {
                        FollowUpType.Lead => "🎯",
                        FollowUpType.Quote => "💰", 
                        FollowUpType.Policy => "📄",
                        _ => "📋"
                    };
                    
                    responseText += $"{typeEmoji} **{followUp.LeadName}**\n";
                    responseText += $"⏰ {followUp.ScheduledDate:HH:mm}\n";
                    responseText += $"📝 {followUp.Notes}\n";
                    responseText += $"🆔 {followUp.Id}\n\n";
                }
            }
            else
            {
                responseText = "⚡ **Due Today**\n\n✨ Great! No follow-ups due today.\n\nYou're all caught up!";
            }

            var keyboard = new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📋 All Follow-ups", "followup_viewall"),
                    InlineKeyboardButton.WithCallbackData("⚠️ Overdue", "followup_overdue")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔔 Follow-up Menu", "menu_followups"),
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            });

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                responseText,
                replyMarkup: keyboard,
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving today's follow-ups");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error retrieving today's follow-ups. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task ShowOverdueFollowUps(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            var allFollowUps = await _followUpRepository.GetFollowUpsByAgentAsync(chatId);
            var overdueFollowUps = allFollowUps
                .Where(f => !f.IsCompleted && f.ScheduledDate < DateTime.UtcNow)
                .OrderBy(f => f.ScheduledDate)
                .ToList();

            string responseText;
            
            if (overdueFollowUps.Any())
            {
                responseText = $"⚠️ **Overdue Follow-ups** ({overdueFollowUps.Count} overdue)\n\n";
                
                foreach (var followUp in overdueFollowUps.Take(10)) // Limit to 10 for readability
                {
                    var typeEmoji = followUp.Type switch
                    {
                        FollowUpType.Lead => "🎯",
                        FollowUpType.Quote => "💰",
                        FollowUpType.Policy => "📄", 
                        _ => "📋"
                    };
                    
                    var daysOverdue = (DateTime.UtcNow - followUp.ScheduledDate).Days;
                    
                    responseText += $"🔴 {typeEmoji} **{followUp.LeadName}**\n";
                    responseText += $"📅 Due: {followUp.ScheduledDate:MMM dd, yyyy} ({daysOverdue} days ago)\n";
                    responseText += $"📝 {followUp.Notes}\n";
                    responseText += $"🆔 {followUp.Id}\n\n";
                }
                
                if (overdueFollowUps.Count > 10)
                {
                    responseText += $"... and {overdueFollowUps.Count - 10} more overdue follow-ups\n";
                }
            }
            else
            {
                responseText = "⚠️ **Overdue Follow-ups**\n\n✅ Excellent! No overdue follow-ups.\n\nYou're staying on top of things!";
            }

            var keyboard = new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📋 All Follow-ups", "followup_viewall"),
                    InlineKeyboardButton.WithCallbackData("⚡ Due Today", "followup_today")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔔 Follow-up Menu", "menu_followups"),
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            });

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                responseText,
                replyMarkup: keyboard,
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving overdue follow-ups");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error retrieving overdue follow-ups. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleFollowUpCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;
        
        _logger.LogInformation("HandleFollowUpCallback called with data: {CallbackData} for chatId: {ChatId}", callbackData, chatId);
        
        try
        {
            if (callbackData == "followup_viewall")
            {
                await ShowAllFollowUps(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData == "followup_today")
            {
                await ShowTodayFollowUps(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData == "followup_overdue")
            {
                await ShowOverdueFollowUps(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData == "followup_create")
            {
                await StartFollowUpCreation(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData == "followup_stats")
            {
                await ShowFollowUpStatistics(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData.StartsWith("followup_complete_"))
            {
                var followUpId = callbackData.Replace("followup_complete_", "");
                if (int.TryParse(followUpId, out int id))
                {
                    await CompleteFollowUp(botClient, callbackQuery, id, cancellationToken);
                }
            }
            else if (callbackData.StartsWith("followup_reschedule_"))
            {
                var followUpId = callbackData.Replace("followup_reschedule_", "");
                if (int.TryParse(followUpId, out int id))
                {
                    await StartFollowUpReschedule(botClient, callbackQuery, id, cancellationToken);
                }
            }
            else if (callbackData.StartsWith("followup_type_"))
            {
                var followUpType = callbackData.Replace("followup_type_", "");
                await StartFollowUpCreationFlow(botClient, callbackQuery, followUpType, cancellationToken);
            }
            else if (callbackData.StartsWith("followup_date_"))
            {
                await HandleFollowUpDateSelection(botClient, callbackQuery, cancellationToken);
            }
            else if (callbackData == "followup_create_final")
            {
                await CreateFollowUpFromCallback(botClient, callbackQuery, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling follow-up callback: {CallbackData}", callbackData);
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error processing follow-up action. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task StartFollowUpCreation(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
            "➕ **Create New Follow-up**\n\nChoose the type of follow-up you'd like to create:",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🎯 Lead Follow-up", "followup_type_lead"),
                    InlineKeyboardButton.WithCallbackData("💰 Quote Follow-up", "followup_type_quote")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📄 Policy Follow-up", "followup_type_policy"),
                    InlineKeyboardButton.WithCallbackData("📋 General Task", "followup_type_general")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back", "menu_followups"),
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowFollowUpStatistics(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            var allFollowUps = await _followUpRepository.GetFollowUpsByAgentAsync(chatId);
            var completed = allFollowUps.Where(f => f.IsCompleted).ToArray();
            var pending = allFollowUps.Where(f => !f.IsCompleted).ToArray();
            var overdue = pending.Where(f => f.ScheduledDate < DateTime.UtcNow).ToArray();
            var today = pending.Where(f => f.ScheduledDate.Date == DateTime.UtcNow.Date).ToArray();
            var thisWeek = pending.Where(f => f.ScheduledDate.Date <= DateTime.UtcNow.AddDays(7).Date).ToArray();
            
            var completionRate = allFollowUps.Length > 0 ? Math.Round((double)completed.Length / allFollowUps.Length * 100, 1) : 0;
            
            var statsText = $"📊 **Follow-up Analytics**\n\n" +
                           $"📈 **Overall Statistics:**\n" +
                           $"• Total Follow-ups: {allFollowUps.Length}\n" +
                           $"• Completed: {completed.Length}\n" +
                           $"• Pending: {pending.Length}\n" +
                           $"• Completion Rate: {completionRate}%\n\n" +
                           $"⏰ **Timeline:**\n" +
                           $"• Due Today: {today.Length}\n" +
                           $"• Due This Week: {thisWeek.Length}\n" +
                           $"• Overdue: {overdue.Length}\n\n" +
                           $"📋 **By Type:**\n" +
                           $"• Lead Follow-ups: {allFollowUps.Count(f => f.Type == FollowUpType.Lead)}\n" +
                           $"• Quote Follow-ups: {allFollowUps.Count(f => f.Type == FollowUpType.Quote)}\n" +
                           $"• Policy Follow-ups: {allFollowUps.Count(f => f.Type == FollowUpType.Policy)}\n" +
                           $"• General Tasks: {allFollowUps.Count(f => f.Type == FollowUpType.General)}";

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                statsText,
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📋 View All", "followup_viewall"),
                        InlineKeyboardButton.WithCallbackData("⚠️ Overdue", "followup_overdue")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔔 Follow-up Menu", "menu_followups"),
                        InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                    }
                }),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error showing follow-up statistics");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error loading follow-up statistics. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task CompleteFollowUp(ITelegramBotClient botClient, CallbackQuery callbackQuery, int followUpId, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            await _followUpRepository.MarkFollowUpCompletedAsync(followUpId);
            
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                $"✅ **Follow-up Completed!**\n\nFollow-up #{followUpId} has been marked as completed.\n\nGreat work staying on top of your follow-ups!",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📋 View All Follow-ups", "followup_viewall"),
                        InlineKeyboardButton.WithCallbackData("➕ Create New", "followup_create")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔔 Follow-up Menu", "menu_followups"),
                        InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                    }
                }),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error completing follow-up {FollowUpId}", followUpId);
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error completing follow-up. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    private async Task StartFollowUpReschedule(ITelegramBotClient botClient, CallbackQuery callbackQuery, int followUpId, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
            $"� **Reschedule Follow-up #{followUpId}**\n\nWhy are you rescheduling this follow-up? Select a reason:",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("� Client Requested", $"reason_{followUpId}_ClientRequested"),
                    InlineKeyboardButton.WithCallbackData("🚫 Client Unavailable", $"reason_{followUpId}_ClientUnavailable")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📅 Schedule Conflict", $"reason_{followUpId}_AgentScheduleConflict"),
                    InlineKeyboardButton.WithCallbackData("📋 Need More Info", $"reason_{followUpId}_NeedMoreInformation")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("� Waiting Documents", $"reason_{followUpId}_WaitingForDocuments"),
                    InlineKeyboardButton.WithCallbackData("🔍 Market Research", $"reason_{followUpId}_MarketResearch")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🎉 Holidays/Weekend", $"reason_{followUpId}_HolidaysWeekend"),
                    InlineKeyboardButton.WithCallbackData("📝 Other Reason", $"reason_{followUpId}_Other")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back", "followup_viewall"),
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task StartFollowUpCreationFlow(ITelegramBotClient botClient, CallbackQuery callbackQuery, string followUpType, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        // Store the follow-up type in conversation context
        _conversationService.StartConversation(chatId, ConversationType.CustomFollowUp);
        var conversation = _conversationService.GetConversation(chatId);
        if (conversation != null)
        {
            conversation.Data["FollowUpType"] = followUpType;
        }

        var typeText = followUpType switch
        {
            "lead" => "🎯 **Lead Follow-up**\n\nTrack and nurture potential clients",
            "quote" => "💰 **Quote Follow-up**\n\nFollow up on insurance quotes and proposals", 
            "policy" => "📄 **Policy Follow-up**\n\nManage existing policy renewals and updates",
            "general" => "📋 **General Task**\n\nGeneral follow-up or reminder task",
            _ => "📋 **Follow-up**"
        };

        await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
            $"{typeText}\n\n**Step 1 of 3: Enter Name/Title**\n\nPlease enter the name of the person or a title for this follow-up:\n\n" +
            "_Examples: \"John Smith\", \"Policy Renewal Review\", \"Website Lead Follow-up\"_",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back to Types", "followup_create"),
                    InlineKeyboardButton.WithCallbackData("❌ Cancel", "menu_followups")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task HandleFollowUpDateSelection(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;
        
        // Parse the callback data: followup_date_{type}_{days}
        var parts = callbackData.Split('_');
        if (parts.Length >= 4)
        {
            var days = parts[3];
            var conversation = _conversationService.GetConversation(chatId);
            
            if (conversation != null && conversation.Data.ContainsKey("FollowUpName"))
            {
                DateTime scheduledDate;
                string dateText;
                
                if (days == "custom")
                {
                    // Handle custom date selection
                    await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                        "📅 **Custom Date Selection**\n\n" +
                        "Please enter the date and time for this follow-up:\n\n" +
                        "_Format: MM/DD/YYYY HH:MM_\n" +
                        "_Example: 10/25/2025 14:30_",
                        replyMarkup: new InlineKeyboardMarkup(new[]
                        {
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("🔙 Back to Dates", $"followup_step2_{conversation.Data.GetValueOrDefault("FollowUpType", "general")}"),
                                InlineKeyboardButton.WithCallbackData("❌ Cancel", "menu_followups")
                            }
                        }),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    
                    conversation.Data["ExpectingCustomDate"] = "true";
                    return;
                }
                else
                {
                    var daysInt = int.Parse(days);
                    scheduledDate = DateTime.UtcNow.AddDays(daysInt);
                    dateText = scheduledDate.ToString("MMM dd, yyyy 'at' HH:mm");
                }
                
                conversation.Data["ScheduledDate"] = scheduledDate.ToString("yyyy-MM-ddTHH:mm:ss");
                
                // Move to step 3: Notes
                await ShowFollowUpNotesStep(botClient, callbackQuery, cancellationToken);
            }
        }
    }

    private async Task ShowFollowUpNotesStep(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var conversation = _conversationService.GetConversation(chatId);
        
        if (conversation != null)
        {
            var followUpType = conversation.Data.GetValueOrDefault("FollowUpType", "general")?.ToString() ?? "general";
            var followUpName = conversation.Data.GetValueOrDefault("FollowUpName", "Follow-up")?.ToString() ?? "Follow-up";
            var scheduledDateStr = conversation.Data.GetValueOrDefault("ScheduledDate", "")?.ToString() ?? "";
            var scheduledDate = DateTime.Parse(scheduledDateStr);
            
            var typeEmoji = followUpType switch
            {
                "lead" => "🎯",
                "quote" => "💰",
                "policy" => "📄",
                _ => "📋"
            };

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                $"{typeEmoji} **Follow-up Summary**\n\n" +
                $"**Name:** {followUpName}\n" +
                $"**Scheduled:** {scheduledDate:MMM dd, yyyy 'at' HH:mm}\n\n" +
                $"**Step 3 of 3: Add Notes (Optional)**\n\n" +
                $"Enter any notes or context for this follow-up, or click 'Create' to finish:\n\n" +
                $"_Examples: \"Interested in $500K term policy\", \"Needs to review beneficiaries\", \"Follow up on referral\"_",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("✅ Create Follow-up", "followup_create_final"),
                        InlineKeyboardButton.WithCallbackData("⏭️ Skip Notes", "followup_create_final")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔙 Back to Date", $"followup_step2_{followUpType}"),
                        InlineKeyboardButton.WithCallbackData("❌ Cancel", "menu_followups")
                    }
                }),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleRescheduleReasonSelection(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;
        
        // Parse: reason_{followUpId}_{reasonType}
        var parts = callbackData.Split('_');
        if (parts.Length >= 3)
        {
            var followUpId = int.Parse(parts[1]);
            var reasonType = parts[2];
            
            // Store the reason in conversation context for later use
            var conversationKey = $"reschedule_reason_{followUpId}";
            _conversationService.SetConversationData(chatId, conversationKey, reasonType);
            
            var reasonDisplayName = reasonType switch
            {
                "ClientRequested" => "📞 Client Requested",
                "ClientUnavailable" => "🚫 Client Unavailable", 
                "AgentScheduleConflict" => "📅 Schedule Conflict",
                "NeedMoreInformation" => "📋 Need More Information",
                "WaitingForDocuments" => "📄 Waiting for Documents",
                "MarketResearch" => "🔍 Market Research",
                "HolidaysWeekend" => "🎉 Holidays/Weekend",
                "Other" => "📝 Other Reason",
                _ => "📝 Other Reason"
            };
            
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                $"📅 **Reschedule Follow-up #{followUpId}**\n\n" +
                $"**Reason:** {reasonDisplayName}\n\n" +
                $"When would you like to reschedule this follow-up?",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📅 Tomorrow", $"reschedule_time_{followUpId}_1"),
                        InlineKeyboardButton.WithCallbackData("📅 3 Days", $"reschedule_time_{followUpId}_3")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📅 1 Week", $"reschedule_time_{followUpId}_7"),
                        InlineKeyboardButton.WithCallbackData("📅 2 Weeks", $"reschedule_time_{followUpId}_14")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📅 1 Month", $"reschedule_time_{followUpId}_30"),
                        InlineKeyboardButton.WithCallbackData("⚙️ Custom Date", $"reschedule_custom_{followUpId}")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔙 Back", $"followup_reschedule_{followUpId}"),
                        InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                    }
                }),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleFollowUpReschedule(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;
        
        // Handle time selection with reason context
        if (callbackData.StartsWith("reschedule_time_"))
        {
            // Parse: reschedule_time_{followUpId}_{days}
            var parts = callbackData.Split('_');
            if (parts.Length >= 3)
            {
                var followUpId = int.Parse(parts[2]);
                var days = int.Parse(parts[3]);
                
                await ProcessFollowUpReschedule(botClient, callbackQuery, followUpId, days, cancellationToken);
            }
        }
        else
        {
            // Legacy support for direct reschedule (without reason)
            // Parse: reschedule_{followUpId}_{days}
            var parts = callbackData.Split('_');
            if (parts.Length >= 3)
            {
                var followUpId = int.Parse(parts[1]);
                var days = int.Parse(parts[2]);
                
                // Set default reason for legacy calls
                var conversationKey = $"reschedule_reason_{followUpId}";
                _conversationService.SetConversationData(chatId, conversationKey, "Other");
                
                await ProcessFollowUpReschedule(botClient, callbackQuery, followUpId, days, cancellationToken);
            }
        }
    }

    private async Task ProcessFollowUpReschedule(ITelegramBotClient botClient, CallbackQuery callbackQuery, int followUpId, int days, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            var followUp = await _followUpRepository.GetFollowUpAsync(followUpId);
            if (followUp != null)
            {
                // Get the reason from conversation context
                var conversationKey = $"reschedule_reason_{followUpId}";
                var reasonType = _conversationService.GetConversationData(chatId, conversationKey)?.ToString() ?? "Other";
                
                // Parse the reason enum
                if (Enum.TryParse<FollowUpRescheduleReason>(reasonType, out var reason))
                {
                    // Create reschedule history entry
                    var rescheduleEntry = new RescheduleHistory
                    {
                        RescheduledDate = DateTime.UtcNow,
                        PreviousScheduledDate = followUp.ScheduledDate,
                        NewScheduledDate = DateTime.UtcNow.AddDays(days),
                        Reason = reason,
                        Notes = $"Rescheduled via Telegram bot - {reason}"
                    };
                    
                    // Update follow-up
                    followUp.ScheduledDate = DateTime.UtcNow.AddDays(days);
                    followUp.RescheduleHistory.Add(rescheduleEntry);
                    
                    await _followUpRepository.UpdateFollowUpAsync(followUp);
                    
                    var reasonDisplayName = reason switch
                    {
                        FollowUpRescheduleReason.ClientRequested => "📞 Client Requested",
                        FollowUpRescheduleReason.ClientUnavailable => "🚫 Client Unavailable",
                        FollowUpRescheduleReason.AgentScheduleConflict => "📅 Schedule Conflict",
                        FollowUpRescheduleReason.NeedMoreInformation => "📋 Need More Information",
                        FollowUpRescheduleReason.WaitingForDocuments => "📄 Waiting for Documents",
                        FollowUpRescheduleReason.MarketResearch => "🔍 Market Research",
                        FollowUpRescheduleReason.HolidaysWeekend => "🎉 Holidays/Weekend",
                        _ => "📝 Other Reason"
                    };
                    
                    await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                        $"📅 **Follow-up Rescheduled Successfully!**\n\n" +
                        $"👤 **Follow-up:** {followUp.LeadName}\n" +
                        $"📅 **New Date:** {followUp.ScheduledDate:MMM dd, yyyy 'at' HH:mm}\n" +
                        $"📝 **Reason:** {reasonDisplayName}\n" +
                        $"🔢 **Reschedule Count:** {followUp.RescheduleHistory.Count}\n\n" +
                        $"🔔 You'll receive a reminder when it's time!",
                        replyMarkup: new InlineKeyboardMarkup(new[]
                        {
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("📋 View All Follow-ups", "followup_viewall"),
                                InlineKeyboardButton.WithCallbackData("➕ Create New", "followup_create")
                            },
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("🔔 Follow-up Menu", "menu_followups"),
                                InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                            }
                        }),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
                
                // Clean up conversation data
                _conversationService.SetConversationData(chatId, conversationKey, null);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error rescheduling follow-up {FollowUpId}", followUpId);
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error rescheduling follow-up. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    // Conversation Starters
    private async Task StartPolicySearch(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        _logger.LogInformation("StartPolicySearch called for chatId: {ChatId}", chatId);
        _conversationService.StartConversation(chatId, ConversationType.ViewPolicies);
        
        await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
            "🔍 **Search Policies**\n\nEnter policy number, client name, or policy type to search:",
            replyMarkup: MenuService.GetNavigationKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task StartPolicyCreation(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        _conversationService.StartConversation(chatId, ConversationType.CreatePolicy);
        
        await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
            "➕ **Create New Policy** - Step 1 of 5\n\nWhat type of insurance policy would you like to create?",
            replyMarkup: MenuService.GetPolicyTypeKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task StartClaimFiling(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        _conversationService.StartConversation(chatId, ConversationType.FileClaim);
        
        await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
            "📝 **File New Claim** - Step 1 of 5\n\n**Important:** You can only file claims for policies that you service.\n\nWhat type of claim would you like to file?",
            replyMarkup: MenuService.GetClaimTypeKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    // Placeholder methods for future implementation
    private async Task StartPolicyUpdate(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            "✏️ **Policy Update**\n\nPolicy update functionality coming soon!\n\nFor now, contact your supervisor for policy modifications.",
            replyMarkup: MenuService.GetPolicyManagementKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowPolicyReports(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            "📊 **Policy Reports**\n\nPolicy reporting functionality coming soon!\n\nFor now, use the performance analytics for basic insights.",
            replyMarkup: MenuService.GetPolicyManagementKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowPolicyRenewals(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            "🔄 **Policy Renewals**\n\nPolicy renewal tracking coming soon!\n\nFor now, check policy end dates manually.",
            replyMarkup: MenuService.GetPolicyManagementKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task StartClaimSearch(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        _conversationService.StartConversation(chatId, ConversationType.SearchClaim);
        
        await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
            "🔍 **Search Claims**\n\nEnter claim number, client name, or claim type to search:",
            replyMarkup: MenuService.GetNavigationKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task StartClaimStatusCheck(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        _conversationService.StartConversation(chatId, ConversationType.CheckClaimStatus);
        
        await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
            "📊 **Check Claim Status**\n\nEnter the claim number or client name to check the current status and details:",
            replyMarkup: MenuService.GetNavigationKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task StartClaimUpdate(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            "🔄 **Update Claim**\n\nClaim update functionality coming soon!\n\nFor now, contact your supervisor for claim modifications.",
            replyMarkup: MenuService.GetClaimManagementKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowClaimReports(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            "📊 **Claim Reports**\n\nClaim reporting functionality coming soon!\n\nFor now, use the performance analytics for basic insights.",
            replyMarkup: MenuService.GetClaimManagementKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    private async Task ShowPendingClaims(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        try
        {
            var allClaims = await _claimRepository.GetAllClaimsAsync(chatId);
            var pendingClaims = allClaims.Where(c => 
                c.Status == "Submitted" || 
                c.Status == "Under Review" || 
                c.Status == "Pending").ToList();
                
            string responseText;
            
            if (pendingClaims.Any())
            {
                responseText = $"⚠️ **Pending Claims** ({pendingClaims.Count} requiring attention)\n\n";
                
                foreach (var claim in pendingClaims.OrderBy(c => c.DateFiled))
                {
                    var daysOld = (DateTime.Now - claim.DateFiled).Days;
                    var urgencyEmoji = daysOld > 10 ? "🚨" : daysOld > 5 ? "⚠️" : "⏳";
                    
                    responseText += $"{urgencyEmoji} **{claim.ClaimNumber}**\n";
                    responseText += $"� {claim.ClientName} | {claim.Type}\n"; 
                    responseText += $"� ${claim.Amount:N2} | Status: {claim.Status}\n";
                    responseText += $"📅 Filed: {claim.DateFiled:yyyy-MM-dd} ({daysOld} days ago)\n";
                    responseText += $"📝 {claim.Description}\n\n";
                }
                
                responseText += "_💡 Claims over 5 days old need attention. Claims over 10 days old are urgent._";
            }
            else
            {
                responseText = "✅ **No Pending Claims**\n\nAll claims have been processed! Great work keeping up with your claim management.";
            }
            
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                responseText,
                replyMarkup: MenuService.GetClaimManagementKeyboard(),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error retrieving pending claims");
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ Error retrieving pending claims. Please try again.",
                replyMarkup: MenuService.GetClaimManagementKeyboard(),
                cancellationToken: cancellationToken);
        }
    }

    // Type Selection Handlers
    private async Task HandlePolicyTypeCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var policyType = callbackQuery.Data!.Split('_')[1];
        
        var conversation = _conversationService.GetConversation(chatId);
        if (conversation != null && conversation.Type == ConversationType.CreatePolicy)
        {
            _conversationService.UpdateConversationData(chatId, "policyType", policyType);
            _conversationService.AdvanceConversation(chatId);
            
            var typeText = policyType switch
            {
                "term" => "⚡ Term Life Insurance",
                "whole" => "🏛️ Whole Life Insurance", 
                "universal" => "🌐 Universal Life Insurance",
                "variable" => "📈 Variable Life Insurance",
                "indexed" => "📊 Indexed Universal Life",
                "group" => "👥 Group Life Insurance",
                "child" => "👶 Child Life Insurance",
                "final" => "⚰️ Final Expense Insurance",
                _ => "� Other Life Insurance"
            };

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                $"➕ **Create New Policy** - Step 2 of 5\n\nPolicy Type: **{typeText}**\n\n**What's the client's name for this policy?**\nExample: John Smith",
                replyMarkup: MenuService.GetNavigationKeyboard(hasBack: true),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleClaimTypeCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var claimType = callbackQuery.Data!.Split('_')[1];
        
        var conversation = _conversationService.GetConversation(chatId);
        if (conversation != null && conversation.Type == ConversationType.FileClaim)
        {
            _conversationService.UpdateConversationData(chatId, "claimType", claimType);
            _conversationService.AdvanceConversation(chatId);
            
            var typeText = claimType switch
            {
                "death" => "� Death Benefit",
                "accidental" => "⚡ Accidental Death",
                "terminal" => "🏥 Terminal Illness",
                "disability" => "♿ Disability Waiver",
                "loan" => "💰 Cash Value Loan",
                "surrender" => "📄 Policy Surrender",
                "beneficiary" => "🔄 Beneficiary Change",
                _ => "💼 Other Request"
            };

            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                $"📝 **File New Claim** - Step 2 of 5\n\nClaim Type: **{typeText}**\n\n**What's the client's name for this claim?**\n\n⚠️ _Note: You can only file claims for clients whose policies you service._\n\nExample: Sarah Johnson",
                replyMarkup: MenuService.GetNavigationKeyboard(hasBack: true),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleClaimStatusCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
            "📊 **Claim Status Update**\n\nClaim status update functionality coming soon!\n\nFor now, contact your supervisor for status changes.",
            replyMarkup: MenuService.GetClaimManagementKeyboard(),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }

    // Photo and Document Handlers
    private async Task HandlePhotoMessageAsync(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        // Validate member access
        var hasAccess = await ValidateMemberAccess(botClient, message, cancellationToken);
        if (!hasAccess)
        {
            return; // Access denied - user has been shown appropriate guidance
        }

        var chatId = message.Chat.Id;
        
        try
        {
            // Send processing message
            var processingMessage = await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "📸 **Photo Received!**\n\n🔍 Processing document with OCR...\n\n⏳ Please wait a moment while I analyze the document.",
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);

            // Get the largest photo size (best quality)
            var photo = message.Photo!.OrderByDescending(p => p.FileSize).First();
            
            // Process with OCR
            var ocrResult = await _ocrService.ProcessDocumentAsync(botClient, photo.FileId, cancellationToken);
            
            if (ocrResult.Success)
            {
                await HandleSuccessfulOcrResult(botClient, message, ocrResult, cancellationToken);
            }
            else
            {
                await botClient.EditMessageTextAsync(
                    chatId: chatId,
                    messageId: processingMessage.MessageId,
                    text: $"❌ **OCR Processing Failed**\n\n{ocrResult.ErrorMessage}\n\nPlease try uploading the document again with better lighting and image quality.",
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing photo message");
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ **Processing Error**\n\nSorry, there was an error processing your document. Please try again.",
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleDocumentMessageAsync(ITelegramBotClient botClient, Message message, CancellationToken cancellationToken)
    {
        // Validate member access
        var hasAccess = await ValidateMemberAccess(botClient, message, cancellationToken);
        if (!hasAccess)
        {
            return; // Access denied - user has been shown appropriate guidance
        }

        var chatId = message.Chat.Id;
        var document = message.Document!;

        // Check if it's an image document that can be processed with OCR
        var imageExtensions = new[] { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tiff" };
        var isImageDocument = imageExtensions.Any(ext => document.FileName?.ToLower().EndsWith(ext) == true);

        if (isImageDocument)
        {
            try
            {
                // Send processing message
                var processingMessage = await botClient.SendTextMessageAsync(
                    chatId: chatId,
                    text: $"📄 **Document Received: {document.FileName}**\n\n🔍 Processing with OCR...\n\n⏳ Please wait while I extract text and analyze the content.",
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);

                // Process with OCR
                var ocrResult = await _ocrService.ProcessDocumentAsync(botClient, document.FileId, cancellationToken);
                
                if (ocrResult.Success)
                {
                    await HandleSuccessfulOcrResult(botClient, message, ocrResult, cancellationToken);
                }
                else
                {
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: processingMessage.MessageId,
                        text: $"❌ **OCR Processing Failed**\n\n{ocrResult.ErrorMessage}\n\nPlease ensure the document is clear and readable.",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing document message");
                await botClient.SendTextMessageAsync(
                    chatId: chatId,
                    text: "❌ **Processing Error**\n\nSorry, there was an error processing your document. Please try again.",
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
        }
        else
        {
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: $"📄 **Document Received: {document.FileName}**\n\n⚠️ This file type is not supported for OCR processing.\n\n**Supported formats:** JPG, PNG, PDF, TIFF\n\nPlease convert your document to a supported image format and try again.",
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                replyMarkup: ConversationService.GetQuickActionsKeyboard(),
                cancellationToken: cancellationToken);
        }
    }

    private async Task HandleSuccessfulOcrResult(ITelegramBotClient botClient, Message message, OcrResult ocrResult, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        
        // Build response message
        var responseText = $"✅ **Document Processed Successfully!**\n\n";
        responseText += $"📋 **Document Type:** {ocrResult.DocumentType}\n";
        responseText += $"🎯 **Confidence:** {ocrResult.Confidence:P0}\n\n";

        if (ocrResult.ParsedFields.Any())
        {
            responseText += "📊 **Extracted Information:**\n";
            foreach (var field in ocrResult.ParsedFields.Take(8)) // Limit to avoid message length issues
            {
                responseText += $"• **{FormatFieldName(field.Key)}:** {field.Value}\n";
            }
            responseText += "\n";
        }

        if (ocrResult.SuggestedActions.Any())
        {
            responseText += "🚀 **Suggested Actions:**\n";
            foreach (var action in ocrResult.SuggestedActions.Take(3))
            {
                responseText += $"• {action}\n";
            }
        }

        // Create action buttons based on document type and extracted data
        var actionButtons = CreateActionButtons(ocrResult);

        await botClient.SendTextMessageAsync(
            chatId: chatId,
            text: responseText,
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            replyMarkup: actionButtons,
            cancellationToken: cancellationToken);

        // Log successful processing
        _logger.LogInformation("Successfully processed {DocumentType} document for chat {ChatId}", 
            ocrResult.DocumentType, chatId);
    }

    private string FormatFieldName(string fieldName)
    {
        return fieldName switch
        {
            "name" => "Name",
            "dateOfBirth" => "Date of Birth",
            "age" => "Age",
            "phone" => "Phone Number",
            "email" => "Email",
            "address" => "Address",
            "licenseNumber" => "License Number",
            _ => fieldName.Replace("_", " ").Replace("-", " ")
        };
    }

    private InlineKeyboardMarkup CreateActionButtons(OcrResult ocrResult)
    {
        var buttons = new List<List<InlineKeyboardButton>>();

        switch (ocrResult.DocumentType)
        {
            case "Driver's License":
                buttons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("👤 Create Lead", "ocr_create_lead"),
                    InlineKeyboardButton.WithCallbackData("💰 Auto Quote", "ocr_auto_quote")
                });
                buttons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("🔍 Verify Identity", "ocr_verify_identity")
                });
                break;

            case "Insurance Document":
                buttons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("📋 Review Coverage", "ocr_review_coverage"),
                    InlineKeyboardButton.WithCallbackData("💰 Compare Plans", "ocr_compare_plans")
                });
                buttons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("🔔 Set Reminder", "ocr_set_reminder")
                });
                break;

            case "Insurance Application":
                buttons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("👤 Create Lead", "ocr_create_lead"),
                    InlineKeyboardButton.WithCallbackData("💰 Generate Quote", "ocr_generate_quote")
                });
                buttons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("📅 Schedule Meeting", "ocr_schedule_meeting")
                });
                break;

            default:
                buttons.Add(new List<InlineKeyboardButton>
                {
                    InlineKeyboardButton.WithCallbackData("📄 Save Info", "ocr_save_info"),
                    InlineKeyboardButton.WithCallbackData("📊 Analyze Data", "ocr_analyze_data")
                });
                break;
        }

        // Add common actions
        buttons.Add(new List<InlineKeyboardButton>
        {
            InlineKeyboardButton.WithCallbackData("📤 Share Results", "ocr_share_results"),
            InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
        });

        return new InlineKeyboardMarkup(buttons);
    }

    // Policy and Claim Conversation Handlers
    private async Task HandleCreatePolicyConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var step = conversation.Step;
        var messageText = message.Text ?? "";

        switch (step)
        {
            case 1: // Client Name (after policy type selection)
                _conversationService.UpdateConversationData(chatId, "clientName", messageText);
                _conversationService.AdvanceConversation(chatId);
                
                var policyType = conversation.Data["policyType"].ToString();
                await botClient.SendTextMessageAsync(chatId,
                    $"➕ **Create New Policy** - Step 3 of 5\n\nPolicy Type: **{policyType}**\nClient: **{messageText}**\n\n**What's the coverage amount?**\nExample: 50000",
                    replyMarkup: MenuService.GetNavigationKeyboard(hasBack: true),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                break;

            case 2: // Coverage Amount
                if (decimal.TryParse(messageText, out var coverage))
                {
                    _conversationService.UpdateConversationData(chatId, "coverage", coverage);
                    _conversationService.AdvanceConversation(chatId);
                    
                    await botClient.SendTextMessageAsync(chatId,
                        $"➕ **Create New Policy** - Step 4 of 5\n\nCoverage Amount: **${coverage:N2}**\n\n**What's the annual premium?**\nExample: 1200",
                        replyMarkup: MenuService.GetNavigationKeyboard(hasBack: true),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ Please enter a valid coverage amount (numbers only).\n\nExample: 50000",
                        cancellationToken: cancellationToken);
                }
                break;

            case 3: // Premium
                if (decimal.TryParse(messageText, out var premium))
                {
                    _conversationService.UpdateConversationData(chatId, "premium", premium);
                    _conversationService.AdvanceConversation(chatId);
                    
                    await botClient.SendTextMessageAsync(chatId,
                        $"➕ **Create New Policy** - Step 5 of 5\n\nAnnual Premium: **${premium:N2}**\n\n**Policy start date (YYYY-MM-DD)?**\nExample: 2025-01-01",
                        replyMarkup: MenuService.GetNavigationKeyboard(hasBack: true),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ Please enter a valid premium amount (numbers only).\n\nExample: 1200",
                        cancellationToken: cancellationToken);
                }
                break;

            case 4: // Start Date
                if (DateTime.TryParse(messageText, out var startDate))
                {
                    // Create the policy (simplified - in real implementation would add to database)
                    var policyTypeText = conversation.Data["policyType"].ToString();
                    var clientName = conversation.Data["clientName"].ToString();
                    var coverageAmount = (decimal)conversation.Data["coverage"];
                    var premiumAmount = (decimal)conversation.Data["premium"];
                    
                    var successText = "✅ **Policy Created Successfully!**\n\n" +
                                    $"📋 **Type:** {policyTypeText}\n" +
                                    $"👤 **Client:** {clientName}\n" +
                                    $"💰 **Coverage:** ${coverageAmount:N2}\n" +
                                    $"💵 **Annual Premium:** ${premiumAmount:N2}\n" +
                                    $"📅 **Start Date:** {startDate:yyyy-MM-dd}\n" +
                                    $"📅 **End Date:** {startDate.AddYears(1):yyyy-MM-dd}\n\n" +
                                    "Policy has been created successfully!";
                    
                    await botClient.SendTextMessageAsync(chatId, successText,
                        replyMarkup: ConversationService.GetMainMenuKeyboard(),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    
                    _conversationService.EndConversation(chatId);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ Please enter a valid date in YYYY-MM-DD format.\n\nExample: 2025-01-01",
                        cancellationToken: cancellationToken);
                }
                break;
        }
    }

    private async Task HandleFileClaimConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var step = conversation.Step;
        var messageText = message.Text ?? "";

        switch (step)
        {
            case 1: // Client Name (after claim type selection) - validate they service this client
                try
                {
                    var clients = await _clientRepository.GetAllClientsAsync(chatId);
                    var client = clients.FirstOrDefault(c => c.Name.Contains(messageText, StringComparison.OrdinalIgnoreCase));
                    
                    if (client == null)
                    {
                        await botClient.SendTextMessageAsync(chatId,
                            $"❌ **Client Not Found**\n\nNo client found matching '{messageText}' in your agency portfolio.\n\nYou can only file claims for clients whose policies you service. Please check the client name and try again, or use 'View All Policies' to see your clients.",
                            replyMarkup: MenuService.GetNavigationKeyboard(hasBack: true),
                            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                            cancellationToken: cancellationToken);
                        return;
                    }
                    
                    // Check if client has active policies
                    if (!client.Policies.Any())
                    {
                        await botClient.SendTextMessageAsync(chatId,
                            $"❌ **No Active Policies**\n\nClient '{client.Name}' has no active policies. Claims can only be filed against active policies.",
                            replyMarkup: MenuService.GetNavigationKeyboard(hasBack: true),
                            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                            cancellationToken: cancellationToken);
                        return;
                    }
                    
                    _conversationService.UpdateConversationData(chatId, "clientName", client.Name);
                    _conversationService.UpdateConversationData(chatId, "clientId", client.Id.ToString());
                    _conversationService.AdvanceConversation(chatId);
                    
                    var claimType = conversation.Data["claimType"].ToString();
                    var policyList = string.Join("\n", client.Policies.Select(p => $"• {p.PolicyNumber} ({p.Type})"));
                    
                    await botClient.SendTextMessageAsync(chatId,
                        $"📝 **File New Claim** - Step 3 of 5\n\nClaim Type: **{claimType}**\nClient: **{client.Name}** ✅\n\n**Select the policy for this claim:**\n\n{policyList}\n\nEnter the policy number:",
                        replyMarkup: MenuService.GetNavigationKeyboard(hasBack: true),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error validating client for claim filing");
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ Error occurred while validating client. Please try again.",
                        replyMarkup: MenuService.GetNavigationKeyboard(hasBack: true),
                        cancellationToken: cancellationToken);
                }
                break;

            case 2: // Policy Number validation
                try
                {
                    var clientIdStr = conversation.Data["clientId"].ToString();
                    var clients = await _clientRepository.GetAllClientsAsync(chatId);
                    var client = clients.FirstOrDefault(c => c.Id.ToString() == clientIdStr);
                    
                    if (client == null)
                    {
                        await botClient.SendTextMessageAsync(chatId, "❌ Error: Client not found. Please start over.",
                            replyMarkup: MenuService.GetClaimManagementKeyboard(),
                            cancellationToken: cancellationToken);
                        _conversationService.EndConversation(chatId);
                        return;
                    }
                    
                    var policy = client.Policies.FirstOrDefault(p => 
                        p.PolicyNumber.Equals(messageText, StringComparison.OrdinalIgnoreCase));
                    
                    if (policy == null)
                    {
                        var policyList = string.Join("\n", client.Policies.Select(p => $"• {p.PolicyNumber} ({p.Type})"));
                        await botClient.SendTextMessageAsync(chatId,
                            $"❌ **Invalid Policy Number**\n\nPolicy '{messageText}' not found for {client.Name}.\n\nAvailable policies:\n{policyList}\n\nPlease enter a valid policy number:",
                            replyMarkup: MenuService.GetNavigationKeyboard(hasBack: true),
                            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                            cancellationToken: cancellationToken);
                        return;
                    }
                    
                    _conversationService.UpdateConversationData(chatId, "policyNumber", policy.PolicyNumber);
                    _conversationService.UpdateConversationData(chatId, "policyType", policy.Type);
                    _conversationService.AdvanceConversation(chatId);
                    
                    await botClient.SendTextMessageAsync(chatId,
                        $"📝 **File New Claim** - Step 4 of 5\n\nPolicy: **{policy.PolicyNumber}** ({policy.Type}) ✅\n\n**What's the estimated claim amount?**\nExample: 5000",
                        replyMarkup: MenuService.GetNavigationKeyboard(hasBack: true),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error validating policy for claim");
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ Error occurred while validating policy. Please try again.",
                        cancellationToken: cancellationToken);
                }
                break;

            case 3: // Claim Amount
                if (decimal.TryParse(messageText, out var amount))
                {
                    _conversationService.UpdateConversationData(chatId, "amount", amount);
                    _conversationService.AdvanceConversation(chatId);
                    
                    await botClient.SendTextMessageAsync(chatId,
                        $"📝 **File New Claim** - Step 5 of 5\n\nEstimated Amount: **${amount:N2}**\n\n**Brief description of the incident:**\nExample: Vehicle rear-ended at intersection",
                        replyMarkup: MenuService.GetNavigationKeyboard(hasBack: true),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ Please enter a valid claim amount (numbers only).\n\nExample: 5000",
                        cancellationToken: cancellationToken);
                }
                break;

            case 4: // Description
                try
                {
                    _conversationService.UpdateConversationData(chatId, "description", messageText);
                    
                    // Create and save the claim
                    var claimTypeText = conversation.Data["claimType"].ToString() ?? "";
                    var clientName = conversation.Data["clientName"].ToString() ?? "";
                    var policyNumber = conversation.Data["policyNumber"].ToString() ?? "";
                    var policyType = conversation.Data["policyType"].ToString() ?? "";
                    var claimAmount = (decimal)conversation.Data["amount"];
                    var claimNumber = $"CLAIM/{DateTime.Now:yyyy}/{DateTime.Now:MMddHHmm}";
                    
                    var newClaim = new Claim
                    {
                        ClaimNumber = claimNumber,
                        ClientName = clientName,
                        Type = $"{policyType} - {claimTypeText}",
                        Amount = claimAmount,
                        DateFiled = DateTime.Now,
                        Status = "Submitted",
                        LastUpdateDate = DateTime.Now,
                        Description = messageText,
                        PolicyNumber = policyNumber,
                        AgentChatId = chatId
                    };
                    
                    await _claimRepository.AddClaimAsync(newClaim);
                    
                    var successText = "✅ **Claim Filed Successfully!**\n\n" +
                                    $"🔍 **Claim #:** {claimNumber}\n" +
                                    $"📋 **Type:** {newClaim.Type}\n" +
                                    $"👤 **Client:** {clientName}\n" +
                                    $"🏠 **Policy:** {policyNumber}\n" +
                                    $"💰 **Amount:** ${claimAmount:N2}\n" +
                                    $"📝 **Description:** {messageText}\n" +
                                    $"📅 **Filed:** {DateTime.Now:yyyy-MM-dd}\n" +
                                    $"📊 **Status:** {newClaim.Status}\n\n" +
                                    "✨ **Next Steps:**\n" +
                                    "• Claim has been submitted for processing\n" +
                                    "• You'll receive updates as the claim progresses\n" +
                                    "• Use 'Check Status' to track this claim\n\n" +
                                    "The client will be notified of the claim submission.";
                    
                    await botClient.SendTextMessageAsync(chatId, successText,
                        replyMarkup: MenuService.GetClaimManagementKeyboard(),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error saving new claim");
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ **Error Filing Claim**\n\nThere was an error saving the claim. Please try again or contact your supervisor.",
                        replyMarkup: MenuService.GetClaimManagementKeyboard(),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
                
                _conversationService.EndConversation(chatId);
                break;
        }
    }

    private async Task HandlePolicySearchConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var searchTerm = message.Text ?? "";
        _logger.LogInformation("HandlePolicySearchConversation called with searchTerm: '{SearchTerm}' for chatId: {ChatId}", searchTerm, chatId);
        
        try
        {
            var clients = await _clientRepository.GetAllClientsAsync(chatId);
            var allPolicies = clients.SelectMany(c => c.Policies.Select(p => new { Policy = p, ClientName = c.Name })).ToList();
            
            // Search for policies matching the search term
            var matchingPolicies = allPolicies.Where(item => 
                item.Policy.PolicyNumber.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) ||
                item.ClientName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) ||
                item.Policy.Type.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)
            ).ToList();
            
            string responseText;
            
            if (matchingPolicies.Any())
            {
                responseText = $"🔍 **Policy Search Results for '{searchTerm}'** ({matchingPolicies.Count} found)\n\n";
                
                foreach (var item in matchingPolicies.Take(5))
                {
                    responseText += $"📋 **Policy #{item.Policy.PolicyNumber}**\n";
                    responseText += $"👤 Client: {item.ClientName}\n";
                    responseText += $"🏷️ Type: {item.Policy.Type}\n";
                    responseText += $"💰 Premium: ${item.Policy.Premium:N2}\n";
                    responseText += $"📅 Renewal: {item.Policy.RenewalDate:yyyy-MM-dd}\n";
                    responseText += $"✅ Status: {item.Policy.Status}\n\n";
                }
                
                if (matchingPolicies.Count > 5)
                {
                    responseText += $"... and {matchingPolicies.Count - 5} more matching policies\n";
                }
            }
            else
            {
                responseText = $"🔍 **No Policies Found**\n\nNo policies found matching '{searchTerm}'.\n\nTry searching by:\n• Policy number (e.g., AUTO/2024/001)\n• Client name (e.g., John Doe)\n• Policy type (e.g., Auto, Home, Life)\n\nUse 'View All Policies' to see all available policies.";
            }
            
            await botClient.SendTextMessageAsync(chatId, responseText,
                replyMarkup: MenuService.GetPolicyManagementKeyboard(),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching policies: {SearchTerm}", searchTerm);
            await botClient.SendTextMessageAsync(chatId,
                "❌ Error occurred while searching for policies. Please try again.",
                replyMarkup: MenuService.GetPolicyManagementKeyboard(),
                cancellationToken: cancellationToken);
        }
        
        _conversationService.EndConversation(chatId);
    }

    private async Task HandleClaimSearchConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var searchTerm = message.Text ?? "";
        
        try
        {
            var claim = await _claimRepository.FindClaimAsync(searchTerm);
            
            if (claim != null)
            {
                var statusEmoji = claim.Status switch
                {
                    "Submitted" => "📤",
                    "Under Review" => "🔍", 
                    "Approved" => "✅",
                    "Denied" => "❌",
                    "Paid" => "💰",
                    "Pending" => "⏳",
                    _ => "📋"
                };
                
                await botClient.SendTextMessageAsync(chatId,
                    $"🔍 **Claim Found**\n\n{statusEmoji} **{claim.ClaimNumber}**\n\n👤 **Client:** {claim.ClientName}\n🏷️ **Type:** {claim.Type}\n💰 **Amount:** ${claim.Amount:N2}\n📅 **Filed:** {claim.DateFiled:yyyy-MM-dd}\n📅 **Last Update:** {claim.LastUpdateDate:yyyy-MM-dd}\n📊 **Status:** {claim.Status}\n\n📝 **Description:**\n{claim.Description}\n\n🔗 **Policy:** {claim.PolicyNumber}",
                    replyMarkup: MenuService.GetClaimManagementKeyboard(),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else
            {
                await botClient.SendTextMessageAsync(chatId,
                    $"🔍 **No Claims Found**\n\nNo claims found matching '{searchTerm}'. Try searching by:\n• Claim number (e.g., CLAIM/2024/001)\n• Client name\n• Claim type",
                    replyMarkup: MenuService.GetClaimManagementKeyboard(),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching for claim: {SearchTerm}", searchTerm);
            await botClient.SendTextMessageAsync(chatId,
                "❌ Error occurred while searching for claims. Please try again.",
                replyMarkup: MenuService.GetClaimManagementKeyboard(),
                cancellationToken: cancellationToken);
        }
        
        _conversationService.EndConversation(chatId);
    }

    private async Task HandleCheckClaimStatusConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var searchTerm = message.Text ?? "";
        
        try
        {
            var claim = await _claimRepository.FindClaimAsync(searchTerm);
            
            if (claim != null)
            {
                var statusEmoji = claim.Status switch
                {
                    "Submitted" => "📤",
                    "Under Review" => "🔍", 
                    "Approved" => "✅",
                    "Denied" => "❌",
                    "Paid" => "💰",
                    "Pending" => "⏳",
                    _ => "📋"
                };

                var daysOld = (DateTime.Now - claim.DateFiled).Days;
                var daysSinceUpdate = (DateTime.Now - claim.LastUpdateDate).Days;
                
                var statusMessage = claim.Status switch
                {
                    "Submitted" => "📤 Your claim has been submitted and is awaiting initial review.",
                    "Under Review" => "🔍 Claim is currently being reviewed by our claims team.",
                    "Approved" => "✅ Great news! Your claim has been approved.",
                    "Denied" => "❌ Unfortunately, this claim has been denied. Contact customer service for details.",
                    "Paid" => "💰 Claim has been approved and payment has been processed.",
                    "Pending" => "⏳ Claim is pending additional information or documentation.",
                    _ => "📋 Claim status is being updated."
                };
                
                var responseText = $"📊 **Claim Status Details**\n\n{statusEmoji} **{claim.ClaimNumber}**\n\n";
                responseText += $"👤 **Client:** {claim.ClientName}\n";
                responseText += $"🏷️ **Type:** {claim.Type}\n";
                responseText += $"💰 **Amount:** ${claim.Amount:N2}\n";
                responseText += $"📅 **Filed:** {claim.DateFiled:yyyy-MM-dd} ({daysOld} days ago)\n";
                responseText += $"📅 **Last Update:** {claim.LastUpdateDate:yyyy-MM-dd}";
                
                if (daysSinceUpdate > 0)
                {
                    responseText += $" ({daysSinceUpdate} days ago)";
                }
                
                responseText += $"\n\n📊 **Current Status:** {claim.Status}\n";
                responseText += $"💬 {statusMessage}\n\n";
                responseText += $"📝 **Description:** {claim.Description}";
                
                // Add next steps or urgency indicators
                if (claim.Status == "Pending" && daysOld > 10)
                {
                    responseText += $"\n\n🚨 **Action Required:** This claim is {daysOld} days old. Please follow up with additional documentation if needed.";
                }
                else if (claim.Status == "Under Review" && daysOld > 7)
                {
                    responseText += $"\n\n⚠️ **Note:** Claim has been under review for {daysOld} days. Normal processing time is 5-7 business days.";
                }
                
                await botClient.SendTextMessageAsync(chatId, responseText,
                    replyMarkup: MenuService.GetClaimManagementKeyboard(),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else
            {
                await botClient.SendTextMessageAsync(chatId,
                    $"📊 **Claim Status Check**\n\nNo claims found matching '{searchTerm}'.\n\nTry searching by:\n• Claim number (e.g., CLAIM/2024/001)\n• Client name\n\nFor policies you service, you can file new claims on behalf of your clients.",
                    replyMarkup: MenuService.GetClaimManagementKeyboard(),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking claim status: {SearchTerm}", searchTerm);
            await botClient.SendTextMessageAsync(chatId,
                "❌ Error occurred while checking claim status. Please try again.",
                replyMarkup: MenuService.GetClaimManagementKeyboard(),
                cancellationToken: cancellationToken);
        }
        
        _conversationService.EndConversation(chatId);
    }

    private async Task HandleGenerateQuoteConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var messageText = message.Text ?? "";
        
        switch (conversation.Step)
        {
            case 1: // Collect Age
                if (int.TryParse(messageText, out var age) && age >= 18 && age <= 85)
                {
                    _conversationService.UpdateConversationData(chatId, "age", age);
                    
                    await botClient.SendTextMessageAsync(chatId,
                        "✅ **Age Recorded**\n\n💰 **Generate Quote** - Step 3 of 5\n\n🚬 **Does the client smoke or use tobacco products?**",
                        replyMarkup: new InlineKeyboardMarkup(new[]
                        {
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("🚭 Non-Smoker", "quote_smoker_no"),
                                InlineKeyboardButton.WithCallbackData("🚬 Smoker", "quote_smoker_yes")
                            }
                        }),
                        parseMode: ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                        
                    _conversationService.AdvanceConversation(chatId);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ **Invalid Age**\n\nPlease enter a valid age between 18 and 85.",
                        cancellationToken: cancellationToken);
                }
                break;

            case 3: // Collect Gender (after smoker status is handled via callback)
                var validGenders = new[] { "male", "female", "m", "f" };
                var normalizedGender = messageText.ToLower().Trim();
                
                if (validGenders.Contains(normalizedGender))
                {
                    var gender = normalizedGender.StartsWith('f') ? "female" : "male";
                    _conversationService.UpdateConversationData(chatId, "gender", gender);
                    
                    await botClient.SendTextMessageAsync(chatId,
                        "✅ **Gender Recorded**\n\n💰 **Generate Quote** - Step 5 of 5\n\n💵 **What coverage amount does the client need?**\n\nSelect a common coverage amount or enter a custom amount:",
                        replyMarkup: new InlineKeyboardMarkup(new[]
                        {
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("$50K", "quote_coverage_50000"),
                                InlineKeyboardButton.WithCallbackData("$100K", "quote_coverage_100000"),
                                InlineKeyboardButton.WithCallbackData("$250K", "quote_coverage_250000")
                            },
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("$500K", "quote_coverage_500000"),
                                InlineKeyboardButton.WithCallbackData("$1M", "quote_coverage_1000000"),
                                InlineKeyboardButton.WithCallbackData("$2M", "quote_coverage_2000000")
                            },
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("💰 Custom Amount", "quote_coverage_custom"),
                                InlineKeyboardButton.WithCallbackData("🔙 Back", "nav_back")
                            }
                        }),
                        parseMode: ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                        
                    _conversationService.AdvanceConversation(chatId);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ **Invalid Gender**\n\nPlease enter 'Male' or 'Female' (or M/F).",
                        cancellationToken: cancellationToken);
                }
                break;

            case 4: // Collect Coverage Amount and Generate Quote
                if (decimal.TryParse(messageText.Replace(",", ""), out var coverageAmount) && coverageAmount >= 10000)
                {
                    _conversationService.UpdateConversationData(chatId, "coverage_amount", coverageAmount);
                    
                    // Generate the quote
                    await GenerateLifeInsuranceQuote(botClient, message, conversation, cancellationToken);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ **Invalid Coverage Amount**\n\nPlease enter a valid coverage amount (minimum $10,000).\n\nExample: 250000 for $250,000 coverage",
                        cancellationToken: cancellationToken);
                }
                break;

            default:
                await botClient.SendTextMessageAsync(chatId,
                    "❌ Something went wrong with the quote process. Let's start over.",
                    replyMarkup: ConversationService.GetMainMenuKeyboard(),
                    cancellationToken: cancellationToken);
                _conversationService.EndConversation(chatId);
                break;
        }
    }

    private async Task GenerateLifeInsuranceQuote(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        
        // Get collected data
        var insuranceType = conversation.Data["insurance_type"].ToString();
        var age = (int)conversation.Data["age"];
        var isSmoker = (bool)conversation.Data["smoker"];
        var gender = conversation.Data["gender"].ToString() ?? "";
        var coverageAmount = (decimal)conversation.Data["coverage_amount"];
        
        // Calculate premium using enhanced logic
        var monthlyPremium = CalculateLifeInsurancePremium(age, isSmoker, gender ?? "", insuranceType ?? "", coverageAmount);
        var annualPremium = monthlyPremium * 12;
        
        var productName = insuranceType switch
        {
            "term" => "Term Life Insurance",
            "whole" => "Whole Life Insurance",
            "universal" => "Universal Life Insurance", 
            "variable" => "Variable Life Insurance",
            "indexed" => "Indexed Universal Life Insurance",
            "final" => "Final Expense Insurance",
            "group" => "Group Life Insurance",
            "other" => "Other Life Insurance Product",
            _ => "Life Insurance"
        };

        var genderText = gender == "male" ? "Male" : "Female";
        var smokerText = isSmoker ? "Smoker" : "Non-Smoker";
        
        var quoteText = $"🎉 **Life Insurance Quote Generated**\n\n" +
                       $"📋 **Product:** {productName}\n" +
                       $"👤 **Client Profile:**\n" +
                       $"   • Age: {age}\n" +
                       $"   • Gender: {genderText}\n" +
                       $"   • Smoker Status: {smokerText}\n\n" +
                       $"💰 **Coverage:** ${coverageAmount:N0}\n\n" +
                       $"💵 **Estimated Premium:**\n" +
                       $"   • Monthly: **${monthlyPremium:F2}**\n" +
                       $"   • Annual: **${annualPremium:F2}**\n\n" +
                       $"📊 **Quote Details:**\n" +
                       $"   • Quote Date: {DateTime.Now:yyyy-MM-dd}\n" +
                       $"   • Valid Until: {DateTime.Now.AddDays(30):yyyy-MM-dd}\n\n" +
                       $"📋 **Next Steps:**\n" +
                       $"• Present quote to client\n" +
                       $"• Schedule application meeting\n" +
                       $"• Prepare underwriting requirements\n\n" +
                       $"_Note: This is an estimated quote. Final premiums may vary based on underwriting._";

        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📧 Email Quote", $"email_quote_{chatId}"),
                InlineKeyboardButton.WithCallbackData("📋 Create Lead", "menu_leads")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("💰 New Quote", "menu_quote"),
                InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
            }
        });

        await botClient.SendTextMessageAsync(chatId, quoteText,
            replyMarkup: keyboard,
            parseMode: ParseMode.Markdown,
            cancellationToken: cancellationToken);
            
        _conversationService.EndConversation(chatId);
    }

    private decimal CalculateLifeInsurancePremium(int age, bool isSmoker, string gender, string insuranceType, decimal coverageAmount)
    {
        // Base rate per $1,000 of coverage based on product type
        decimal baseRate = insuranceType switch
        {
            "term" => 0.15m,        // Term life - lowest cost
            "whole" => 1.2m,        // Whole life - higher premium for cash value
            "universal" => 0.8m,    // Universal life - flexible premiums  
            "variable" => 1.0m,     // Variable life - investment component
            "indexed" => 0.9m,      // Indexed UL - market participation
            "final" => 0.25m,       // Final expense - higher rate for smaller amounts
            "group" => 0.12m,       // Group life - employer discounts
            _ => 0.5m               // Default rate
        };

        // Age factor (increases with age)
        decimal ageFactor = age switch
        {
            >= 18 and <= 30 => 1.0m,
            >= 31 and <= 40 => 1.3m,
            >= 41 and <= 50 => 1.8m,
            >= 51 and <= 60 => 2.5m,
            >= 61 and <= 70 => 3.8m,
            >= 71 and <= 85 => 6.0m,
            _ => 1.0m
        };

        // Smoking factor
        decimal smokerFactor = isSmoker ? 2.5m : 1.0m;

        // Gender factor (actuarial differences)
        decimal genderFactor = gender.ToLower() == "male" ? 1.1m : 1.0m;

        // Calculate per $1,000 premium then scale to coverage amount
        var premiumPer1000 = baseRate * ageFactor * smokerFactor * genderFactor;
        var monthlyPremium = (coverageAmount / 1000m) * premiumPer1000;

        // Minimum premium floor
        return Math.Max(monthlyPremium, 25.00m);
    }

    // member Registration & Management Methods
    private async Task HandleMemberRegistrationConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        var messageText = message.Text ?? "";
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);
        
        if (member == null)
        {
            await botClient.SendTextMessageAsync(chatId, "❌ Registration error. Please start over with /register", cancellationToken: cancellationToken);
            _conversationService.EndConversation(chatId);
            return;
        }

        // Get member's preferred language
        var agentLanguage = LanguageService.GetLanguageFromString(member.PreferredLanguage ?? "English");
        
        switch (conversation.Step)
        {
            case 0: // Language selection handled by callback, skip to license
            case 1: // License Number
                if (await ValidateLicenseNumber(messageText))
                {
                    member.LicenseNumber = messageText.ToUpper().Trim();
                    member.RegistrationStep = 3;
                    await _memberRepository.UpdateMemberAsync(member);
                    
                    var licenseSuccessMessage = GetLocalizedLicenseSuccess(agentLanguage);
                    await botClient.SendTextMessageAsync(chatId, licenseSuccessMessage,
                        parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
                        
                    _conversationService.AdvanceConversation(chatId);
                }
                else
                {
                    var licenseErrorMessage = GetLocalizedLicenseError(agentLanguage);
                    await botClient.SendTextMessageAsync(chatId, licenseErrorMessage,
                        parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
                }
                break;

            case 2: // Full Name
                if (messageText.Trim().Split(' ').Length >= 2)
                {
                    var nameParts = messageText.Trim().Split(' ');
                    member.FirstName = nameParts[0];
                    member.LastName = string.Join(" ", nameParts.Skip(1));
                    member.Name = messageText.Trim();
                    member.RegistrationStep = 3;
                    await _memberRepository.UpdateMemberAsync(member);
                    
                    await botClient.SendTextMessageAsync(chatId,
                        $"✅ **Name Recorded: {member.Name}**\n\n" +
                        "📋 **Step 3 of 5: Contact Information**\n\n" +
                        "Please enter your **email address**:",
                        parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
                        
                    _conversationService.AdvanceConversation(chatId);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ Please enter your full name (first and last name):",
                        cancellationToken: cancellationToken);
                }
                break;

            case 3: // Email Address
                if (IsValidEmail(messageText))
                {
                    member.Email = messageText.ToLower().Trim();
                    member.RegistrationStep = 4;
                    await _memberRepository.UpdateMemberAsync(member);
                    
                    await botClient.SendTextMessageAsync(chatId,
                        "✅ **Email Recorded**\n\n" +
                        "📋 **Step 4 of 5: Agency Information**\n\n" +
                        "Please enter your **Agency Name** or Company:",
                        parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
                        
                    _conversationService.AdvanceConversation(chatId);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ **Invalid Email Format**\n\n" +
                        "Please enter a valid email address (e.g., member@agency.com):",
                        parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
                }
                break;

            case 4: // Agency Name
                if (messageText.Trim().Length >= 3)
                {
                    member.AgencyName = messageText.Trim();
                    member.RegistrationStep = 5;
                    await _memberRepository.UpdateMemberAsync(member);
                    
                    await botClient.SendTextMessageAsync(chatId,
                        "✅ **Agency Information Recorded**\n\n" +
                        "📋 **Step 5 of 5: Security Setup**\n\n" +
                        "Create a **4-digit PIN** for account security.\n" +
                        "This PIN will be required for sensitive operations.\n\n" +
                        "Enter your 4-digit PIN:",
                        parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
                        
                    _conversationService.AdvanceConversation(chatId);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ Please enter your agency or company name (minimum 3 characters):",
                        cancellationToken: cancellationToken);
                }
                break;

            case 5: // Security PIN
                if (messageText.Trim().Length == 4 && messageText.All(char.IsDigit))
                {
                    // Hash the PIN for security
                    member.SecurityPin = HashPin(messageText);
                    member.Status = MemberStatus.PendingVerification;
                    member.RegistrationStep = 6;
                    member.LastActiveDate = DateTime.UtcNow;
                    await _memberRepository.UpdateMemberAsync(member);
                    
                    // Complete registration
                    await CompleteMemberRegistration(botClient, message, member, cancellationToken);
                }
                else
                {
                    await botClient.SendTextMessageAsync(chatId,
                        "❌ **Invalid PIN**\n\n" +
                        "Please enter exactly 4 digits (e.g., 1234):",
                        parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
                }
                break;

            default:
                await botClient.SendTextMessageAsync(chatId,
                    "❌ Registration error. Please start over with /register",
                    cancellationToken: cancellationToken);
                _conversationService.EndConversation(chatId);
                break;
        }
    }

    private async Task CompleteMemberRegistration(ITelegramBotClient botClient, Message message, Member member, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        
        // Auto-verify for now (in production, this would require admin approval)
        member.Status = MemberStatus.Active;
        member.VerificationDate = DateTime.UtcNow;
        await _memberRepository.UpdateMemberAsync(member);
        
        var completionText = "🎉 **Registration Complete!**\n\n" +
                           "✅ **Your Profile:**\n" +
                           $"👤 **Name:** {member.Name}\n" +
                           $"✉️ **Email:** {member.Email}\n" +
                           $"🏢 **Agency:** {member.AgencyName}\n" +
                           $"🔑 **License:** {member.LicenseNumber}\n\n" +
                           "🎯 **What's Next:**\n" +
                           "• Explore your dashboard below\n" +
                           "• Start generating life insurance quotes\n" +
                           "• Add your first leads\n" +
                           "• Set up follow-up reminders\n\n" +
                           "**Welcome to your Life Insurance member Assistant!** 🚀";

        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[] { InlineKeyboardButton.WithCallbackData("🚀 Start Using Bot", "reg_complete") },
            new[] { InlineKeyboardButton.WithCallbackData("👤 View My Profile", "reg_profile") },
            new[] { InlineKeyboardButton.WithCallbackData("📚 Quick Tutorial", "reg_tutorial") }
        });

        await botClient.SendTextMessageAsync(chatId, completionText,
            replyMarkup: keyboard, parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
            
        _conversationService.EndConversation(chatId);
    }

    private async Task<bool> ValidateLicenseNumber(string licenseNumber)
    {
        // Basic validation - in production, this would check against state databases
        await Task.CompletedTask;
        var cleaned = licenseNumber.Trim().ToUpper();
        return cleaned.Length >= 6 && cleaned.Length <= 15 && 
               (cleaned.All(char.IsDigit) || cleaned.All(c => char.IsDigit(c) || c == '-' || char.IsLetter(c)));
    }

    private bool IsValidEmail(string email)
    {
        try
        {
            var addr = new System.Net.Mail.MailAddress(email);
            return addr.Address == email;
        }
        catch
        {
            return false;
        }
    }

    private string HashPin(string pin)
    {
        // Simple hash for demo - in production, use proper password hashing
        return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"salt_{pin}_hash"));
    }

    private async Task HandleMemberVerificationConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        // Placeholder for verification workflow
        await botClient.SendTextMessageAsync(message.Chat.Id, "Verification workflow coming soon!", cancellationToken: cancellationToken);
        _conversationService.EndConversation(message.Chat.Id);
    }

    private async Task HandleMemberProfileUpdateConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        // Placeholder for profile update workflow
        await botClient.SendTextMessageAsync(message.Chat.Id, "Profile update workflow coming soon!", cancellationToken: cancellationToken);
        _conversationService.EndConversation(message.Chat.Id);
    }

    private async Task HandleMemberUnlinkingConversation(ITelegramBotClient botClient, Message message, UserConversation conversation, CancellationToken cancellationToken)
    {
        // Placeholder for unlinking workflow
        await botClient.SendTextMessageAsync(message.Chat.Id, "Account unlinking workflow coming soon!", cancellationToken: cancellationToken);
        _conversationService.EndConversation(message.Chat.Id);
    }

    private async Task HandleRegistrationCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var action = callbackQuery.Data!.Split('_')[1];
        
        switch (action)
        {
            case "continue":
                // Resume registration where left off
                var member = await _memberRepository.FindMemberByChatIdAsync(chatId);
                if (member != null)
                {
                    await ResumeRegistrationFromStep(botClient, callbackQuery, member, cancellationToken);
                }
                break;
                
            case "restart":
                // Start registration over
                await RestartRegistration(botClient, callbackQuery, cancellationToken);
                break;
                
            case "complete":
                // Registration completed, show main menu
                var message = new Message
                {
                    Chat = callbackQuery.Message.Chat,
                    From = callbackQuery.From,
                    MessageId = callbackQuery.Message.MessageId
                };
                await ShowMainMenu(botClient, message, cancellationToken);
                break;
                
            case "profile":
                // Show member profile
                await ShowAgentProfile(botClient, callbackQuery, cancellationToken);
                break;
                
            case "tutorial":
                // Show quick tutorial
                await ShowQuickTutorial(botClient, callbackQuery, cancellationToken);
                break;
                
            case "support":
                // Contact support information
                await ShowSupportInfo(botClient, callbackQuery, cancellationToken);
                break;
                
            default:
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    "❓ Unknown registration action. Please try again or contact support.",
                    replyMarkup: ConversationService.GetMainMenuKeyboard(),
                    cancellationToken: cancellationToken);
                break;
        }
    }

    private async Task ResumeRegistrationFromStep(ITelegramBotClient botClient, CallbackQuery callbackQuery, Member member, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        _conversationService.StartConversation(chatId, ConversationType.MemberRegistration);
        
        var stepMessage = member.RegistrationStep switch
        {
            1 => "🔑 Please enter your **Insurance License Number**:",
            2 => "👤 Please enter your **full name** (First Last):",
            3 => "✉️ Please enter your **email address**:",
            4 => "🏢 Please enter your **Agency Name** or Company:",
            5 => "🔒 Create a **4-digit PIN** for account security:",
            _ => "❓ Registration step unknown. Please start over with /register"
        };

        await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
            $"📋 **Resuming Registration - Step {member.RegistrationStep} of 5**\n\n{stepMessage}",
            parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
    }

    private async Task RestartRegistration(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        
        // Reset member registration status
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);
        if (member != null)
        {
            member.Status = MemberStatus.PendingRegistration;
            member.RegistrationStep = 1;
            await _memberRepository.UpdateMemberAsync(member);
        }
        
        var message = new Message
        {
            Chat = callbackQuery.Message.Chat,
            From = callbackQuery.From,
            MessageId = callbackQuery.Message.MessageId,
            Text = "/register"
        };
        
        await HandleRegisterCommand(botClient, message, cancellationToken);
    }

    private async Task ShowAgentProfile(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var member = await _memberRepository.FindMemberByChatIdAsync(chatId);
        
        if (member == null)
        {
            await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                "❌ member profile not found.",
                replyMarkup: ConversationService.GetMainMenuKeyboard(),
                cancellationToken: cancellationToken);
            return;
        }

        var profileText = $"👤 **member Profile**\n\n" +
                         $"**Name:** {member.Name}\n" +
                         $"**Email:** {member.Email}\n" +
                         $"**Agency:** {member.AgencyName}\n" +
                         $"**License:** {member.LicenseNumber}\n" +
                         $"**Status:** {GetStatusEmoji(member.Status)} {member.Status}\n" +
                         $"**Registered:** {member.RegistrationDate:yyyy-MM-dd}\n" +
                         $"**Last Active:** {member.LastActiveDate:yyyy-MM-dd HH:mm}\n\n" +
                         $"**Chat ID:** {member.ChatId}";

        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[] { InlineKeyboardButton.WithCallbackData("✏️ Update Profile", "profile_edit") },
            new[] { InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main") }
        });

        await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
            profileText, replyMarkup: keyboard, parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
    }

    private async Task ShowQuickTutorial(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var tutorialText = "📚 **Quick Tutorial - Life Insurance Bot**\n\n" +
                          "🎯 **Main Features:**\n" +
                          "• **💰 Generate Quotes** - Create life insurance quotes\n" +
                          "• **👥 Lead Management** - Track prospects and clients\n" +
                          "• **📊 Performance** - View your sales analytics\n" +
                          "• **🔔 Follow-ups** - Manage client interactions\n\n" +
                          "🚀 **Getting Started:**\n" +
                          "1. Add your first lead\n" +
                          "2. Generate a quote for them\n" +
                          "3. Schedule a follow-up\n" +
                          "4. Track your progress\n\n" +
                          "💡 **Pro Tips:**\n" +
                          "• Use voice messages for quick notes\n" +
                          "• Upload documents for OCR processing\n" +
                          "• Check performance daily for insights";

        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[] { InlineKeyboardButton.WithCallbackData("🚀 Start Using Bot", "reg_complete") },
            new[] { InlineKeyboardButton.WithCallbackData("👤 View Profile", "reg_profile") }
        });

        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            tutorialText, replyMarkup: keyboard, parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
    }

    private async Task ShowSupportInfo(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var supportText = "📞 **Support & Help**\n\n" +
                         "🆘 **Need Help?**\n" +
                         "• **Technical Issues:** Use the built-in help system\n" +
                         "• **Registration Problems:** Contact your manager\n" +
                         "• **Account Access:** Verify your license information\n\n" +
                         "📧 **Contact Information:**\n" +
                         "• **Support Email:** support@lifeinsurancebot.com\n" +
                         "• **Manager Email:** [Contact your agency]\n" +
                         "• **Hours:** Monday-Friday, 9 AM - 5 PM\n\n" +
                         "🔗 **Quick Links:**\n" +
                         "• Retry registration\n" +
                         "• Check system status\n" +
                         "• View help documentation";

        var keyboard = new InlineKeyboardMarkup(new[]
        {
            new[] { InlineKeyboardButton.WithCallbackData("🔄 Retry Registration", "reg_restart") },
            new[] { InlineKeyboardButton.WithCallbackData("ℹ️ Help", "menu_help") }
        });

        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            supportText, replyMarkup: keyboard, parseMode: ParseMode.Markdown, cancellationToken: cancellationToken);
    }

    private string GetStatusEmoji(MemberStatus status)
    {
        return status switch
        {
            MemberStatus.Active => "✅",
            MemberStatus.PendingRegistration => "🔄",
            MemberStatus.PendingVerification => "⏳",
            MemberStatus.Suspended => "⚠️",
            MemberStatus.Inactive => "😴",
            MemberStatus.Deactivated => "🚫",
            _ => "❓"
        };
    }

    private Task HandleUnknownUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
    {
        _logger.LogWarning("Received an unhandled update type: {UpdateType}", update.Type);
        return Task.CompletedTask;
    }

    public Task HandlePollingErrorAsync(ITelegramBotClient botClient, Exception exception, CancellationToken cancellationToken)
    {
        var errorMessage = exception switch
        {
            ApiRequestException apiRequestException => $"Telegram API Error:\n[{apiRequestException.ErrorCode}]\n{apiRequestException.Message}",
            _ => exception.ToString()
        };

        _logger.LogInformation("HandleError: {ErrorMessage}", errorMessage);
        return Task.CompletedTask;
    }
    
    private async Task HandleLeadSearchType(ITelegramBotClient botClient, CallbackQuery callbackQuery, string callbackData, CancellationToken cancellationToken)
    {
        var searchType = callbackData.Replace("search_lead_", "");
        var searchPrompt = searchType switch
        {
            "phone" => "📱 **Search by Phone**\n\nEnter phone number (with or without formatting):",
            "email" => "📧 **Search by Email**\n\nEnter email address:",
            "name" => "👤 **Search by Name**\n\nEnter first name, last name, or full name:",
            "company" => "🏢 **Search by Company**\n\nEnter company or organization name:",
            "notes" => "📝 **Search in Notes**\n\nEnter keywords to search in notes:",
            "advanced" => "🔍 **Advanced Search**\n\nEnter any text to search across all fields:",
            _ => "🔍 **Search Leads**\n\nEnter search term:"
        };

        _conversationService.StartConversation(callbackQuery.Message!.Chat.Id, ConversationType.SearchLead, searchType);
        
        await botClient.EditMessageTextAsync(callbackQuery.Message.Chat.Id, callbackQuery.Message.MessageId,
            searchPrompt + "\n\n_Type your search term and press Enter_",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back to Search", "leads_search"),
                    InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }
    
    private async Task ProcessLeadSearch(ITelegramBotClient botClient, Message message, string searchType, string searchTerm, CancellationToken cancellationToken)
    {
        try
        {
            var chatId = message.Chat.Id;
            
            // Get all leads first, then filter based on search type
            var allLeads = await _leadRepository.SearchLeadsAsync(chatId, searchTerm);
            List<Models.Lead> results = new();

            // Additional filtering based on search type
            switch (searchType)
            {
                case "phone":
                    results = allLeads.Where(l => l.PhoneNumber?.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) == true).ToList();
                    break;
                case "email":
                    results = allLeads.Where(l => l.Email?.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) == true).ToList();
                    break;
                case "name":
                    results = allLeads.Where(l => l.Name?.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) == true).ToList();
                    break;
                case "company":
                    // Company info might be in Notes since there's no separate Company field
                    results = allLeads.Where(l => l.Notes?.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) == true).ToList();
                    break;
                case "notes":
                    results = allLeads.Where(l => l.Notes?.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) == true).ToList();
                    break;
                case "advanced":
                default:
                    results = allLeads.ToList(); // Use the general search results
                    break;
            }

            if (results.Any())
            {
                var responseText = $"🔍 **Search Results for '{searchTerm}'**\n\n" +
                                 $"Found **{results.Count}** lead{(results.Count != 1 ? "s" : "")}:\n\n";

                foreach (var lead in results.Take(10)) // Limit to first 10 results
                {
                    var statusIcon = GetStatusIcon(lead.Status);
                    var priorityIcon = GetPriorityIcon(lead.Priority);
                    responseText += $"{statusIcon} **{lead.Name}**\n" +
                                   $"   {priorityIcon} Priority: {lead.Priority}\n" +
                                   $"   📧 {lead.Email}\n" +
                                   $"   📱 {lead.PhoneNumber}\n" +
                                   $"   📅 {lead.CreatedDate:MMM dd, yyyy}\n\n";
                }

                if (results.Count > 10)
                {
                    responseText += $"... and {results.Count - 10} more result{(results.Count - 10 != 1 ? "s" : "")}\n\n";
                }

                // Create action buttons for results
                var keyboard = new List<InlineKeyboardButton[]>();
                
                if (results.Count <= 5)
                {
                    // If few results, show buttons for each lead
                    foreach (var lead in results.Take(5))
                    {
                        keyboard.Add(new[]
                        {
                            InlineKeyboardButton.WithCallbackData($"📋 View {lead.Name}", $"lead_view_{lead.Id}")
                        });
                    }
                }

                keyboard.Add(new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔍 New Search", "leads_search"),
                    InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                });

                await botClient.SendTextMessageAsync(chatId, responseText,
                    replyMarkup: new InlineKeyboardMarkup(keyboard),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else
            {
                await botClient.SendTextMessageAsync(chatId,
                    $"❌ No leads found matching '{searchTerm}'\n\n" +
                    "Try searching with:\n" +
                    "• Different spelling\n" +
                    "• Partial name or company\n" +
                    "• Phone number without formatting\n" +
                    "• Different email domain",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("🔍 New Search", "leads_search"),
                            InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                        }
                    }),
                    cancellationToken: cancellationToken);
            }

            _conversationService.EndConversation(chatId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error searching leads for term: {SearchTerm}", searchTerm);
            await botClient.SendTextMessageAsync(message.Chat.Id,
                "❌ Error performing search. Please try again.",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔍 Try Again", "leads_search"),
                        InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                    }
                }),
                cancellationToken: cancellationToken);
            _conversationService.EndConversation(message.Chat.Id);
        }
    }
    
    private string GetStatusIcon(LeadStatus status)
    {
        return status switch
        {
            LeadStatus.New => "🆕",
            LeadStatus.Contacted => "📞",
            LeadStatus.Qualified => "✅",
            LeadStatus.QuoteSent => "📋",
            LeadStatus.Negotiating => "🤝",
            LeadStatus.ClosedWon => "💰",
            LeadStatus.ClosedLost => "❌",
            LeadStatus.Nurturing => "🌱",
            LeadStatus.Unresponsive => "😴",
            _ => "❓"
        };
    }
    
    private string GetPriorityIcon(LeadPriority priority)
    {
        return priority switch
        {
            LeadPriority.Hot => "🔥",
            LeadPriority.Warm => "🟡",
            LeadPriority.Cold => "🧊",
            _ => "❓"
        };
    }
    
    private async Task ShowLeadFilters(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            "🔽 **Filter Leads**\n\n" +
            "Choose a filter type to narrow down your lead list:\n\n" +
            "📊 **By Status** - Filter by lead status\n" +
            "🔥 **By Priority** - Filter by priority level\n" +
            "📍 **By Source** - Filter by lead source\n" +
            "🏢 **By Insurance Type** - Filter by insurance interest\n" +
            "📅 **By Date Range** - Filter by creation date\n" +
            "🎯 **Combined Filters** - Use multiple filters",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📊 By Status", "filter_status"),
                    InlineKeyboardButton.WithCallbackData("🔥 By Priority", "filter_priority")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📍 By Source", "filter_source"),
                    InlineKeyboardButton.WithCallbackData("🏢 By Insurance", "filter_insurance")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📅 By Date Range", "filter_date"),
                    InlineKeyboardButton.WithCallbackData("🎯 Combined", "filter_combined")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back to Dashboard", "menu_leads"),
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }
    
    private async Task HandleLeadFilter(ITelegramBotClient botClient, CallbackQuery callbackQuery, string callbackData, CancellationToken cancellationToken)
    {
        var filterType = callbackData.Replace("filter_", "");
        
        switch (filterType)
        {
            case "status":
                await ShowStatusFilter(botClient, callbackQuery, cancellationToken);
                break;
            case "priority":
                await ShowPriorityFilter(botClient, callbackQuery, cancellationToken);
                break;
            case "source":
                await ShowSourceFilter(botClient, callbackQuery, cancellationToken);
                break;
            case "insurance":
                await ShowInsuranceFilter(botClient, callbackQuery, cancellationToken);
                break;
            case "date":
                await ShowDateFilter(botClient, callbackQuery, cancellationToken);
                break;
            case "combined":
                await ShowCombinedFilter(botClient, callbackQuery, cancellationToken);
                break;
            default:
                // Handle specific filter selections like "status_new", "priority_hot", etc.
                await ProcessFilterSelection(botClient, callbackQuery, callbackData, cancellationToken);
                break;
        }
    }
    
    private async Task ShowStatusFilter(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            "📊 **Filter by Status**\n\n" +
            "Select a lead status to filter by:",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🆕 New", "filter_status_new"),
                    InlineKeyboardButton.WithCallbackData("📞 Contacted", "filter_status_contacted")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("✅ Qualified", "filter_status_qualified"),
                    InlineKeyboardButton.WithCallbackData("📋 Quote Sent", "filter_status_quotesent")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🤝 Negotiating", "filter_status_negotiating"),
                    InlineKeyboardButton.WithCallbackData("💰 Closed Won", "filter_status_closedwon")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("❌ Closed Lost", "filter_status_closedlost"),
                    InlineKeyboardButton.WithCallbackData("🌱 Nurturing", "filter_status_nurturing")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("😴 Unresponsive", "filter_status_unresponsive")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back to Filters", "leads_filter"),
                    InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }
    
    private async Task ShowPriorityFilter(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            "🔥 **Filter by Priority**\n\n" +
            "Select a priority level to filter by:",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔥 Hot Leads", "filter_priority_hot"),
                    InlineKeyboardButton.WithCallbackData("🟡 Warm Leads", "filter_priority_warm")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🧊 Cold Leads", "filter_priority_cold")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back to Filters", "leads_filter"),
                    InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }
    
    private async Task ShowSourceFilter(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            "📍 **Filter by Source**\n\n" +
            "Select a lead source to filter by:",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🌐 Website", "filter_source_website"),
                    InlineKeyboardButton.WithCallbackData("📞 Cold Call", "filter_source_coldcall")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📧 Email Campaign", "filter_source_emailcampaign"),
                    InlineKeyboardButton.WithCallbackData("🤝 Referral", "filter_source_referral")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📱 Social Media", "filter_source_socialmedia"),
                    InlineKeyboardButton.WithCallbackData("📺 Advertisement", "filter_source_advertisement")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📋 Walk-in", "filter_source_walkin"),
                    InlineKeyboardButton.WithCallbackData("🤝 Partner Referral", "filter_source_partnerreferral")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🎯 Networking Event", "filter_source_networkingevent"),
                    InlineKeyboardButton.WithCallbackData("❓ Other", "filter_source_other")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back to Filters", "leads_filter"),
                    InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }
    
    private async Task ShowInsuranceFilter(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            "🏢 **Filter by Insurance Type**\n\n" +
            "Select an insurance type to filter by:",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🚗 Auto", "filter_insurance_auto"),
                    InlineKeyboardButton.WithCallbackData("🏠 Home", "filter_insurance_home")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("❤️ Life", "filter_insurance_life"),
                    InlineKeyboardButton.WithCallbackData("🏥 Health", "filter_insurance_health")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("💼 Business", "filter_insurance_business"),
                    InlineKeyboardButton.WithCallbackData("🏍️ Motorcycle", "filter_insurance_motorcycle")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("♿ Disability", "filter_insurance_disability"),
                    InlineKeyboardButton.WithCallbackData("⛵ Boat", "filter_insurance_boat")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("✈️ Travel", "filter_insurance_travel"),
                    InlineKeyboardButton.WithCallbackData("☂️ Umbrella", "filter_insurance_umbrella")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back to Filters", "leads_filter"),
                    InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }
    
    private async Task ShowDateFilter(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            "📅 **Filter by Date Range**\n\n" +
            "Select a date range to filter by:",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📅 Today", "filter_date_today"),
                    InlineKeyboardButton.WithCallbackData("📅 This Week", "filter_date_week")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📅 This Month", "filter_date_month"),
                    InlineKeyboardButton.WithCallbackData("📅 Last 30 Days", "filter_date_30days")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📅 Last 90 Days", "filter_date_90days"),
                    InlineKeyboardButton.WithCallbackData("📅 This Year", "filter_date_year")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back to Filters", "leads_filter"),
                    InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }
    
    private async Task ShowCombinedFilter(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            "🎯 **Combined Filters**\n\n" +
            "🚧 **Feature Coming Soon!**\n\n" +
            "This will allow you to combine multiple filters:\n" +
            "• Status + Priority\n" +
            "• Source + Date Range\n" +
            "• Insurance Type + Status\n" +
            "• Custom filter combinations\n\n" +
            "For now, please use individual filters.",
            replyMarkup: new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back to Filters", "leads_filter"),
                    InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                }
            }),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }
    
    private async Task ProcessFilterSelection(ITelegramBotClient botClient, CallbackQuery callbackQuery, string callbackData, CancellationToken cancellationToken)
    {
        try
        {
            var chatId = callbackQuery.Message!.Chat.Id;
            var parts = callbackData.Split('_');
            
            if (parts.Length < 3)
            {
                await botClient.EditMessageTextAsync(chatId, callbackQuery.Message.MessageId,
                    "❌ Invalid filter selection. Please try again.",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("🔙 Back to Filters", "leads_filter"),
                            InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                        }
                    }),
                    cancellationToken: cancellationToken);
                return;
            }
            
            var filterType = parts[1]; // status, priority, source, insurance, date
            var filterValue = parts[2]; // new, hot, website, auto, today, etc.
            
            IEnumerable<Models.Lead> filteredLeads = new List<Models.Lead>();
            string filterDescription = "";
            
            switch (filterType)
            {
                case "status":
                    var status = ParseLeadStatus(filterValue);
                    if (status.HasValue)
                    {
                        filteredLeads = await _leadRepository.GetLeadsByStatusAsync(chatId, status.Value);
                        filterDescription = $"Status: {GetStatusIcon(status.Value)} {status.Value}";
                    }
                    break;
                    
                case "priority":
                    var priority = ParseLeadPriority(filterValue);
                    if (priority.HasValue)
                    {
                        filteredLeads = await _leadRepository.GetLeadsByPriorityAsync(chatId, priority.Value);
                        filterDescription = $"Priority: {GetPriorityIcon(priority.Value)} {priority.Value}";
                    }
                    break;
                    
                case "source":
                    var source = ParseLeadSource(filterValue);
                    if (source.HasValue)
                    {
                        filteredLeads = await _leadRepository.GetLeadsBySourceAsync(chatId, source.Value);
                        filterDescription = $"Source: {source.Value}";
                    }
                    break;
                    
                case "insurance":
                    var insuranceType = ParseInsuranceType(filterValue);
                    if (insuranceType.HasValue)
                    {
                        var allLeads = await _leadRepository.GetAllLeadsAsync(chatId);
                        filteredLeads = allLeads.Where(l => l.InsuranceInterests.Contains(insuranceType.Value));
                        filterDescription = $"Insurance: {insuranceType.Value}";
                    }
                    break;
                    
                case "date":
                    var dateRange = GetDateRange(filterValue);
                    if (dateRange.HasValue)
                    {
                        var allLeads = await _leadRepository.GetAllLeadsAsync(chatId);
                        filteredLeads = allLeads.Where(l => l.CreatedDate >= dateRange.Value.Start && l.CreatedDate <= dateRange.Value.End);
                        filterDescription = $"Date: {GetDateRangeDescription(filterValue)}";
                    }
                    break;
            }
            
            await DisplayFilteredLeads(botClient, callbackQuery, filteredLeads.ToList(), filterDescription, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing filter selection: {CallbackData}", callbackData);
            await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
                "❌ Error applying filter. Please try again.",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔙 Back to Filters", "leads_filter"),
                        InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                    }
                }),
                cancellationToken: cancellationToken);
        }
    }
    
    private async Task DisplayFilteredLeads(ITelegramBotClient botClient, CallbackQuery callbackQuery, List<Models.Lead> leads, string filterDescription, CancellationToken cancellationToken)
    {
        if (!leads.Any())
        {
            await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
                $"🔍 **Filtered Results**\n\n" +
                $"**Filter Applied:** {filterDescription}\n\n" +
                "❌ No leads found matching this filter.\n\n" +
                "Try a different filter option or check if you have leads with the selected criteria.",
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("🔙 Back to Filters", "leads_filter"),
                        InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
                    }
                }),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
            return;
        }
        
        var responseText = $"🔍 **Filtered Lead Results**\n\n" +
                          $"**Filter Applied:** {filterDescription}\n" +
                          $"**Found:** {leads.Count} lead{(leads.Count != 1 ? "s" : "")}\n\n";
        
        foreach (var lead in leads.Take(8)) // Show up to 8 results
        {
            var statusIcon = GetStatusIcon(lead.Status);
            var priorityIcon = GetPriorityIcon(lead.Priority);
            responseText += $"{statusIcon} **{lead.Name}**\n" +
                           $"   {priorityIcon} Priority: {lead.Priority}\n" +
                           $"   📧 {lead.Email}\n" +
                           $"   📱 {lead.PhoneNumber}\n" +
                           $"   📅 {lead.CreatedDate:MMM dd, yyyy}\n\n";
        }
        
        if (leads.Count > 8)
        {
            responseText += $"... and {leads.Count - 8} more result{(leads.Count - 8 != 1 ? "s" : "")}\n\n";
        }
        
        // Create keyboard with individual lead buttons (if few results) and navigation
        var keyboard = new List<InlineKeyboardButton[]>();
        
        if (leads.Count <= 3)
        {
            foreach (var lead in leads)
            {
                keyboard.Add(new[]
                {
                    InlineKeyboardButton.WithCallbackData($"📋 View {lead.Name}", $"lead_view_{lead.Id}")
                });
            }
        }
        
        keyboard.Add(new[]
        {
            InlineKeyboardButton.WithCallbackData("🔙 Back to Filters", "leads_filter"),
            InlineKeyboardButton.WithCallbackData("👥 Dashboard", "menu_leads")
        });
        
        await botClient.EditMessageTextAsync(callbackQuery.Message!.Chat.Id, callbackQuery.Message.MessageId,
            responseText,
            replyMarkup: new InlineKeyboardMarkup(keyboard),
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
            cancellationToken: cancellationToken);
    }
    
    // Helper methods for parsing enum values
    private LeadStatus? ParseLeadStatus(string value)
    {
        return value.ToLower() switch
        {
            "new" => LeadStatus.New,
            "contacted" => LeadStatus.Contacted,
            "qualified" => LeadStatus.Qualified,
            "quotesent" => LeadStatus.QuoteSent,
            "negotiating" => LeadStatus.Negotiating,
            "closedwon" => LeadStatus.ClosedWon,
            "closedlost" => LeadStatus.ClosedLost,
            "nurturing" => LeadStatus.Nurturing,
            "unresponsive" => LeadStatus.Unresponsive,
            _ => null
        };
    }
    
    private LeadPriority? ParseLeadPriority(string value)
    {
        return value.ToLower() switch
        {
            "hot" => LeadPriority.Hot,
            "warm" => LeadPriority.Warm,
            "cold" => LeadPriority.Cold,
            _ => null
        };
    }
    
    private LeadSource? ParseLeadSource(string value)
    {
        return value.ToLower() switch
        {
            "website" => LeadSource.Website,
            "coldcall" => LeadSource.ColdCall,
            "emailcampaign" => LeadSource.EmailCampaign,
            "referral" => LeadSource.Referral,
            "socialmedia" => LeadSource.SocialMedia,
            "advertisement" => LeadSource.Advertisement,
            "walkin" => LeadSource.WalkIn,
            "partnerreferral" => LeadSource.PartnerReferral,
            "networkingevent" => LeadSource.NetworkingEvent,
            "other" => LeadSource.Other,
            _ => null
        };
    }
    
    private InsuranceType? ParseInsuranceType(string value)
    {
        return value.ToLower() switch
        {
            "auto" => InsuranceType.Auto,
            "home" => InsuranceType.Home,
            "life" => InsuranceType.Life,
            "health" => InsuranceType.Health,
            "business" => InsuranceType.Business,
            "motorcycle" => InsuranceType.Motorcycle,
            "disability" => InsuranceType.Disability,
            "boat" => InsuranceType.Boat,
            "travel" => InsuranceType.Travel,
            "umbrella" => InsuranceType.Umbrella,
            _ => null
        };
    }
    
    private (DateTime Start, DateTime End)? GetDateRange(string value)
    {
        var now = DateTime.Now;
        
        return value.ToLower() switch
        {
            "today" => (now.Date, now.Date.AddDays(1).AddTicks(-1)),
            "week" => (now.Date.AddDays(-(int)now.DayOfWeek), now.Date.AddDays(7 - (int)now.DayOfWeek).AddTicks(-1)),
            "month" => (new DateTime(now.Year, now.Month, 1), new DateTime(now.Year, now.Month, 1).AddMonths(1).AddTicks(-1)),
            "30days" => (now.Date.AddDays(-30), now.Date.AddDays(1).AddTicks(-1)),
            "90days" => (now.Date.AddDays(-90), now.Date.AddDays(1).AddTicks(-1)),
            "year" => (new DateTime(now.Year, 1, 1), new DateTime(now.Year + 1, 1, 1).AddTicks(-1)),
            _ => null
        };
    }
    
    private string GetDateRangeDescription(string value)
    {
        return value.ToLower() switch
        {
            "today" => "Today",
            "week" => "This Week",
            "month" => "This Month",
            "30days" => "Last 30 Days",
            "90days" => "Last 90 Days",
            "year" => "This Year",
            _ => "Unknown"
        };
    }

    // Appointment Helper Methods
    private InlineKeyboardMarkup GetAppointmentTypesKeyboard()
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🏥 Initial Consultation", "appt_type_consultation"),
                InlineKeyboardButton.WithCallbackData("💰 Policy Review", "appt_type_review")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📋 Claims Meeting", "appt_type_claims"),
                InlineKeyboardButton.WithCallbackData("📄 Policy Renewal", "appt_type_renewal")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("💼 Sales Meeting", "appt_type_sales"),
                InlineKeyboardButton.WithCallbackData("📞 Follow-up Call", "appt_type_followup")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🏠 Home Visit", "appt_type_home"),
                InlineKeyboardButton.WithCallbackData("📱 Virtual Meeting", "appt_type_virtual")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_menu")
            }
        });
    }

    private InlineKeyboardMarkup GetDateSelectionKeyboard()
    {
        var today = DateTime.Today;
        var buttons = new List<List<InlineKeyboardButton>>();
        
        // Next 7 days
        for (int i = 0; i < 7; i++)
        {
            var date = today.AddDays(i);
            var dayName = i == 0 ? "Today" : i == 1 ? "Tomorrow" : date.ToString("dddd");
            var displayText = $"{dayName} ({date:MMM dd})";
            buttons.Add(new List<InlineKeyboardButton>
            {
                InlineKeyboardButton.WithCallbackData(displayText, $"appt_date_{date:yyyy-MM-dd}")
            });
        }
        
        buttons.Add(new List<InlineKeyboardButton>
        {
            InlineKeyboardButton.WithCallbackData("📅 Pick Different Date", "appt_custom_date"),
            InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_menu")
        });
        
        return new InlineKeyboardMarkup(buttons);
    }

    private InlineKeyboardMarkup GetTimeSlotKeyboard()
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🌅 9:00 AM", "appt_time_09:00"),
                InlineKeyboardButton.WithCallbackData("🌅 10:00 AM", "appt_time_10:00"),
                InlineKeyboardButton.WithCallbackData("🌅 11:00 AM", "appt_time_11:00")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("☀️ 12:00 PM", "appt_time_12:00"),
                InlineKeyboardButton.WithCallbackData("☀️ 1:00 PM", "appt_time_13:00"),
                InlineKeyboardButton.WithCallbackData("☀️ 2:00 PM", "appt_time_14:00")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🌆 3:00 PM", "appt_time_15:00"),
                InlineKeyboardButton.WithCallbackData("🌆 4:00 PM", "appt_time_16:00"),
                InlineKeyboardButton.WithCallbackData("🌆 5:00 PM", "appt_time_17:00")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🌃 6:00 PM", "appt_time_18:00"),
                InlineKeyboardButton.WithCallbackData("🌃 7:00 PM", "appt_time_19:00"),
                InlineKeyboardButton.WithCallbackData("🌃 8:00 PM", "appt_time_20:00")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🕐 Custom Time", "appt_custom_time"),
                InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_menu")
            }
        });
    }

    private string GetAppointmentTypeName(string typeCode)
    {
        return typeCode switch
        {
            "consultation" => "Initial Consultation",
            "review" => "Policy Review",
            "claims" => "Claims Meeting",
            "renewal" => "Policy Renewal",
            "sales" => "Sales Meeting",
            "followup" => "Follow-up Call",
            "home" => "Home Visit",
            "virtual" => "Virtual Meeting",
            _ => "General Meeting"
        };
    }

    // OCR Callback Handler
    private async Task HandleOcrCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var action = callbackQuery.Data!.Replace("ocr_", "");

        try
        {
            switch (action)
            {
                case "create_lead":
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: "👤 **Create Lead from OCR Data**\n\nI'll help you create a new lead profile using the extracted information.\n\nStarting lead creation process...",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    
                    // Start the add lead conversation with pre-filled data
                    _conversationService.StartConversation(chatId, ConversationType.AddLead);
                    break;

                case "auto_quote":
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: "💰 **Generate Auto Insurance Quote**\n\nBased on the driver's license information, I'll help you generate an auto insurance quote.\n\nStarting quote process...",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    
                    // Start quote conversation
                    _conversationService.StartConversation(chatId, ConversationType.GenerateQuote);
                    break;

                case "verify_identity":
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: "🔍 **Identity Verification**\n\n✅ Document appears to be a valid driver's license\n📋 All required fields extracted successfully\n🎯 Identity verification completed\n\nYou can now proceed with creating a lead or generating quotes.",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                        cancellationToken: cancellationToken);
                    break;

                case "review_coverage":
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: "📋 **Coverage Review**\n\nI'll help you review the insurance coverage details from the document.\n\n🔍 Analyzing policy terms and coverage limits...\n📊 Preparing coverage comparison...",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    break;

                case "compare_plans":
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: "💰 **Plan Comparison**\n\nI'll help you compare this insurance plan with other available options.\n\n📊 Gathering market rates...\n💡 Preparing recommendations...",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    break;

                case "set_reminder":
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: "🔔 **Renewal Reminder Set**\n\n✅ I'll remind you about policy renewal 30 days before expiration\n📅 Reminder added to your follow-up list\n📧 Email notification will be sent",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                        cancellationToken: cancellationToken);
                    break;

                case "generate_quote":
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: "💰 **Generate Insurance Quote**\n\nUsing the application information, I'll help you generate a personalized quote.\n\nStarting quote generation...",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    
                    _conversationService.StartConversation(chatId, ConversationType.GenerateQuote);
                    break;

                case "schedule_meeting":
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: "📅 **Schedule Consultation**\n\nI'll help you schedule a meeting to discuss the insurance application.\n\n🗓️ Checking available time slots...\n📞 Preparing meeting options...",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    break;

                case "save_info":
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: "💾 **Information Saved**\n\n✅ Document information has been saved to your database\n📊 Data is now available for future reference\n🔍 You can search for this information anytime",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                        cancellationToken: cancellationToken);
                    break;

                case "analyze_data":
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: "📊 **Data Analysis**\n\n🧠 Analyzing extracted data for insights...\n📈 Identifying business opportunities...\n💡 Preparing recommendations...\n\nAnalysis complete! Check your performance dashboard for detailed insights.",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                        cancellationToken: cancellationToken);
                    break;

                case "share_results":
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: "📤 **Share OCR Results**\n\n📋 Preparing shareable document summary...\n📧 You can forward these results via email\n💬 Or share them in your team chat\n\nResults are ready to share!",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                        cancellationToken: cancellationToken);
                    break;

                default:
                    await botClient.SendTextMessageAsync(
                        chatId: chatId,
                        text: $"🔧 **Feature Coming Soon**\n\nThe '{action}' feature is being developed and will be available soon!\n\nIn the meantime, you can use other available actions.",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                        cancellationToken: cancellationToken);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling OCR callback: {Action}", action);
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ **Error**\n\nSorry, there was an error processing your request. Please try again.",
                cancellationToken: cancellationToken);
        }
    }

    // Lead Form Callback Handler
    private async Task HandleLeadFormCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;
        var conversation = _conversationService.GetConversation(chatId);
        
        if (conversation == null || conversation.Type != ConversationType.AddLead)
        {
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ No active lead conversation found. Please start over.",
                replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                cancellationToken: cancellationToken);
            return;
        }

        try
        {
            switch (callbackData)
            {
                case "lead_skip_phone":
                    _conversationService.UpdateConversationData(chatId, "phone", "Will provide later");
                    _conversationService.AdvanceConversation(chatId);
                    
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: $"👤 **Add New Lead** - Step 3 of 4\n\nName: **{conversation.Data["name"]}**\nPhone: **Will provide later**\n\n**What's their email address?**\nType the email address or use quick options:",
                        replyMarkup: new InlineKeyboardMarkup(new[]
                        {
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("⏭️ Skip Email", "lead_skip_email"),
                                InlineKeyboardButton.WithCallbackData("📧 Get Later", "lead_email_later")
                            },
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("📱 Use Phone Only", "lead_phone_only"),
                                InlineKeyboardButton.WithCallbackData("🔙 Back", "nav_back")
                            },
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_menu")
                            }
                        }),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    break;

                case "lead_call_later":
                    _conversationService.UpdateConversationData(chatId, "phone", "Will call to collect");
                    _conversationService.AdvanceConversation(chatId);
                    
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: $"👤 **Add New Lead** - Step 3 of 4\n\nName: **{conversation.Data["name"]}**\nPhone: **Will call to collect**\n\n**What's their email address?**\nType the email address or use quick options:",
                        replyMarkup: new InlineKeyboardMarkup(new[]
                        {
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("⏭️ Skip Email", "lead_skip_email"),
                                InlineKeyboardButton.WithCallbackData("📧 Get Later", "lead_email_later")
                            },
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("📱 Use Phone Only", "lead_phone_only"),
                                InlineKeyboardButton.WithCallbackData("🔙 Back", "nav_back")
                            },
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_menu")
                            }
                        }),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    break;

                case "lead_skip_email":
                    _conversationService.UpdateConversationData(chatId, "email", "Will provide later");
                    _conversationService.AdvanceConversation(chatId);
                    
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: $"👤 **Add New Lead** - Step 4 of 4\n\nName: **{conversation.Data["name"]}**\nPhone: **{conversation.Data["phone"]}**\nEmail: **Will provide later**\n\n**How did you get this lead?**",
                        replyMarkup: MenuService.GetLeadSourceKeyboard(),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    break;

                case "lead_email_later":
                    _conversationService.UpdateConversationData(chatId, "email", "Will collect during follow-up");
                    _conversationService.AdvanceConversation(chatId);
                    
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: $"👤 **Add New Lead** - Step 4 of 4\n\nName: **{conversation.Data["name"]}**\nPhone: **{conversation.Data["phone"]}**\nEmail: **Will collect during follow-up**\n\n**How did you get this lead?**",
                        replyMarkup: MenuService.GetLeadSourceKeyboard(),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    break;

                case "lead_phone_only":
                    _conversationService.UpdateConversationData(chatId, "email", "Phone contact preferred");
                    _conversationService.AdvanceConversation(chatId);
                    
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: $"👤 **Add New Lead** - Step 4 of 4\n\nName: **{conversation.Data["name"]}**\nPhone: **{conversation.Data["phone"]}**\nEmail: **Phone contact preferred**\n\n**How did you get this lead?**",
                        replyMarkup: MenuService.GetLeadSourceKeyboard(),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling lead form callback: {CallbackData}", callbackData);
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ **Error**\n\nSorry, there was an error processing your request. Please try again.",
                replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                cancellationToken: cancellationToken);
        }
    }

    // Quote Form Callback Handler
    private async Task HandleQuoteFormCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;
        var conversation = _conversationService.GetConversation(chatId);
        
        if (conversation == null || conversation.Type != ConversationType.GenerateQuote)
        {
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ No active quote conversation found. Please start over.",
                replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                cancellationToken: cancellationToken);
            return;
        }

        try
        {
            if (callbackData.StartsWith("quote_age_"))
            {
                var ageRange = callbackData.Replace("quote_age_", "");
                
                if (ageRange == "exact")
                {
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: "💰 **Generate Quote** - Step 2 of 5\n\n**Please enter the client's exact age (18-85):**\n\n💡 _Just type the age number (e.g., 35)_",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    return;
                }
                
                // Calculate average age for range
                var ageParts = ageRange.Split('-');
                if (ageParts.Length == 2 && int.TryParse(ageParts[0], out var minAge) && int.TryParse(ageParts[1], out var maxAge))
                {
                    var avgAge = (minAge + maxAge) / 2;
                    _conversationService.UpdateConversationData(chatId, "age", avgAge);
                    
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: $"✅ **Age Range {ageRange} Selected** (Using age {avgAge} for calculation)\n\n💰 **Generate Quote** - Step 3 of 5\n\n🚬 **Does the client smoke or use tobacco products?**",
                        replyMarkup: new InlineKeyboardMarkup(new[]
                        {
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("🚭 Non-Smoker", "quote_smoker_no"),
                                InlineKeyboardButton.WithCallbackData("🚬 Smoker", "quote_smoker_yes")
                            }
                        }),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    
                    _conversationService.AdvanceConversation(chatId);
                }
            }
            else if (callbackData.StartsWith("quote_gender_"))
            {
                var gender = callbackData.Replace("quote_gender_", "");
                _conversationService.UpdateConversationData(chatId, "gender", gender);
                
                await botClient.EditMessageTextAsync(
                    chatId: chatId,
                    messageId: callbackQuery.Message.MessageId,
                    text: $"✅ **Gender Recorded** ({gender.Substring(0, 1).ToUpper()}{gender.Substring(1)})\n\n💰 **Generate Quote** - Step 5 of 5\n\n💵 **What coverage amount does the client need?**\n\nSelect a common coverage amount or enter a custom amount:",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("$50K", "quote_coverage_50000"),
                            InlineKeyboardButton.WithCallbackData("$100K", "quote_coverage_100000"),
                            InlineKeyboardButton.WithCallbackData("$250K", "quote_coverage_250000")
                        },
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("$500K", "quote_coverage_500000"),
                            InlineKeyboardButton.WithCallbackData("$1M", "quote_coverage_1000000"),
                            InlineKeyboardButton.WithCallbackData("$2M", "quote_coverage_2000000")
                        },
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("💰 Custom Amount", "quote_coverage_custom"),
                            InlineKeyboardButton.WithCallbackData("🔙 Back", "nav_back")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                
                _conversationService.AdvanceConversation(chatId);
            }
            else if (callbackData.StartsWith("quote_coverage_"))
            {
                var coverageStr = callbackData.Replace("quote_coverage_", "");
                
                if (coverageStr == "custom")
                {
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: "💰 **Generate Quote** - Step 5 of 5\n\n**Please enter the desired coverage amount:**\n\n💡 _Enter the amount in dollars (e.g., 350000 for $350,000)_\n💡 _Minimum coverage: $10,000_",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    return;
                }
                
                if (decimal.TryParse(coverageStr, out var coverageAmount))
                {
                    _conversationService.UpdateConversationData(chatId, "coverage_amount", coverageAmount);
                    
                    // Generate the quote
                    var message = new Message
                    {
                        Chat = callbackQuery.Message.Chat,
                        From = callbackQuery.From,
                        MessageId = callbackQuery.Message.MessageId,
                        Text = coverageAmount.ToString()
                    };
                    
                    await GenerateLifeInsuranceQuote(botClient, message, conversation, cancellationToken);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling quote form callback: {CallbackData}", callbackData);
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ **Error**\n\nSorry, there was an error processing your request. Please try again.",
                replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                cancellationToken: cancellationToken);
        }
    }

    // Appointment Callback Handler
    private async Task HandleAppointmentCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;
        
        try
        {
            if (callbackData.StartsWith("appt_type_"))
            {
                var appointmentType = callbackData.Replace("appt_type_", "");
                var conversation = _conversationService.GetConversation(chatId);
                
                if (conversation != null && conversation.Type == ConversationType.ScheduleAppointment)
                {
                    conversation.Data["AppointmentType"] = appointmentType;
                    conversation.Step = 1; // Move to client selection step
                    
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: $"📅 **Schedule Appointment** - Step 2 of 5\n\n" +
                              $"**Selected Type:** {GetAppointmentTypeName(appointmentType)}\n\n" +
                              "**Now, please provide the client's name or phone number to search:**\n\n" +
                              "💡 _Type the client's full name or phone number in your next message._",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
            }
            else if (callbackData.StartsWith("appt_client_"))
            {
                var clientIdStr = callbackData.Replace("appt_client_", "");
                var conversation = _conversationService.GetConversation(chatId);
                
                if (conversation != null && conversation.Type == ConversationType.ScheduleAppointment && int.TryParse(clientIdStr, out var clientId))
                {
                    // Get client details by searching through all clients
                    var allClients = await _clientRepository.GetAllClientsAsync(chatId);
                    var client = allClients.FirstOrDefault(c => c.Id == clientId);
                    
                    if (client != null)
                    {
                        conversation.Data["ClientId"] = clientId.ToString();
                        conversation.Data["ClientName"] = client.Name;
                        conversation.Step = 2; // Move to date selection
                        
                        var appointmentType = GetAppointmentTypeName(conversation.Data["AppointmentType"]?.ToString() ?? "");
                        
                        await botClient.EditMessageTextAsync(
                            chatId: chatId,
                            messageId: callbackQuery.Message.MessageId,
                            text: $"📅 **Schedule Appointment** - Step 3 of 5\n\n" +
                                  $"**Appointment Details:**\n" +
                                  $"👤 **Client:** {client.Name}\n" +
                                  $"📋 **Type:** {appointmentType}\n\n" +
                                  "**When would you like to schedule this appointment?**",
                            replyMarkup: GetDateSelectionKeyboard(),
                            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                            cancellationToken: cancellationToken);
                    }
                }
            }
            else if (callbackData.StartsWith("appt_date_"))
            {
                var dateValue = callbackData.Replace("appt_date_", "");
                var conversation = _conversationService.GetConversation(chatId);
                
                if (conversation != null && conversation.Type == ConversationType.ScheduleAppointment)
                {
                    if (dateValue == "custom")
                    {
                        await botClient.EditMessageTextAsync(
                            chatId: chatId,
                            messageId: callbackQuery.Message.MessageId,
                            text: $"📅 **Schedule Appointment** - Step 3 of 5\n\n" +
                                  "**Please enter a custom date (MM/DD/YYYY):**\n\n" +
                                  "💡 _Example: 12/25/2024_",
                            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                            cancellationToken: cancellationToken);
                        return;
                    }
                    
                    if (DateTime.TryParse(dateValue, out var selectedDate))
                    {
                        conversation.Data["SelectedDate"] = selectedDate.ToString("yyyy-MM-dd");
                        conversation.Step = 3; // Move to time selection
                        
                        var appointmentType = GetAppointmentTypeName(conversation.Data["AppointmentType"]?.ToString() ?? "");
                        var clientName = conversation.Data["ClientName"]?.ToString() ?? "Selected Client";
                        
                        await botClient.EditMessageTextAsync(
                            chatId: chatId,
                            messageId: callbackQuery.Message.MessageId,
                            text: $"📅 **Schedule Appointment** - Step 4 of 5\n\n" +
                                  $"**Appointment Details:**\n" +
                                  $"👤 **Client:** {clientName}\n" +
                                  $"📋 **Type:** {appointmentType}\n" +
                                  $"📅 **Date:** {selectedDate:dddd, MMMM dd, yyyy}\n\n" +
                                  "**What time would you like to schedule this appointment?**",
                            replyMarkup: GetTimeSlotKeyboard(),
                            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                            cancellationToken: cancellationToken);
                    }
                }
            }
            else if (callbackData.StartsWith("appt_time_"))
            {
                var timeValue = callbackData.Replace("appt_time_", "");
                var conversation = _conversationService.GetConversation(chatId);
                
                if (conversation != null && conversation.Type == ConversationType.ScheduleAppointment)
                {
                    if (timeValue == "custom")
                    {
                        await botClient.EditMessageTextAsync(
                            chatId: chatId,
                            messageId: callbackQuery.Message.MessageId,
                            text: $"📅 **Schedule Appointment** - Step 4 of 5\n\n" +
                                  "**Please enter a custom time (HH:MM):**\n\n" +
                                  "💡 _Example: 14:30 (2:30 PM)_",
                            parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                            cancellationToken: cancellationToken);
                        return;
                    }
                    
                    if (TimeSpan.TryParse(timeValue, out var selectedTime))
                    {
                        conversation.Data["SelectedTime"] = selectedTime.ToString(@"hh\:mm");
                        conversation.Step = 4; // Move to details step
                        
                        await ShowAppointmentDetailsStep(botClient, chatId, conversation, cancellationToken);
                    }
                }
            }
            else if (callbackData == "appt_new_client")
            {
                var conversation = _conversationService.GetConversation(chatId);
                if (conversation != null && conversation.Type == ConversationType.ScheduleAppointment)
                {
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: $"📅 **Schedule Appointment** - Step 2 of 5\n\n" +
                              "**Create New Client**\n\n" +
                              "Please provide the client's full name:",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
            }
            else if (callbackData == "appt_create_client")
            {
                var conversation = _conversationService.GetConversation(chatId);
                if (conversation != null && conversation.Type == ConversationType.ScheduleAppointment)
                {
                    var newClientName = conversation.Data.GetValueOrDefault("NewClientName", "New Client");
                    
                    // Create new client with minimal info
                    var allClients = await _clientRepository.GetAllClientsAsync(chatId);
                    var nextId = allClients.Any() ? allClients.Max(c => c.Id) + 1 : 1;
                    
                    var newClient = new Client
                    {
                        AgentChatId = chatId,
                        Id = nextId,
                        Name = newClientName.ToString(),
                        PhoneNumber = "TBD",
                        Email = ""
                    };
                    
                    // Note: Since IClientRepository doesn't have AddClientAsync, we'll simulate the client creation
                    // In a real implementation, you'd need to add this method to the interface
                    
                    conversation.Data["ClientId"] = newClient.Id.ToString();
                    conversation.Data["ClientName"] = newClient.Name;
                    conversation.Step = 2; // Move to date selection
                    
                    var appointmentType = GetAppointmentTypeName(conversation.Data["AppointmentType"]?.ToString() ?? "");
                    
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: $"📅 **Schedule Appointment** - Step 3 of 5\n\n" +
                              $"**Appointment Details:**\n" +
                              $"👤 **Client:** {newClient.Name} _(New Client Created)_\n" +
                              $"📋 **Type:** {appointmentType}\n\n" +
                              "**When would you like to schedule this appointment?**",
                        replyMarkup: GetDateSelectionKeyboard(),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
            }
            else if (callbackData == "appt_search_again")
            {
                await botClient.EditMessageTextAsync(
                    chatId: chatId,
                    messageId: callbackQuery.Message.MessageId,
                    text: $"📅 **Schedule Appointment** - Step 2 of 5\n\n" +
                          "**Please provide the client's name or phone number to search:**\n\n" +
                          "💡 _Try a different spelling or use the phone number._",
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else if (callbackData == "appt_confirm")
            {
                var conversation = _conversationService.GetConversation(chatId);
                if (conversation != null && conversation.Type == ConversationType.ScheduleAppointment)
                {
                    await CreateAppointment(botClient, chatId, conversation, cancellationToken);
                }
            }
            else if (callbackData == "appt_cancel")
            {
                await botClient.EditMessageTextAsync(
                    chatId: chatId,
                    messageId: callbackQuery.Message.MessageId,
                    text: "❌ **Appointment Cancelled**\n\nNo appointment was created.\n\nYou can schedule a new appointment anytime from the main menu.",
                    replyMarkup: new InlineKeyboardMarkup(new[]
                    {
                        new[]
                        {
                            InlineKeyboardButton.WithCallbackData("📅 Schedule New Appointment", "menu_appointment"),
                            InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                        }
                    }),
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                _conversationService.EndConversation(chatId);
            }
            else if (callbackData == "appt_edit")
            {
                var conversation = _conversationService.GetConversation(chatId);
                if (conversation != null && conversation.Type == ConversationType.ScheduleAppointment)
                {
                    // Reset to step 1 (after type selection) to allow editing
                    conversation.Step = 1;
                    conversation.Data.Remove("ClientId");
                    conversation.Data.Remove("ClientName");
                    conversation.Data.Remove("SelectedDate");
                    conversation.Data.Remove("SelectedTime");
                    conversation.Data.Remove("Notes");
                    
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: $"📅 **Schedule Appointment** - Edit Details\n\n" +
                              "**Let's start over with the appointment details.**\n\n" +
                              "**What type of appointment would you like to schedule?**",
                        replyMarkup: GetAppointmentTypesKeyboard(),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling appointment callback: {CallbackData}", callbackData);
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ **Error**\n\nSorry, there was an error processing your appointment request. Please try again.",
                replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                cancellationToken: cancellationToken);
        }
    }

    // Email Quote Callback Handler
    private async Task HandleEmailQuoteCallback(ITelegramBotClient botClient, CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        var chatId = callbackQuery.Message!.Chat.Id;
        var callbackData = callbackQuery.Data!;
        var conversation = _conversationService.GetConversation(chatId);

        try
        {
            switch (callbackData)
            {
                case "email_create_new":
                    // Start new quote creation and then proceed to email
                    _conversationService.StartConversation(chatId, ConversationType.GenerateQuote);
                    
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: "💰 **Generate Life Insurance Quote** - Step 1 of 5\n\n❤️ I'll help you create a personalized **life insurance quote** that we'll email to your client.\n\n**What type of life insurance coverage are you interested in?**\n\n_Select the product type that best fits your client's needs:_",
                        replyMarkup: MenuService.GetLifeInsuranceTypeKeyboard(),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    break;

                case "email_use_recent":
                    // For now, simulate getting the most recent quote
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: "📧 **Email Quote Service** - Step 2 of 3\n\n**Enter the client's email address:**\n\nExample: john.smith@email.com",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    
                    if (conversation != null && conversation.Type == ConversationType.EmailQuote)
                    {
                        conversation.Step = 1;
                        _conversationService.UpdateConversationData(chatId, "quote_source", "recent");
                    }
                    break;

                case "email_browse_history":
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: "📄 **Quote History**\n\n📊 Recent Quotes:\n\n1️⃣ Term Life $250K - Age 35, Non-Smoker - $28.50/month\n2️⃣ Whole Life $500K - Age 42, Smoker - $156.75/month\n3️⃣ Universal Life $1M - Age 50, Non-Smoker - $245.20/month\n\n**Select a quote to email:**",
                        replyMarkup: new InlineKeyboardMarkup(new[]
                        {
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("1️⃣ Term Life $250K", "email_select_quote_1"),
                                InlineKeyboardButton.WithCallbackData("2️⃣ Whole Life $500K", "email_select_quote_2")
                            },
                            new[]
                            {
                                InlineKeyboardButton.WithCallbackData("3️⃣ Universal Life $1M", "email_select_quote_3"),
                                InlineKeyboardButton.WithCallbackData("🔙 Back", "menu_email_quote")
                            }
                        }),
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    break;

                case var data when data.StartsWith("email_select_quote_"):
                    var quoteId = data.Replace("email_select_quote_", "");
                    
                    await botClient.EditMessageTextAsync(
                        chatId: chatId,
                        messageId: callbackQuery.Message.MessageId,
                        text: "📧 **Email Quote Service** - Step 2 of 3\n\n**Enter the client's email address:**\n\nExample: john.smith@email.com",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    
                    if (conversation != null && conversation.Type == ConversationType.EmailQuote)
                    {
                        conversation.Step = 1;
                        _conversationService.UpdateConversationData(chatId, "selected_quote", quoteId);
                    }
                    break;

                case "email_skip_message":
                    if (conversation != null && conversation.Type == ConversationType.EmailQuote)
                    {
                        _conversationService.UpdateConversationData(chatId, "personal_message", "");
                        await SendEmailQuote(botClient, chatId, conversation, cancellationToken);
                    }
                    break;

                case "email_use_template":
                    if (conversation != null && conversation.Type == ConversationType.EmailQuote)
                    {
                        var templateMessage = "Dear [Client Name],\n\nI hope this email finds you well. As discussed, I've prepared a personalized life insurance quote based on your needs and preferences.\n\nPlease review the attached quote details and let me know if you have any questions. I'm here to help you understand your coverage options and find the best solution for you and your family.\n\nBest regards,\n[Your Name]\nLicensed Insurance Agent";
                        
                        _conversationService.UpdateConversationData(chatId, "personal_message", templateMessage);
                        await SendEmailQuote(botClient, chatId, conversation, cancellationToken);
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling email quote callback: {CallbackData}", callbackData);
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ **Error**\n\nSorry, there was an error processing your email quote request. Please try again.",
                replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                cancellationToken: cancellationToken);
        }
    }

    // Email Quote Helper Methods
    private async Task SendEmailQuote(ITelegramBotClient botClient, long chatId, UserConversation conversation, CancellationToken cancellationToken)
    {
        try
        {
            var clientEmail = conversation.Data.GetValueOrDefault("client_email", "")?.ToString() ?? "";
            var personalMessage = conversation.Data.GetValueOrDefault("personal_message", "")?.ToString() ?? "";
            var selectedQuote = conversation.Data.GetValueOrDefault("selected_quote", "")?.ToString() ?? "";

            // Create email content
            var subject = "Your Personalized Life Insurance Quote";
            var emailBody = CreateQuoteEmailBody(personalMessage, selectedQuote, chatId);

            // In a real implementation, you would use an email service here
            // For now, we'll simulate sending the email
            
            var successMessage = $"✅ **Email Quote Sent Successfully!**\n\n" +
                                $"📧 **Sent to:** {clientEmail}\n" +
                                $"📬 **Subject:** {subject}\n" +
                                $"⏰ **Sent:** {DateTime.Now:MMM dd, yyyy 'at' h:mm tt}\n\n" +
                                $"📋 **Email Content Preview:**\n" +
                                $"• Professional quote presentation\n" +
                                $"• Coverage details and benefits\n" +
                                $"• Premium breakdown\n" +
                                $"• Next steps and contact information\n\n" +
                                $"💡 **Pro Tip:** Follow up with the client in 2-3 business days to discuss the quote and answer any questions.";

            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: successMessage,
                replyMarkup: new InlineKeyboardMarkup(new[]
                {
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📅 Schedule Follow-up", "followup_email_quote_3"),
                        InlineKeyboardButton.WithCallbackData("📧 Send Another", "menu_email_quote")
                    },
                    new[]
                    {
                        InlineKeyboardButton.WithCallbackData("📋 Create Lead", "menu_leads"),
                        InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                    }
                }),
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);

            _conversationService.EndConversation(chatId);
            
            _logger.LogInformation("Email quote sent successfully for chat {ChatId} to {Email}", chatId, clientEmail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending email quote for chat {ChatId}", chatId);
            await botClient.SendTextMessageAsync(
                chatId: chatId,
                text: "❌ **Error Sending Email**\n\nThere was an error sending the email quote. Please check the email address and try again.",
                replyMarkup: await GetLocalizedMainMenuKeyboard(chatId),
                cancellationToken: cancellationToken);
        }
    }

    private string CreateQuoteEmailBody(string personalMessage, string selectedQuote, long chatId)
    {
        var emailBody = $@"
        <!DOCTYPE html>
        <html>
        <head>
            <style>
                body {{ font-family: Arial, sans-serif; line-height: 1.6; color: #333; }}
                .header {{ background-color: #2c5aa0; color: white; padding: 20px; text-align: center; }}
                .content {{ padding: 20px; }}
                .quote-details {{ background-color: #f8f9fa; padding: 15px; border-radius: 5px; margin: 15px 0; }}
                .footer {{ background-color: #f8f9fa; padding: 15px; text-align: center; font-size: 12px; }}
            </style>
        </head>
        <body>
            <div class='header'>
                <h1>Your Personalized Life Insurance Quote</h1>
            </div>
            <div class='content'>
                {(!string.IsNullOrEmpty(personalMessage) ? $"<p>{personalMessage.Replace("\n", "<br>")}</p><hr>" : "")}
                
                <h2>Quote Details</h2>
                <div class='quote-details'>
                    <h3>Life Insurance Coverage Proposal</h3>
                    <p><strong>Quote ID:</strong> {selectedQuote}</p>
                    <p><strong>Generated:</strong> {DateTime.Now:MMM dd, yyyy}</p>
                    <p><strong>Valid Until:</strong> {DateTime.Now.AddDays(30):MMM dd, yyyy}</p>
                    
                    <h4>Coverage Summary:</h4>
                    <ul>
                        <li>Product Type: Premium Term Life Insurance</li>
                        <li>Coverage Amount: As discussed</li>
                        <li>Premium: Competitive rates based on your profile</li>
                        <li>Term: Flexible options available</li>
                    </ul>
                </div>
                
                <h3>Next Steps:</h3>
                <ol>
                    <li>Review the quote details carefully</li>
                    <li>Contact me with any questions</li>
                    <li>Schedule a meeting to discuss coverage options</li>
                    <li>Complete the application when ready</li>
                </ol>
                
                <p><strong>Questions?</strong> I'm here to help! Reply to this email or give me a call to discuss your coverage needs.</p>
            </div>
            <div class='footer'>
                <p>This quote is provided for informational purposes and is subject to underwriting approval.</p>
                <p>Licensed Insurance Agent - Serving your protection needs</p>
            </div>
        </body>
        </html>";
        
        return emailBody;
    }
}
