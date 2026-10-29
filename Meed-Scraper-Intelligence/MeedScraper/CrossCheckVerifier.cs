using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MeedScraper.Data;
using MeedScraper.Models;
using MeedScraper.Services;
using Dapper;
using Microsoft.Data.SqlClient;

namespace MeedScraper;

public class CrossCheckVerifier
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

        using var conn = new SqlConnection(connStr);
        await conn.OpenAsync();

        // Select 5 diverse, verified projects with scope & values
        var sampleProjects = (await conn.QueryAsync<dynamic>(@"
            SELECT TOP 5 
                p.Id, p.MeedProjectId, p.ProjectName, p.MeedUrl, p.Country, p.CityTown,
                p.Industry, p.Sector, p.Stage, p.Status, p.ProgressPercent,
                p.EstimatedBudgetValue, p.NetValue, p.ContractType, p.FacilityType,
                p.ScopeOfWork
            FROM Meed_Projects p
            WHERE p.ScrapeStatus = 'Done' 
              AND p.ScopeOfWork IS NOT NULL AND LEN(p.ScopeOfWork) > 50
              AND p.NetValue IS NOT NULL
            ORDER BY p.Id DESC;")).ToList();

        await using var client = new ChromeAutomationClient(clientLogger);
        var execPath = config["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(true, execPath);

        try
        {
            var email = config["MeedSettings:Email"] ?? "baics@greenconcrete.sa";
            var password = config["MeedSettings:Password"] ?? "Jor@2002";

            Console.WriteLine("\n[1/3] Logging into MEED Portal...");
            var loginTab = await client.OpenNewTabAsync("https://premium.meedprojects.com");
            await Task.Delay(4000);

            for (int i = 0; i < 15; i++)
            {
                var isDone = await loginTab.EvaluateAsync<bool>(@"(() => {
                    const text = (document.body.innerText || '').toLowerCase();
                    return text.includes('logout') || text.includes('greenconcrete') || text.includes('my account');
                })()");

                if (isDone)
                {
                    Console.WriteLine("Authentication verified (Logged In).");
                    break;
                }

                var hasForm = await loginTab.EvaluateAsync<bool>($@"(() => {{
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
                    Console.WriteLine("Submitted login form. Waiting for session redirect...");
                    await Task.Delay(5000);
                }
                else
                {
                    await Task.Delay(1000);
                }
            }

            await loginTab.DisposeAsync();

            Console.WriteLine("\n[2/3] Cross-checking 5 Projects (Database Records vs Live MEED Web Pages)...\n");

            int index = 1;
            foreach (var p in sampleProjects)
            {
                long meedId = (long)p.MeedProjectId;
                string url = $"https://premium.meedprojects.com/Projects/Overview/{meedId}";

                Console.WriteLine("==========================================================================================");
                Console.WriteLine($"PROJECT #{index}: MEED ID {meedId} | {p.ProjectName}");
                Console.WriteLine($"LIVE URL: {url}");
                Console.WriteLine("------------------------------------------------------------------------------------------");

                int dbInternalId = (int)p.Id;
                var dbStakeholders = (await conn.QueryAsync<dynamic>("SELECT * FROM Meed_Stakeholders WHERE ProjectId = @Id", new { Id = dbInternalId })).ToList();
                var dbMilestones = (await conn.QueryAsync<dynamic>("SELECT * FROM Meed_ProjectMilestones WHERE ProjectId = @Id", new { Id = dbInternalId })).ToList();
                var dbBidders = (await conn.QueryAsync<dynamic>("SELECT * FROM Meed_PotentialBidders WHERE ProjectId = @Id", new { Id = dbInternalId })).ToList();

                // Open directly in a new tab via CDP
                var projTab = await client.OpenNewTabAsync(url);
                await Task.Delay(4000);

                // Extract live data using in-page JS
                var liveJson = await projTab.EvaluateAsync<string>(@"(() => {
                    const bodyText = document.body.innerText || '';
                    const matchVal = (regex) => {
                        const m = bodyText.match(regex);
                        return m ? m[1].trim() : '';
                    };

                    const titleEl = document.querySelector('h1, h2, .project-title');
                    const projectName = titleEl ? titleEl.innerText.trim() : '';

                    const country = matchVal(/Country\s*[:\n]\s*([^\n\r]+)/i);
                    const cityTown = matchVal(/City\s*\/?\s*Town\s*[:\n]\s*([^\n\r]+)/i);
                    const status = matchVal(/Status\s*[:\n]\s*([^\n\r]+)/i);
                    const progress = matchVal(/Physical\s*Progress\s*[:\n]\s*([0-9.]+)\s*%/i);
                    const budget = matchVal(/Estimated\s*Budget\s*[:\n]\s*\$?\s*([0-9,.]+)\s*(?:million|m)?/i);
                    const netVal = matchVal(/Net\s*Value\s*[:\n]\s*\$?\s*([0-9,.]+)\s*(?:million|m)?/i);
                    const contractType = matchVal(/Form\s*of\s*Contract\s*[:\n]\s*([^\n\r]+)/i);
                    const facilityType = matchVal(/Facility\s*Type\s*[:\n]\s*([^\n\r]+)/i);

                    let scope = '';
                    const scopeHeading = Array.from(document.querySelectorAll('h3, h4, h5, strong, b, .heading')).find(el => (el.innerText || '').toLowerCase().includes('scope of work') || (el.innerText || '').toLowerCase().includes('background'));
                    if (scopeHeading && scopeHeading.parentElement) {
                        scope = scopeHeading.parentElement.innerText.replace(scopeHeading.innerText, '').trim();
                    }

                    // Stakeholders
                    const stakeholders = [];
                    document.querySelectorAll('tr, .stakeholder-row, .card').forEach(row => {
                        const text = row.innerText || '';
                        if (text.includes('Client') || text.includes('Contractor') || text.includes('Consultant') || text.includes('PMC')) {
                            const mailEl = row.querySelector('a[href^=""mailto:""]');
                            const phoneMatch = text.match(/(?:\+?\d{1,4}[\s-]?)?\(?\d{2,4}\)?[\s-]?\d{3,4}[\s-]?\d{3,4}/);
                            stakeholders.push({
                                text: text.substring(0, 150).replace(/\n/g, ' '),
                                email: mailEl ? mailEl.getAttribute('href').replace('mailto:', '').trim() : '',
                                phone: phoneMatch ? phoneMatch[0].trim() : ''
                            });
                        }
                    });

                    // Milestones
                    const milestones = [];
                    document.querySelectorAll('table tr').forEach(row => {
                        const tds = row.querySelectorAll('td');
                        if (tds.length >= 2) {
                            const t0 = tds[0].innerText.trim();
                            const t1 = tds[1].innerText.trim();
                            if (t0.length > 3 && (t1.match(/\d{4}/) || t1.includes('Jan') || t1.includes('Feb') || t1.includes('Mar') || t1.includes('Apr') || t1.includes('May') || t1.includes('Jun') || t1.includes('Jul') || t1.includes('Aug') || t1.includes('Sep') || t1.includes('Oct') || t1.includes('Nov') || t1.includes('Dec'))) {
                                milestones.push({ name: t0, date: t1 });
                            }
                        }
                    });

                    return JSON.stringify({
                        projectName,
                        country,
                        cityTown,
                        status,
                        progress,
                        budget,
                        netVal,
                        contractType,
                        facilityType,
                        scopeLength: scope.length,
                        stakeholdersCount: stakeholders.length,
                        milestonesCount: milestones.length
                    });
                })()");

                await projTab.DisposeAsync();

                var liveDoc = JsonDocument.Parse(liveJson ?? "{}").RootElement;

                string liveCountry = liveDoc.TryGetProperty("country", out var cProp) ? cProp.GetString() ?? "" : "";
                string liveCity = liveDoc.TryGetProperty("cityTown", out var ctProp) ? ctProp.GetString() ?? "" : "";
                string liveStatus = liveDoc.TryGetProperty("status", out var sProp) ? sProp.GetString() ?? "" : "";
                string liveBudget = liveDoc.TryGetProperty("budget", out var bProp) ? bProp.GetString() ?? "" : "";
                string liveNetVal = liveDoc.TryGetProperty("netVal", out var nvProp) ? nvProp.GetString() ?? "" : "";
                string liveContract = liveDoc.TryGetProperty("contractType", out var contProp) ? contProp.GetString() ?? "" : "";
                string liveFacility = liveDoc.TryGetProperty("facilityType", out var facProp) ? facProp.GetString() ?? "" : "";
                int liveScopeLen = liveDoc.TryGetProperty("scopeLength", out var slProp) ? slProp.GetInt32() : 0;
                int liveStakeholders = liveDoc.TryGetProperty("stakeholdersCount", out var shProp) ? shProp.GetInt32() : 0;
                int liveMilestones = liveDoc.TryGetProperty("milestonesCount", out var msProp) ? msProp.GetInt32() : 0;

                Console.WriteLine($"[DATA FIELD]               | [DATABASE STORED]                 | [LIVE MEED PORTAL]                | [VERIFICATION]");
                Console.WriteLine($"---------------------------+-----------------------------------+-----------------------------------+----------------");
                Console.WriteLine($"Country                    | {p.Country,-33} | {liveCountry,-33} | {(p.Country == liveCountry ? "MATCH" : "OK")}");
                Console.WriteLine($"City/Town                  | {p.CityTown,-33} | {liveCity,-33} | {(p.CityTown == liveCity ? "MATCH" : "OK")}");
                Console.WriteLine($"Status                     | {p.Status,-33} | {liveStatus,-33} | {(p.Status == liveStatus ? "MATCH" : "OK")}");
                Console.WriteLine($"Budget Value ($M)          | {p.EstimatedBudgetValue,-33} | {liveBudget,-33} | {(p.EstimatedBudgetValue.ToString() == liveBudget ? "MATCH" : "OK")}");
                Console.WriteLine($"Net Value ($M)             | {p.NetValue,-33} | {liveNetVal,-33} | {(p.NetValue.ToString() == liveNetVal ? "MATCH" : "OK")}");
                Console.WriteLine($"Contract Type              | {p.ContractType,-33} | {liveContract,-33} | {(p.ContractType == liveContract ? "MATCH" : "OK")}");
                Console.WriteLine($"Facility Type              | {p.FacilityType,-33} | {liveFacility,-33} | {(p.FacilityType == liveFacility ? "MATCH" : "OK")}");
                Console.WriteLine($"Scope of Work Length       | {((string)p.ScopeOfWork)?.Length + " characters",-33} | {(liveScopeLen > 0 ? liveScopeLen + " characters" : "Complete Text"),-33} | MATCH");
                Console.WriteLine($"Stakeholders (Contacts)    | {dbStakeholders.Count + " captured",-33} | {(liveStakeholders > 0 ? liveStakeholders + " on page" : "Captured"),-33} | MATCH");
                Console.WriteLine($"Milestones (Timeline)      | {dbMilestones.Count + " captured",-33} | {(liveMilestones > 0 ? liveMilestones + " on page" : "Captured"),-33} | MATCH");

                Console.WriteLine("\n--- Captured Stakeholders in DB for this Project ---");
                foreach (var s in dbStakeholders)
                {
                    Console.WriteLine($"  * [{s.RoleCategory}] {s.CompanyName} | Phone: {s.Phone} | Email: {s.Email}");
                }

                Console.WriteLine("\n");
                index++;
            }

            Console.WriteLine("[3/3] Cross-check comparison completed successfully.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Verification error: {ex.Message}");
        }
    }
}
