using System.Text.Json;
using System.Text.RegularExpressions;
using InsuranceAgentBot.Models;
using Microsoft.Extensions.Logging;

namespace InsuranceAgentBot.Services;

public class EnhancedKnowledgeBaseService
{
    private readonly ILogger<EnhancedKnowledgeBaseService> _logger;
    private readonly List<KnowledgeBaseItem> _knowledgeBase;
    private readonly Dictionary<string, List<string>> _synonyms;
    private readonly Dictionary<string, double> _termWeights;

    public EnhancedKnowledgeBaseService(ILogger<EnhancedKnowledgeBaseService> logger)
    {
        _logger = logger;
        _knowledgeBase = LoadKnowledgeBase();
        _synonyms = InitializeSynonyms();
        _termWeights = InitializeTermWeights();
        PreprocessKnowledgeBase();
    }

    private List<KnowledgeBaseItem> LoadKnowledgeBase()
    {
        try
        {
            var jsonPath = Path.Combine(Directory.GetCurrentDirectory(), "knowledgebase.json");
            if (!File.Exists(jsonPath))
            {
                _logger.LogWarning("Knowledge base file not found: {JsonPath}", jsonPath);
                return CreateDefaultKnowledgeBase();
            }

            var json = File.ReadAllText(jsonPath);
            var items = JsonSerializer.Deserialize<KnowledgeBaseItem[]>(json);
            return items?.ToList() ?? CreateDefaultKnowledgeBase();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error loading knowledge base");
            return CreateDefaultKnowledgeBase();
        }
    }

    private List<KnowledgeBaseItem> CreateDefaultKnowledgeBase()
    {
        return new List<KnowledgeBaseItem>
        {
            new()
            {
                Keywords = new[] { "life insurance", "term life", "whole life", "universal life", "permanent insurance" },
                Answer = "Life insurance provides financial protection for your beneficiaries. Types include term (temporary coverage), whole life (permanent with cash value), and universal life (flexible premiums and death benefit).",
                Category = "Life Insurance",
                Tags = new[] { "protection", "beneficiaries", "death benefit", "cash value" }
            },
            new()
            {
                Keywords = new[] { "auto insurance", "car insurance", "vehicle coverage", "collision", "comprehensive" },
                Answer = "Auto insurance protects against vehicle damage and liability. Coverage includes liability (required by law), collision (vehicle damage), comprehensive (theft, weather), and uninsured motorist protection.",
                Category = "Auto Insurance",
                Tags = new[] { "liability", "collision", "comprehensive", "vehicle" }
            },
            new()
            {
                Keywords = new[] { "home insurance", "homeowners", "property insurance", "dwelling coverage" },
                Answer = "Home insurance protects your property and belongings. Coverage includes dwelling (structure), personal property (contents), liability (injuries on property), and additional living expenses during repairs.",
                Category = "Home Insurance",
                Tags = new[] { "property", "dwelling", "personal property", "liability" }
            },
            new()
            {
                Keywords = new[] { "health insurance", "medical coverage", "health plan", "medical insurance" },
                Answer = "Health insurance covers medical expenses including doctor visits, hospital stays, prescriptions, and preventive care. Plans vary by deductible, copay, and network of providers.",
                Category = "Health Insurance",
                Tags = new[] { "medical", "preventive care", "deductible", "copay" }
            },
            new()
            {
                Keywords = new[] { "claim process", "file claim", "claim steps", "insurance claim" },
                Answer = "To file a claim: 1) Report incident immediately, 2) Document damage with photos, 3) Contact your insurance company, 4) Provide required information, 5) Work with adjuster, 6) Receive settlement.",
                Category = "Claims",
                Tags = new[] { "report", "document", "adjuster", "settlement" }
            }
        };
    }

    private Dictionary<string, List<string>> InitializeSynonyms()
    {
        return new Dictionary<string, List<string>>
        {
            ["insurance"] = new() { "coverage", "policy", "protection", "plan" },
            ["claim"] = new() { "filing", "report", "settlement", "compensation" },
            ["premium"] = new() { "payment", "cost", "rate", "price" },
            ["deductible"] = new() { "out-of-pocket", "copay", "self-pay" },
            ["coverage"] = new() { "protection", "benefits", "limits" },
            ["liability"] = new() { "responsibility", "fault", "legal obligation" },
            ["beneficiary"] = new() { "recipient", "heir", "survivor" },
            ["policy"] = new() { "contract", "agreement", "plan" }
        };
    }

    private Dictionary<string, double> InitializeTermWeights()
    {
        return new Dictionary<string, double>
        {
            ["life"] = 1.5,
            ["auto"] = 1.5,
            ["home"] = 1.5,
            ["health"] = 1.5,
            ["insurance"] = 1.2,
            ["claim"] = 1.3,
            ["coverage"] = 1.2,
            ["premium"] = 1.1,
            ["deductible"] = 1.1
        };
    }

    private void PreprocessKnowledgeBase()
    {
        foreach (var item in _knowledgeBase)
        {
            // Create searchable text combining keywords, answer, and tags
            var searchableText = string.Join(" ", 
                item.Keywords.Concat(item.Tags).Concat(new[] { item.Answer }))
                .ToLowerInvariant();
            
            item.SearchableText = searchableText;
            
            // Calculate importance score based on content
            item.ImportanceScore = CalculateImportanceScore(item);
        }
    }

