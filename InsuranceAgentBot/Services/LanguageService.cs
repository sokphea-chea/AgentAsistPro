using System;
using System.Collections.Generic;

namespace InsuranceAgentBot.Services;

public static class LanguageService
{
    public enum SupportedLanguage
    {
        English,
        Khmer,
        Myanmar,
        Laos
    }

    public static Dictionary<SupportedLanguage, string> LanguageNames = new()
    {
        { SupportedLanguage.English, "English" },
        { SupportedLanguage.Khmer, "ខ្មែរ (Khmer)" },
        { SupportedLanguage.Myanmar, "မြန်မာ (Myanmar)" },
        { SupportedLanguage.Laos, "ລາວ (Laos)" }
    };

    public static Dictionary<SupportedLanguage, string> LanguageCodes = new()
    {
        { SupportedLanguage.English, "en" },
        { SupportedLanguage.Khmer, "km" },
        { SupportedLanguage.Myanmar, "my" },
        { SupportedLanguage.Laos, "lo" }
    };

    public static SupportedLanguage GetLanguageFromString(string language)
    {
        return language?.ToLower() switch
        {
            "english" or "en" => SupportedLanguage.English,
            "khmer" or "km" or "ខ្មែរ" => SupportedLanguage.Khmer,
            "myanmar" or "my" or "မြန်မာ" => SupportedLanguage.Myanmar,
            "laos" or "lao" or "lo" or "ລາວ" => SupportedLanguage.Laos,
            _ => SupportedLanguage.English
        };
    }

    public static string GetLanguageCode(SupportedLanguage language)
    {
        return LanguageCodes.TryGetValue(language, out var code) ? code : "en";
    }

    public static string GetLanguageName(SupportedLanguage language)
    {
        return LanguageNames.TryGetValue(language, out var name) ? name : "English";
    }

    public static SupportedLanguage GetLanguageFromCode(string code)
    {
        return code?.ToLower() switch
        {
            "en" => SupportedLanguage.English,
            "km" => SupportedLanguage.Khmer,
            "my" => SupportedLanguage.Myanmar,
            "lo" => SupportedLanguage.Laos,
            _ => SupportedLanguage.English
        };
    }

    public static LocalizedContent GetLocalizedContent(SupportedLanguage language)
    {
        var content = new Dictionary<string, string>();
        
        // Add translations based on language
        switch (language)
        {
            case SupportedLanguage.English:
                content["lead_management"] = "Lead Management";
                content["search_client"] = "Search Client";
                content["generate_quote"] = "Generate Quote";
                content["manage_policies"] = "Manage Policies";
                content["process_claims"] = "Process Claims";
                content["schedule_appointment"] = "Schedule Appointment";
                content["follow_ups"] = "Follow-ups";
                content["performance"] = "Performance";
                content["knowledge_base"] = "Knowledge Base";
                content["upload_document"] = "Upload Document";
                content["crm_status"] = "CRM Status";
                content["help_support"] = "Help & Support";
                break;
                
            case SupportedLanguage.Khmer:
                content["lead_management"] = "គ្រប់គ្រងការដឹកនាំ";
                content["search_client"] = "ស្វែងរកអតិថិជន";
                content["generate_quote"] = "បង្កើតសម្រង់";
                content["manage_policies"] = "គ្រប់គ្រងគោលការណ៍";
                content["process_claims"] = "ដំណើរការទាមទារ";
                content["schedule_appointment"] = "កាលវិភាគការណាត់ជួប";
                content["follow_ups"] = "ការតាមដាន";
                content["performance"] = "ការអនុវត្ត";
                content["knowledge_base"] = "មូលដ្ឋានចំណេះដឹង";
                content["upload_document"] = "ផ្ទុកឯកសារ";
                content["crm_status"] = "ស្ថានភាព CRM";
                content["help_support"] = "ជំនួយ និងការគាំទ្រ";
                break;
                
            case SupportedLanguage.Myanmar:
                content["lead_management"] = "လမ်းညွှန်မှုစီမံခန့်ခွဲခြင်း";
                content["search_client"] = "ဖောက်သည်ရှာဖွေခြင်း";
                content["generate_quote"] = "ကိုးကားချက်ဖန်တီးခြင်း";
                content["manage_policies"] = "မူဝါဒများစီမံခန့်ခွဲခြင်း";
                content["process_claims"] = "တောင်းဆိုမှုများလုပ်ဆောင်ခြင်း";
                content["schedule_appointment"] = "ရက်ချိန်းစီစဉ်ခြင်း";
                content["follow_ups"] = "နောက်ဆက်တွဲများ";
                content["performance"] = "စွမ်းဆောင်ရည်";
                content["knowledge_base"] = "ဗဟုသုတအခြေခံ";
                content["upload_document"] = "စာရွက်စာတမ်းတင်ခြင်း";
                content["crm_status"] = "CRM အခြေအနေ";
                content["help_support"] = "အကူအညီနှင့်ပံ့ပိုးမှု";
                break;
                
            case SupportedLanguage.Laos:
                content["lead_management"] = "ການຈັດການການນຳພາ";
                content["search_client"] = "ຄົ້ນຫາລູກຄ້າ";
                content["generate_quote"] = "ສ້າງໃບສະເໜີລາຄາ";
                content["manage_policies"] = "ຈັດການນະໂຍບາຍ";
                content["process_claims"] = "ປະມວນຜົນການຮ້ອງຂໍ";
                content["schedule_appointment"] = "ນັດໝາຍ";
                content["follow_ups"] = "ຕິດຕາມ";
                content["performance"] = "ການປະຕິບັດງານ";
                content["knowledge_base"] = "ຖານຄວາມຮູ້";
                content["upload_document"] = "ອັບໂຫຼດເອກະສານ";
                content["crm_status"] = "ສະຖານະ CRM";
                content["help_support"] = "ການຊ່ວຍເຫຼືອ ແລະ ການສະໜັບສະໜູນ";
                break;
        }
        
        return new LocalizedContent(content);
    }
}

public class LocalizedContent
{
    private readonly Dictionary<string, string> _languageContent;

    public LocalizedContent(Dictionary<string, string> languageContent)
    {
        _languageContent = languageContent;
    }

    public string Get(string key)
    {
        if (_languageContent.TryGetValue(key, out var text))
        {
            return text;
        }
        
        return $"[{key}]"; // Return key if no translation found
    }

    // Properties for menu items
    public string LeadManagement => Get("lead_management");
    public string SearchClient => Get("search_client");
    public string GenerateQuote => Get("generate_quote");
    public string ManagePolicies => Get("manage_policies");
    public string ProcessClaims => Get("process_claims");
    public string ScheduleAppointment => Get("schedule_appointment");
    public string Followups => Get("follow_ups");
    public string Performance => Get("performance");
    public string KnowledgeBase => Get("knowledge_base");
    public string UploadDocument => Get("upload_document");
    public string CRMStatus => Get("crm_status");
    public string HelpSupport => Get("help_support");
}