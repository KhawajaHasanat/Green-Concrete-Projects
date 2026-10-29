using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Dapper;
using MeedScraper.Services;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MeedScraper;

public class LivePortalAuditor
{
    public static async Task RunAsync()
    {
        var config = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json")
            .Build();

        using var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        var clientLogger = loggerFactory.CreateLogger<ChromeAutomationClient>();

        Console.WriteLine("================================================================================");
        Console.WriteLine(" 🌐 LIVE MEED PORTAL PROJECT AUDIT");
        Console.WriteLine("================================================================================");

        await using var client = new ChromeAutomationClient(clientLogger);
        var execPath = config["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(true, execPath);

        var tab = await client.GetOrCreateMainTabAsync();

        try
        {
            var email = config["MeedSettings:Email"] ?? "baics@greenconcrete.sa";
            var password = config["MeedSettings:Password"] ?? "Jor@2002";

            Console.WriteLine("[1/3] Logging into MEED Portal...");
            await tab.NavigateAsync("https://premium.meedprojects.com", 6000);

            for (int i = 0; i < 15; i++)
            {
                var isDone = await tab.EvaluateAsync<bool>(@"(() => {
                    const text = (document.body.innerText || '').toLowerCase();
                    return text.includes('logout') || text.includes('greenconcrete') || text.includes('my account');
                })()");

                if (isDone)
                {
                    Console.WriteLine("✅ Logged in successfully.");
                    break;
                }

                var hasForm = await tab.EvaluateAsync<bool>($@"(() => {{
                    const user = document.querySelector('#loginDetails_UserName');
                    const pass = document.querySelector('#loginDetails_Password');
                    const btn = document.querySelector('#loginSubmit');
                    if (user && pass && btn) {{
                        user.value = '{email}';
                        user.dispatchEvent(new Event('input', {{ bubbles: true }}));
                        pass.value = '{password}';
                        pass.dispatchEvent(new Event('input', {{ bubbles: true }}));
                        btn.click();
                        return true;
                    }}
                    return false;
                }})()");

                if (hasForm)
                {
                    Console.WriteLine("Entered credentials. Waiting for authentication redirect...");
                    await Task.Delay(5000);
                }
                else
                {
                    await Task.Delay(1000);
                }
            }

            var baseSearchUrl = config["MeedSettings:SearchUrl"]!;

            var regions = new Dictionary<string, string>
            {
                ["4000001"] = "Saudi Arabia",
                ["4000002"] = "UAE",
                ["4000003"] = "Qatar",
                ["4000005"] = "Kuwait",
                ["4000006"] = "Oman",
                ["4000007"] = "Bahrain",
                ["4000008"] = "Egypt / North Africa",
                ["4002409"] = "Levant / Other MENA"
            };

            Console.WriteLine("\n[2/3] Querying Live Project Counts on MEED Portal for Each Region:\n");
            var regionalResults = new Dictionary<string, (int Projects, int Pages, string Text)>();

            foreach (var (locId, locName) in regions)
            {
                var locSearchUrl = Regex.Replace(baseSearchUrl, @"Location=[^&]+", $"Location={locId}");
                if (!locSearchUrl.Contains("pageSize=")) locSearchUrl += "&pageSize=100";
                
                await tab.NavigateAsync(locSearchUrl, 6000);
                var (count, pages, rawText) = await ExtractCountAsync(tab);
                regionalResults[locName] = (count, pages, rawText);
                Console.WriteLine($"   📍 {locName,-22} : {count,6:N0} projects | {pages,3} pages | ({rawText})");
            }

            // Also check Combined Search
            Console.WriteLine("\n[3/3] Querying Combined Target Search (All Target Regions Combined)...");
            var combinedUrl = baseSearchUrl.Contains("pageSize=") ? baseSearchUrl : $"{baseSearchUrl}&pageSize=100";
            await tab.NavigateAsync(combinedUrl, 7000);

            var (combCount, combPages, combText) = await ExtractCountAsync(tab);
            Console.WriteLine($"   🌍 Combined All Regions : {combCount,6:N0} projects | {combPages,3} pages | ({combText})");

            var sumIndividual = regionalResults.Values.Sum(r => r.Projects);