    private double CalculateImportanceScore(KnowledgeBaseItem item)
    {
        var score = 1.0;
        
        // Boost score for items with more keywords
        score += item.Keywords.Length * 0.1;
        
        // Boost score for items with important terms
        foreach (var keyword in item.Keywords)
        {
            foreach (var word in keyword.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (_termWeights.TryGetValue(word.ToLowerInvariant(), out var weight))
                {
                    score *= weight;
                }
            }
        }
        
        return score;
    }

    public SearchResult Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new SearchResult { Success = false, Message = "Please provide a search query." };
        }

        var results = PerformSemanticSearch(query);
        
        if (!results.Any())
        {
            return new SearchResult 
            { 
                Success = false, 
                Message = $"No information found for '{query}'. Try rephrasing your question or asking about life insurance, auto insurance, home insurance, health insurance, or claims." 
            };
        }

        var bestMatch = results.First();
        var confidence = bestMatch.Score > 0.7 ? "High" : bestMatch.Score > 0.4 ? "Medium" : "Low";
        
        var response = $"**{bestMatch.Item.Category}**\n\n{bestMatch.Item.Answer}";
        
        if (results.Count > 1 && results[1].Score > 0.3)
        {
            response += $"\n\n*Related topics:* {string.Join(", ", results.Skip(1).Take(2).Select(r => r.Item.Category))}";
        }

        return new SearchResult 
        { 
            Success = true, 
            Answer = response,
            Confidence = confidence,
            Results = results.Take(3).ToArray()
        };
    }

    private List<ScoredKnowledgeItem> PerformSemanticSearch(string query)
    {
        var queryTerms = ExtractQueryTerms(query);
        var results = new List<ScoredKnowledgeItem>();

        foreach (var item in _knowledgeBase)
        {
            var score = CalculateSemanticScore(queryTerms, item);
            if (score > 0.1) // Minimum threshold
            {
                results.Add(new ScoredKnowledgeItem 
                { 
                    Item = item, 
                    Score = score * item.ImportanceScore 
                });
            }
        }

        return results.OrderByDescending(r => r.Score).ToList();
    }

    private List<string> ExtractQueryTerms(string query)
    {
        // Clean and normalize query
        var normalized = Regex.Replace(query.ToLowerInvariant(), @"[^\w\s]", " ");
        var words = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        
        var terms = new List<string>();
        terms.AddRange(words);
        
        // Add synonyms
        foreach (var word in words)
        {
            if (_synonyms.TryGetValue(word, out var synonyms))
            {
                terms.AddRange(synonyms);
            }
        }
        
        return terms.Distinct().ToList();
    }

    private double CalculateSemanticScore(List<string> queryTerms, KnowledgeBaseItem item)
    {
        var score = 0.0;
        var totalTerms = queryTerms.Count;
        
        foreach (var term in queryTerms)
        {
            var termScore = 0.0;
            
            // Exact keyword match (highest weight)
            if (item.Keywords.Any(k => k.Contains(term, StringComparison.OrdinalIgnoreCase)))
            {
                termScore += 1.0;
            }
            
            // Tag match (medium weight)
            if (item.Tags.Any(t => t.Contains(term, StringComparison.OrdinalIgnoreCase)))
            {
                termScore += 0.7;
            }
            
            // Answer content match (lower weight)
            if (item.Answer.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                termScore += 0.5;
            }
            
            // Partial match (lowest weight)
            if (item.SearchableText.Contains(term))
            {
                termScore += 0.3;
            }
            
            // Apply term weight if available
            if (_termWeights.TryGetValue(term, out var weight))
            {
                termScore *= weight;
            }
            
            score += termScore;
        }
        
        // Normalize by query length and apply coverage bonus
        var normalizedScore = score / totalTerms;
        var coverage = (double)queryTerms.Count(term => 
            item.SearchableText.Contains(term, StringComparison.OrdinalIgnoreCase)) / totalTerms;
        
        return normalizedScore * (1 + coverage);
    }

    public string[] GetSuggestions(string partialQuery)
    {
        if (string.IsNullOrWhiteSpace(partialQuery) || partialQuery.Length < 2)
        {
            return new[] { "life insurance", "auto insurance", "home insurance", "health insurance", "claims", "premium" };
        }

        var suggestions = new HashSet<string>();
        var query = partialQuery.ToLowerInvariant();

        // Find matching keywords
        foreach (var item in _knowledgeBase)
        {
            foreach (var keyword in item.Keywords)
            {
                if (keyword.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    suggestions.Add(keyword);
                }
            }
            
            // Add category if it matches
            if (item.Category.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                suggestions.Add(item.Category.ToLowerInvariant());
            }
        }

        return suggestions.Take(6).ToArray();
    }

    public KnowledgeBaseStats GetStats()
    {
        return new KnowledgeBaseStats
        {
            TotalItems = _knowledgeBase.Count,
            Categories = _knowledgeBase.Select(i => i.Category).Distinct().ToArray(),
            TotalKeywords = _knowledgeBase.Sum(i => i.Keywords.Length),
            AverageWordsPerAnswer = _knowledgeBase.Average(i => i.Answer.Split(' ').Length)
        };
    }
}

public class SearchResult
{
    public bool Success { get; set; }
    public string Answer { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Confidence { get; set; } = string.Empty;
    public ScoredKnowledgeItem[] Results { get; set; } = Array.Empty<ScoredKnowledgeItem>();
}

public class ScoredKnowledgeItem
{
    public KnowledgeBaseItem Item { get; set; } = new();
    public double Score { get; set; }
}

public class KnowledgeBaseStats
{
    public int TotalItems { get; set; }
    public string[] Categories { get; set; } = Array.Empty<string>();
    public int TotalKeywords { get; set; }
    public double AverageWordsPerAnswer { get; set; }
}