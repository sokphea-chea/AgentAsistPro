using System.IO;
using InsuranceAgentBot.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace InsuranceAgentBot.Services;

public class DocumentService
{
    public byte[] GeneratePolicyDocument(Client client, Policy policy)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(2, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(12));

                page.Header()
                    .Text("Insurance Policy")
                    .SemiBold().FontSize(20).FontColor(Colors.Blue.Medium);

                page.Content()
                    .Column(x =>
                    {
                        x.Spacing(20);

                        x.Item().Text($"Client Name: {client.Name}");
                        x.Item().Text($"Policy Number: {policy.PolicyNumber}");
                        x.Item().Text($"Renewal Date: {policy.RenewalDate:yyyy-MM-dd}");
                    });

                page.Footer()
                    .AlignCenter()
                    .Text(x =>
                    {
                        x.Span("Page ");
                        x.CurrentPageNumber();
                    });
            });
        }).GeneratePdf();
    }
}
