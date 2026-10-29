using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MeedScraper.Services;

namespace MeedScraper;

public class PaginationDiagnostic
{
    public static async Task RunAsync()
    {
        var config = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json")
            .Build();

        using var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        var clientLogger = loggerFactory.CreateLogger<ChromeAutomationClient>();
        var engineLogger = loggerFactory.CreateLogger<MeedScraperEngine>();

        await using var client = new ChromeAutomationClient(clientLogger);
        var execPath = config["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(true, execPath);

        var tab = await client.GetOrCreateMainTabAsync();

        var engine = new MeedScraperEngine(config, null!, loggerFactory, engineLogger);
        await engine.PerformLoginAsync(tab);

        var baseSearchUrl = config["MeedSettings:SearchUrl"]!;
        var testPages = new[] { 98, 99, 100, 101, 102 };

        Console.WriteLine("\n================================================================================");
        Console.WriteLine(" 🔎 DEEP PAGINATION DIAGNOSTIC (PAGES 98 TO 102)");
        Console.WriteLine("================================================================================");

        foreach (var pageNum in testPages)
        {
            var searchUrl = baseSearchUrl.Contains("pageSize=")
                ? System.Text.RegularExpressions.Regex.Replace(baseSearchUrl, @"pageSize=\d+", "pageSize=100")
                : $"{baseSearchUrl}&pageSize=100";
            searchUrl = $"{searchUrl}&pageNumber={pageNum}";

            Console.WriteLine($"\n--------------------------------------------------------------------------------");
            Console.WriteLine($" 📄 Testing Page {pageNum}: {searchUrl}");
            Console.WriteLine($"--------------------------------------------------------------------------------");

            await tab.NavigateAsync(searchUrl, 8000);
            await Task.Delay(4000);

            var pageInfo = await tab.EvaluateAsync<string>(@"(() => {
                const title = document.title;
                const currentUrl = window.location.href;
                const rows = Array.from(document.querySelectorAll('table tbody tr a[href*=""/Projects/Overview/""]'));
                const rowCount = rows.length;
                
                const sampleProjects = rows.slice(0, 3).map(r => {
                    const id = r.href.split('/').pop();
                    const text = (r.innerText || '').trim();
                    return `#${id}: ${text}`;
                }).join(' | ');

                const paginationEl = document.querySelector('ul.pagination, .pagination, .total-count, .search-count');
                const paginationText = paginationEl ? paginationEl.innerText.replace(/\s+/g, ' ').trim() : 'None';
                
                const bodySnippet = (document.body.innerText || '').replace(/\s+/g, ' ').substring(0, 350);

                return JSON.stringify({
                    url: currentUrl,
                    rowCount: rowCount,
                    sampleProjects: sampleProjects || 'None',
                    paginationText: paginationText,
                    bodySnippet: bodySnippet
                });
            })()");

            Console.WriteLine($"   Output: {pageInfo}");
        }

        Console.WriteLine("\n================================================================================");
        Console.WriteLine(" 🏁 DIAGNOSTIC COMPLETE");
        Console.WriteLine("================================================================================");

        await tab.DisposeAsync();
    }
}
