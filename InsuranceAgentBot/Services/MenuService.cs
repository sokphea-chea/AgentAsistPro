using Telegram.Bot.Types.ReplyMarkups;

namespace InsuranceAgentBot.Services;

public class MenuService
{
    public static string GetWelcomeMessage(string firstName)
    {
        return $"🎉 Welcome {firstName}!\n\n" +
               "I'm your **Life Insurance Agent Assistant**. I specialize in helping you with:\n\n" +
               "👤 **Lead Management** - Track potential life insurance clients and prospects\n" +
               "💰 **Quote Generation** - Create personalized life insurance quotes (Term, Whole, Universal, Variable, IUL)\n" +
               "📋 **Policy Management** - Manage life insurance policies, riders, and beneficiaries\n" +
               "🏥 **Claim Processing** - Process death benefits, cash value withdrawals, and policy loans\n" +
               "📅 **Appointments** - Schedule client meetings, policy reviews, and annual checkups\n" +
               "🔔 **Follow-ups** - Premium payment reminders and policy renewal notifications\n" +
               "📊 **Analytics** - Track life insurance sales performance and commission reports\n" +
               "🧠 **Knowledge Base** - Life insurance products, underwriting guidelines, and industry insights\n" +
               "📱 **Document Processing** - Applications, medical records, beneficiary forms, and policy documents\n" +
               "🔗 **CRM Integration** - Sync with agency management and life insurance carrier systems\n\n" +
               "**Specializing in Life Insurance Products Only** ❤️\n\n" +
               "Choose an option below to get started! 👇";
    }

    public static string GetHelpMessage()
    {
        return "🆘 **How to Use This Bot**\n\n" +
               "**⚡ Quick Commands:**\n" +
               "• `/start` - Main dashboard\n" +
               "• `/profile` - My platform account & settings\n" +
               "• `/register` - Platform registration\n" +
               "• `/quote` - Generate insurance quote\n" +
               "• `/help` - Show this help message\n\n" +
               "**🎯 Quick Actions:**\n" +
               "• Use the buttons below for common tasks\n" +
               "• Tap 🏠 Main Menu to see all options\n\n" +
               "**💬 Conversation Mode:**\n" +
               "• I'll guide you step-by-step through complex tasks\n" +
               "• Just follow the prompts and buttons\n\n" +
               "**📱 Documents:**\n" +
               "• Send photos of documents for automatic processing\n" +
               "• I can extract text and key information\n\n" +
               "**🔍 Smart Search:**\n" +
               "• Ask questions in natural language\n" +
               "• Example: 'What's the coverage for flood damage?'\n\n" +
               "**⚡ Pro Tips:**\n" +
               "• Use inline buttons for faster navigation\n" +
               "• Type 'menu' anytime to return to main menu\n" +
               "• All your data is automatically saved\n\n" +
               "Need more help? Just ask me anything! 😊";
    }

