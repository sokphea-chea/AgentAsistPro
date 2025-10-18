using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using InsuranceAgentBot.Models;

namespace InsuranceAgentBot.Services;

public class KnowledgeBaseService
{
    private readonly List<KnowledgeBaseItem> _knowledgeBase;

    public KnowledgeBaseService()
    {
        if (File.Exists("knowledgebase.json"))
        {
            var json = File.ReadAllText("knowledgebase.json");
            _knowledgeBase = JsonSerializer.Deserialize<List<KnowledgeBaseItem>>(json) ?? new List<KnowledgeBaseItem>();
        }
        else
        {
            _knowledgeBase = new List<KnowledgeBaseItem>();
        }
    }

    public string? Search(string query)
    {
        var item = _knowledgeBase.FirstOrDefault(x => x.Question.ToLower().Contains(query.ToLower()));
        return item?.Answer;
    }
}
