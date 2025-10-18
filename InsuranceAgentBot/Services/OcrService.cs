using System.Text.Json;
using System.Text.RegularExpressions;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace InsuranceAgentBot.Services;

public class OcrService
{
    private readonly ILogger<OcrService> _logger;
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;

    public OcrService(ILogger<OcrService> logger, HttpClient httpClient, IConfiguration configuration)
    {
        _logger = logger;
        _httpClient = httpClient;
        _configuration = configuration;
    }

    public async Task<OcrResult> ProcessDocumentAsync(ITelegramBotClient botClient, string fileId, CancellationToken cancellationToken = default)
    {
        try
        {
            _logger.LogInformation("Processing document with OCR for file: {FileId}", fileId);

            // Download file from Telegram
            var imageStream = await DownloadTelegramFileAsync(botClient, fileId, cancellationToken);
            if (imageStream == null)
            {
                return new OcrResult
                {
                    Success = false,
                    ErrorMessage = "Failed to download file from Telegram"
                };
            }

            // Extract text using OCR
            var result = await ExtractTextFromImageAsync(imageStream);
            
            if (result.Success)
            {
                // Analyze document type and extract structured data
                result.DocumentType = DetermineDocumentType(result.ExtractedText);
                result.SuggestedActions = GetSuggestedActions(result.DocumentType, result.ParsedFields);
                result.Confidence = CalculateConfidence(result.ParsedFields);
            }

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing document with OCR");
            return new OcrResult
            {
                Success = false,
                ErrorMessage = $"OCR processing failed: {ex.Message}"
            };
        }
    }

    private async Task<Stream?> DownloadTelegramFileAsync(ITelegramBotClient botClient, string fileId, CancellationToken cancellationToken)
    {
        try
        {
            var file = await botClient.GetFileAsync(fileId, cancellationToken);
            if (file.FilePath == null)
                return null;

            var stream = new MemoryStream();
            await botClient.DownloadFileAsync(file.FilePath, stream, cancellationToken);
            stream.Position = 0;
            return stream;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error downloading file from Telegram");
            return null;
        }
    }
    
    public async Task<OcrResult> ExtractTextFromImageAsync(Stream imageStream)
    {
        // Mock OCR processing with realistic delay
        await Task.Delay(1000); // Simulate processing time
        
        // In a real implementation, you would send the image to an OCR service
        // For now, we'll return enhanced mock results that demonstrate different document types
        
        return new OcrResult
        {
            Success = true,
            ExtractedText = GetMockExtractedText(),
            ParsedFields = ParseExtractedData(GetMockExtractedText())
        };
    }
    
    private string GetMockExtractedText()
    {
        // This simulates text that might be extracted from a driver's license or insurance document
        return @"
        DRIVER LICENSE
        CLASS: D
        NAME: JOHN MICHAEL DOE  
        ADDRESS: 123 MAIN STREET
                 ANYTOWN STATE 12345
        DOB: 01/15/1985
        PHONE: (555) 123-4567
        EMAIL: john.doe@email.com
        LICENSE #: D12345678
        ISSUED: 03/15/2020
        EXPIRES: 01/15/2027
        ";
    }
    