    public static InlineKeyboardMarkup GetFollowUpActionKeyboard(string followUpId)
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("✅ Mark Complete", $"complete_{followUpId}"),
                InlineKeyboardButton.WithCallbackData("📅 Reschedule", $"reschedule_{followUpId}")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📝 Add Note", $"note_{followUpId}"),
                InlineKeyboardButton.WithCallbackData("🔄 Postpone", $"postpone_{followUpId}")
            }
        });
    }

    public static InlineKeyboardMarkup GetLeadSourceKeyboard()
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🌐 Website", "source_website"),
                InlineKeyboardButton.WithCallbackData("📞 Cold Call", "source_coldcall")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("👥 Referral", "source_referral"),
                InlineKeyboardButton.WithCallbackData("📱 Social Media", "source_social")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📧 Email Campaign", "source_email"),
                InlineKeyboardButton.WithCallbackData("🏢 Walk-in", "source_walkin")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📰 Advertisement", "source_ad"),
                InlineKeyboardButton.WithCallbackData("🤝 Event/Fair", "source_event")
            }
        });
    }

    public static InlineKeyboardMarkup GetLifeInsuranceTypeKeyboard()
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("💼 Term Life Insurance", "life_term"),
                InlineKeyboardButton.WithCallbackData("🏦 Whole Life Insurance", "life_whole")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📈 Universal Life", "life_universal"),
                InlineKeyboardButton.WithCallbackData("💰 Variable Life", "life_variable")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("� Indexed Universal Life", "life_indexed"),
                InlineKeyboardButton.WithCallbackData("📋 Final Expense", "life_final")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("� Group Life", "life_group"),
                InlineKeyboardButton.WithCallbackData("💎 Other Life Products", "life_other")
            }
        });
    }

    // Keep for backward compatibility but redirect to life insurance
    public static InlineKeyboardMarkup GetInsuranceTypeKeyboard()
    {
        return GetLifeInsuranceTypeKeyboard();
    }

    public static InlineKeyboardMarkup GetAppointmentTypeKeyboard()
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📋 Initial Consultation", "appt_consultation"),
                InlineKeyboardButton.WithCallbackData("💰 Quote Review", "appt_quote")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📝 Policy Review", "appt_review"),
                InlineKeyboardButton.WithCallbackData("📄 Document Signing", "appt_signing")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🔄 Follow-up Meeting", "appt_followup"),
                InlineKeyboardButton.WithCallbackData("📞 Phone Call", "appt_call")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("💻 Virtual Meeting", "appt_virtual"),
                InlineKeyboardButton.WithCallbackData("🏢 Office Visit", "appt_office")
            }
        });
    }

    public static InlineKeyboardMarkup GetTimeSlotKeyboard()
    {
        var today = DateTime.Today;
        var buttons = new List<InlineKeyboardButton[]>();

        // Morning slots
        buttons.Add(new[]
        {
            InlineKeyboardButton.WithCallbackData("🌅 9:00 AM", "time_09:00"),
            InlineKeyboardButton.WithCallbackData("🌅 10:00 AM", "time_10:00"),
            InlineKeyboardButton.WithCallbackData("🌅 11:00 AM", "time_11:00")
        });

        // Afternoon slots
        buttons.Add(new[]
        {
            InlineKeyboardButton.WithCallbackData("☀️ 1:00 PM", "time_13:00"),
            InlineKeyboardButton.WithCallbackData("☀️ 2:00 PM", "time_14:00"),
            InlineKeyboardButton.WithCallbackData("☀️ 3:00 PM", "time_15:00")
        });

        // Evening slots
        buttons.Add(new[]
        {
            InlineKeyboardButton.WithCallbackData("🌆 4:00 PM", "time_16:00"),
            InlineKeyboardButton.WithCallbackData("🌆 5:00 PM", "time_17:00"),
            InlineKeyboardButton.WithCallbackData("🌆 6:00 PM", "time_18:00")
        });

        // Custom time
        buttons.Add(new[]
        {
            InlineKeyboardButton.WithCallbackData("⚙️ Custom Time", "time_custom")
        });

        return new InlineKeyboardMarkup(buttons);
    }

    public static InlineKeyboardMarkup GetDatePickerKeyboard()
    {
        var today = DateTime.Today;
        var buttons = new List<InlineKeyboardButton[]>();

        // This week
        buttons.Add(new[]
        {
            InlineKeyboardButton.WithCallbackData($"📅 Today ({today:MMM dd})", $"date_{today:yyyy-MM-dd}"),
            InlineKeyboardButton.WithCallbackData($"📅 Tomorrow ({today.AddDays(1):MMM dd})", $"date_{today.AddDays(1):yyyy-MM-dd}")
        });

        // Next few days
        for (int i = 2; i <= 6; i++)
        {
            var date = today.AddDays(i);
            if (i == 2)
            {
                buttons.Add(new[]
                {
                    InlineKeyboardButton.WithCallbackData($"📅 {date:ddd, MMM dd}", $"date_{date:yyyy-MM-dd}"),
                    InlineKeyboardButton.WithCallbackData($"📅 {date.AddDays(1):ddd, MMM dd}", $"date_{date.AddDays(1):yyyy-MM-dd}")
                });
                i++; // Skip the next iteration since we added two dates
            }
        }

        // Custom date
        buttons.Add(new[]
        {
            InlineKeyboardButton.WithCallbackData("📅 Next Week", "date_nextweek"),
            InlineKeyboardButton.WithCallbackData("⚙️ Custom Date", "date_custom")
        });

        return new InlineKeyboardMarkup(buttons);
    }

    public static InlineKeyboardMarkup GetNavigationKeyboard(bool hasBack = false, bool hasCancel = true)
    {
        var buttons = new List<InlineKeyboardButton>();

        if (hasBack)
            buttons.Add(InlineKeyboardButton.WithCallbackData("⬅️ Back", "nav_back"));

        buttons.Add(InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_menu"));

        if (hasCancel)
            buttons.Add(InlineKeyboardButton.WithCallbackData("❌ Cancel", "nav_cancel"));

        return new InlineKeyboardMarkup(new[] { buttons.ToArray() });
    }

    public static InlineKeyboardMarkup GetPolicyManagementKeyboard()
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📋 View All Policies", "policy_viewall"),
                InlineKeyboardButton.WithCallbackData("🔍 Search Policies", "policy_search")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_menu")
            }
        });
    }

    public static InlineKeyboardMarkup GetClaimManagementKeyboard()
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📋 View All Claims", "claim_viewall"),
                InlineKeyboardButton.WithCallbackData("🔍 Search Claims", "claim_search")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("� Check Status", "claim_status"),
                InlineKeyboardButton.WithCallbackData("� File New Claim", "claim_file")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("⚠️ Pending Claims", "claim_pending"),
                InlineKeyboardButton.WithCallbackData("📊 Claim Reports", "claim_reports")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🏠 Main Menu", "nav_menu")
            }
        });
    }

    public static InlineKeyboardMarkup GetClaimStatusKeyboard()
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📝 Submitted", "status_submitted"),
                InlineKeyboardButton.WithCallbackData("🔍 Under Review", "status_review")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("✅ Approved", "status_approved"),
                InlineKeyboardButton.WithCallbackData("❌ Denied", "status_denied")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("💰 Paid", "status_paid"),
                InlineKeyboardButton.WithCallbackData("⏳ Pending Info", "status_pending")
            }
        });
    }

    public static InlineKeyboardMarkup GetPolicyTypeKeyboard()
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("⚡ Term Life", "ptype_term"),
                InlineKeyboardButton.WithCallbackData("🏛️ Whole Life", "ptype_whole")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🌐 Universal Life", "ptype_universal"),
                InlineKeyboardButton.WithCallbackData("📈 Variable Life", "ptype_variable")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("📊 Indexed Universal", "ptype_indexed"),
                InlineKeyboardButton.WithCallbackData("👥 Group Life", "ptype_group")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("� Child Life", "ptype_child"),
                InlineKeyboardButton.WithCallbackData("⚰️ Final Expense", "ptype_final")
            }
        });
    }

    public static InlineKeyboardMarkup GetClaimTypeKeyboard()
    {
        return new InlineKeyboardMarkup(new[]
        {
            new[]
            {
                InlineKeyboardButton.WithCallbackData("� Death Benefit", "ctype_death"),
                InlineKeyboardButton.WithCallbackData("⚡ Accidental Death", "ctype_accidental")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🏥 Terminal Illness", "ctype_terminal"),
                InlineKeyboardButton.WithCallbackData("♿ Disability Waiver", "ctype_disability")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("💰 Cash Value Loan", "ctype_loan"),
                InlineKeyboardButton.WithCallbackData("📄 Policy Surrender", "ctype_surrender")
            },
            new[]
            {
                InlineKeyboardButton.WithCallbackData("🔄 Beneficiary Change", "ctype_beneficiary"),
                InlineKeyboardButton.WithCallbackData("💼 Other Request", "ctype_other")
            }
        });
    }
}