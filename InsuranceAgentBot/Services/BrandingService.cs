using Telegram.Bot.Types.ReplyMarkups;

namespace InsuranceAgentBot.Services;

public static class BrandingService
{
    public const string BotName = "Insurance Agent Assistant";
    public const string CompanyName = "Professional Insurance Services";
    public const string BrandEmoji = "🏢";
    public const string PrimaryColor = "#2c5aa0"; // Professional blue
    
    public static class Templates
    {
        public static string GetBrandedHeader(string title)
        {
            return $"{BrandEmoji} **{BotName}**\n\n" +
                   $"📋 **{title}**\n" +
                   $"━━━━━━━━━━━━━━━━━━━━\n\n";
        }
        
        public static string GetBrandedFooter()
        {
            return $"\n━━━━━━━━━━━━━━━━━━━━\n" +
                   $"🤖 *Powered by {BotName}*\n" +
                   $"💼 *{CompanyName}*";
        }
        
        public static string GetSuccessMessage(string action)
        {
            return $"✅ **Success!**\n\n" +
                   $"{action} completed successfully.\n\n" +
                   $"🎯 *Your productivity partner*";
        }
        
        public static string GetErrorMessage(string error)
        {
            return $"❌ **Oops!**\n\n" +
                   $"{error}\n\n" +
                   $"🔧 *We're here to help - try again or contact support*";
        }
    }
    
    public static class Keyboards
    {
        public static InlineKeyboardMarkup GetBrandedMainMenu()
        {
            return new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("💰 Generate Quote", "menu_quote"),
                    InlineKeyboardButton.WithCallbackData("👥 Manage Leads", "menu_leads")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📅 Appointments", "menu_appointments"),
                    InlineKeyboardButton.WithCallbackData("📧 Email Quote", "menu_email_quote")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("📊 Daily Briefing", "menu_briefing"),
                    InlineKeyboardButton.WithCallbackData("📋 Process Claims", "menu_claims")
                },
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("⚙️ Settings", "menu_settings"),
                    InlineKeyboardButton.WithCallbackData("❓ Help & Support", "menu_help")
                }
            });
        }
        
        public static InlineKeyboardMarkup GetBrandedBackButton(string returnTo = "nav_main")
        {
            return new InlineKeyboardMarkup(new[]
            {
                new[]
                {
                    InlineKeyboardButton.WithCallbackData("🔙 Back", returnTo),
                    InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_main")
                }
            });
        }
    }
}