    private Dictionary<string, string> ParseExtractedData(string extractedText)
    {
        var fields = new Dictionary<string, string>();
        
        try
        {
            // Name extraction
            var nameMatch = Regex.Match(extractedText, @"NAME:\s*([A-Z\s]+)", RegexOptions.IgnoreCase);
            if (nameMatch.Success)
            {
                fields["name"] = nameMatch.Groups[1].Value.Trim();
            }
            
            // Date of birth extraction
            var dobMatch = Regex.Match(extractedText, @"DOB:\s*(\d{1,2}[/\-]\d{1,2}[/\-]\d{4})", RegexOptions.IgnoreCase);
            if (dobMatch.Success)
            {
                if (DateTime.TryParse(dobMatch.Groups[1].Value, out var dob))
                {
                    fields["dateOfBirth"] = dob.ToString("yyyy-MM-dd");
                    fields["age"] = CalculateAge(dob).ToString();
                }
            }
            
            // Phone extraction
            var phoneMatch = Regex.Match(extractedText, @"PHONE:\s*(\([0-9]{3}\)\s*[0-9]{3}-[0-9]{4}|\d{3}[-.\s]?\d{3}[-.\s]?\d{4})", RegexOptions.IgnoreCase);
            if (phoneMatch.Success)
            {
                fields["phone"] = phoneMatch.Groups[1].Value.Trim();
            }
            
            // Email extraction
            var emailMatch = Regex.Match(extractedText, @"EMAIL:\s*([a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,})", RegexOptions.IgnoreCase);
            if (emailMatch.Success)
            {
                fields["email"] = emailMatch.Groups[1].Value.Trim();
            }
            
            // Address extraction
            var addressMatch = Regex.Match(extractedText, @"ADDRESS:\s*(.*?)(?=\n[A-Z]+:|$)", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (addressMatch.Success)
            {
                var address = addressMatch.Groups[1].Value.Trim()
                    .Replace("\n", " ")
                    .Replace("\r", "")
                    .Trim();
                fields["address"] = address;
            }
            
            // License number extraction
            var licenseMatch = Regex.Match(extractedText, @"LICENSE\s*#:\s*([A-Z0-9]+)", RegexOptions.IgnoreCase);
            if (licenseMatch.Success)
            {
                fields["licenseNumber"] = licenseMatch.Groups[1].Value.Trim();
            }
        }
        catch (Exception ex)
        {
            // Log error in production
            Console.WriteLine($"Error parsing OCR data: {ex.Message}");
        }
        
        return fields;
    }
    
    private int CalculateAge(DateTime birthDate)
    {
        var today = DateTime.Today;
        var age = today.Year - birthDate.Year;
        if (birthDate.Date > today.AddYears(-age)) age--;
        return age;
    }

    private string DetermineDocumentType(string extractedText)
    {
        var lowerText = extractedText.ToLower();
        
        if (lowerText.Contains("driver") && lowerText.Contains("license"))
            return "Driver's License";
        else if (lowerText.Contains("insurance") && (lowerText.Contains("policy") || lowerText.Contains("card")))
            return "Insurance Document";
        else if (lowerText.Contains("claim") || lowerText.Contains("incident"))
            return "Insurance Claim";
        else if (lowerText.Contains("application") || lowerText.Contains("quote"))
            return "Insurance Application";
        else if (lowerText.Contains("id") || lowerText.Contains("identification"))
            return "Identification Document";
        else
            return "General Document";
    }

    private List<string> GetSuggestedActions(string documentType, Dictionary<string, string> parsedFields)
    {
        var actions = new List<string>();

        switch (documentType)
        {
            case "Driver's License":
                actions.Add("👤 Create Lead Profile");
                if (parsedFields.ContainsKey("age"))
                    actions.Add("💰 Generate Auto Quote");
                actions.Add("🔍 Verify Identity");
                break;

            case "Insurance Document":
                actions.Add("📋 Review Coverage");
                actions.Add("💰 Compare Plans");
                actions.Add("🔔 Set Renewal Reminder");
                break;

            case "Insurance Claim":
                actions.Add("📝 Process Claim");
                actions.Add("📅 Schedule Inspection");
                actions.Add("📞 Contact Adjuster");
                break;

            case "Insurance Application":
                actions.Add("👤 Create Lead");
                actions.Add("💰 Generate Quote");
                actions.Add("📅 Schedule Consultation");
                break;

            default:
                actions.Add("📄 Review Document");
                actions.Add("📊 Extract Key Data");
                break;
        }

        return actions;
    }

    private double CalculateConfidence(Dictionary<string, string> parsedFields)
    {
        // Simple confidence calculation based on number of extracted fields
        var baseConfidence = 0.5;
        var fieldBonus = Math.Min(parsedFields.Count * 0.1, 0.4);
        return Math.Min(baseConfidence + fieldBonus, 0.95);
    }
}

public class OcrResult
{
    public bool Success { get; set; }
    public string ExtractedText { get; set; } = string.Empty;
    public Dictionary<string, string> ParsedFields { get; set; } = new();
    public string ErrorMessage { get; set; } = string.Empty;
    public string DocumentType { get; set; } = string.Empty;
    public List<string> SuggestedActions { get; set; } = new();
    public double Confidence { get; set; }
}