            var connStr = config.GetConnectionString("MeedRunnerDb")
                ?? "Server=(localdb)\\MSSQLLocalDB;Database=MeedRunner;Trusted_Connection=True;TrustServerCertificate=True;";
            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            var totalDiscovered = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Meed_Projects;");
            var totalDone = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Meed_Projects WHERE ScrapeStatus = 'Done';");
            var totalFailed = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Meed_Projects WHERE ScrapeStatus <> 'Done';");

            Console.WriteLine("\n================================================================================");
            Console.WriteLine(" 📊 LIVE MEED AUDIT SUMMARY & DATABASE GAP ANALYSIS");
            Console.WriteLine("================================================================================");
            Console.WriteLine($"   • Total Live Projects Listed on MEED (Combined Query) : {combCount:N0}");
            Console.WriteLine($"   • Total Live Projects Listed on MEED (Sum of Regions) : {sumIndividual:N0}");
            Console.WriteLine($"   • Total Discovered & Saved in our Database (Local)     : {totalDiscovered:N0}");
            Console.WriteLine($"   • Total Successfully Completed in Database ('Done')   : {totalDone:N0}");
            Console.WriteLine($"   • Failed Rows Pending Retry                           : {totalFailed:N0}");
            
            var effectiveLive = combCount > 0 ? combCount : sumIndividual;
            var gap = effectiveLive - totalDone;
            Console.WriteLine($"   • Current Gap to Scrape                               : {(gap > 0 ? gap.ToString("N0") : "0 (100% Complete)")}");
            Console.WriteLine("================================================================================\n");
        }
        finally
        {
            await tab.DisposeAsync();
        }
    }

    private static async Task<(int count, int pages, string text)> ExtractCountAsync(ChromeTab tab)
    {
        for (int retry = 0; retry < 12; retry++)
        {
            var json = await tab.EvaluateAsync<string>(@"(() => {
                const body = document.body.innerText || '';

                // Look for summary text like 'Showing 1 to 100 of 4,654 records' or 'Showing 1 to 100 of 5,346 results'
                let match = body.match(/showing\s+\d+\s+to\s+\d+\s+of\s+([0-9,]+)\s+(records|results|projects)/i) ||
                            body.match(/of\s+([0-9,]+)\s+(records|results|projects)/i) ||
                            body.match(/([0-9,]+)\s+projects\s+found/i) ||
                            body.match(/total\s+results:\s*([0-9,]+)/i);

                const rows = document.querySelectorAll('table tbody tr a[href*=""/Projects/Overview/""]').length;

                if (!match && rows === 0) return null;

                let rawNumStr = match ? match[1] : '';
                let rawMatchText = match ? match[0] : '';

                // Find last pagination number
                const pageLinks = Array.from(document.querySelectorAll('ul.pagination li, .pagination a, .page-link, .page-item'))
                    .map(e => (e.innerText || '').trim())
                    .filter(t => /^\d+$/.test(t))
                    .map(t => parseInt(t));
                const maxPage = pageLinks.length > 0 ? Math.max(...pageLinks) : 1;

                return JSON.stringify({
                    numStr: rawNumStr,
                    matchText: rawMatchText,
                    maxPage: maxPage,
                    rowCount: rows
                });
            })()");

            if (!string.IsNullOrEmpty(json))
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var numStr = root.GetProperty("numStr").GetString() ?? "";
                var matchText = root.GetProperty("matchText").GetString() ?? "";
                var maxPage = root.GetProperty("maxPage").GetInt32();
                var rowCount = root.GetProperty("rowCount").GetInt32();

                int totalCount = 0;
                if (!string.IsNullOrEmpty(numStr) && int.TryParse(numStr.Replace(",", ""), out var parsed))
                {
                    totalCount = parsed;
                }
                else if (maxPage > 1)
                {
                    totalCount = maxPage * 100;
                }
                else
                {
                    totalCount = rowCount;
                }

                var totalPages = totalCount > 0 ? (int)Math.Ceiling(totalCount / 100.0) : maxPage;
                return (totalCount, totalPages, string.IsNullOrEmpty(matchText) ? $"Found {rowCount} rows on page" : matchText);
            }

            await Task.Delay(1000);
        }

        return (0, 0, "No rows found");
    }
}
