using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Dapper;
using MeedScraper.Services;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MeedScraper;

public class PlatformCountChecker
{
    public static async Task RunAsync()
    {
        var config = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json")
            .Build();

        var connStr = config.GetConnectionString("MeedRunnerDb")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=MeedRunner;Trusted_Connection=True;TrustServerCertificate=True;";

        using var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
        var clientLogger = loggerFactory.CreateLogger<ChromeAutomationClient>();
        var engineLogger = loggerFactory.CreateLogger<MeedScraperEngine>();

        Console.WriteLine("================================================================================");
        Console.WriteLine(" 📊 MEED SCRAPER & DATABASE AUDIT REPORT");
        Console.WriteLine("================================================================================");

        // 1. DATABASE METRICS
        using var conn = new SqlConnection(connStr);
        await conn.OpenAsync();

        var totalProjects = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Meed_Projects;");
        var totalStakeholders = await conn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Meed_Stakeholders;");

        var statusBreakdown = (await conn.QueryAsync<(string Status, int Count)>(@"
            SELECT ISNULL(ScrapeStatus, 'Unknown') AS Status, COUNT(*) AS Count
            FROM Meed_Projects
            GROUP BY ScrapeStatus
            ORDER BY Count DESC;")).ToList();

        var countryBreakdown = (await conn.QueryAsync<(string Country, int Total, int Done, int Failed)>(@"
            SELECT 
                ISNULL(Country, 'Unknown') AS Country, 
                COUNT(*) AS Total,
                SUM(CASE WHEN ScrapeStatus = 'Done' THEN 1 ELSE 0 END) AS Done,
                SUM(CASE WHEN ScrapeStatus IN ('Failed', 'Discontinue Due to Internet') THEN 1 ELSE 0 END) AS Failed
            FROM Meed_Projects
            GROUP BY Country
            ORDER BY Total DESC;")).ToList();

        var updatedOnCount = await conn.ExecuteScalarAsync<int>("SELECT COUNT(LastUpdatedOn) FROM Meed_Projects WHERE LastUpdatedOn IS NOT NULL AND LEN(LastUpdatedOn) > 0;");
        var sampleUpdates = (await conn.QueryAsync<string>("SELECT TOP 5 LastUpdatedOn FROM Meed_Projects WHERE LastUpdatedOn IS NOT NULL AND LEN(LastUpdatedOn) > 0 ORDER BY Id DESC;")).ToList();

        Console.WriteLine($"\n📁 Local Database ('MeedRunner') Totals:");
        Console.WriteLine($"   • Total Project Records Scraped : {totalProjects:N0}");
        Console.WriteLine($"   • Total Fully Processed (Done)  : {statusBreakdown.FirstOrDefault(s => s.Status == "Done").Count:N0} ({(totalProjects > 0 ? (statusBreakdown.FirstOrDefault(s => s.Status == "Done").Count * 100.0 / totalProjects) : 0):F1}%)");
        Console.WriteLine($"   • Total Failed / Discontinued   : {statusBreakdown.Where(s => s.Status == "Failed" || s.Status.Contains("Discontinue")).Sum(s => s.Count):N0}");
        Console.WriteLine($"   • Total Stakeholder Contacts    : {totalStakeholders:N0}");
        Console.WriteLine($"   • Projects with 'LastUpdatedOn' : {updatedOnCount:N0} ({(totalProjects > 0 ? (updatedOnCount * 100.0 / totalProjects) : 0):F1}%)");
        Console.WriteLine($"     Sample Dates in DB: {string.Join(", ", sampleUpdates)}");

        Console.WriteLine("\n🌍 Country Breakdown in Database:");
        Console.WriteLine($"   {"Country",-30} | {"Total In DB",12} | {"Completed (Done)",16} | {"Failed",8}");
        Console.WriteLine("   " + new string('-', 73));
        foreach (var c in countryBreakdown)
        {
            if (c.Total > 5)
            {
                Console.WriteLine($"   {c.Country,-30} | {c.Total,12:N0} | {c.Done,16:N0} | {c.Failed,8:N0}");
            }
        }

        // Check CRM Main Database (CRMLeads)
        var crmConnStr = "Server=(localdb)\\MSSQLLocalDB;Database=CRMLeads;Trusted_Connection=True;TrustServerCertificate=True;";
        try
        {
            using var crmConn = new SqlConnection(crmConnStr);
            await crmConn.OpenAsync();
            var crmProjects = await crmConn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Projects;");
            var crmLeads = await crmConn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Leads;");
            var crmCompanies = await crmConn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Companies;");
            var crmContacts = await crmConn.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Contacts;");

            Console.WriteLine($"\n🏢 Main CRM Database ('CRMLeads') Current Status:");
            Console.WriteLine($"   • Projects in CRM   : {crmProjects:N0}");
            Console.WriteLine($"   • Leads in CRM      : {crmLeads:N0}");
            Console.WriteLine($"   • Companies in CRM  : {crmCompanies:N0}");
            Console.WriteLine($"   • Contacts in CRM   : {crmContacts:N0}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"\n⚠️ Note on CrmDb: {ex.Message}");
        }

        Console.WriteLine("\n================================================================================\n");
    }
}
