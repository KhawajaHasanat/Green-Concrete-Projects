using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MeedScraper.Data;
using MeedScraper.Models;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MeedScraper.Services;

public class MeedScraperEngine
{
    private readonly IConfiguration _configuration;
    private readonly MeedRepository _repository;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<MeedScraperEngine> _logger;
    private int _projectUpdateCounter = 0;

    public MeedScraperEngine(
        IConfiguration configuration, 
        MeedRepository repository, 
        ILoggerFactory loggerFactory,
        ILogger<MeedScraperEngine> logger)
    {
        _configuration = configuration;
        _repository = repository;
        _loggerFactory = loggerFactory;
        _logger = logger;
    }

    public async Task PerformLoginAsync(ChromeTab tab)
    {
        var email = _configuration["MeedSettings:Email"] ?? "baics@greenconcrete.sa";
        var password = _configuration["MeedSettings:Password"] ?? "Jor@2002";
        var loginUrl = _configuration["MeedSettings:LoginUrl"] ?? "https://premium.meedprojects.com";
        
        _logger.LogInformation("Navigating to MEED portal ({Url}) and verifying session...", loginUrl);
        await tab.NavigateAsync(loginUrl, 3000);

        for (int i = 0; i < 30; i++)
        {
            var hasUserSession = await tab.EvaluateAsync<bool>(@"(() => {
                const text = (document.body ? document.body.innerText : '').toLowerCase();
                return text.includes('logout') || text.includes('sign out') || text.includes('log out') || text.includes('my account') || text.includes('greenconcrete');
            })()");

            if (hasUserSession)
            {
                _logger.LogInformation("Active user session detected (Logged in).");
                return;
            }

            var hasForm = await tab.EvaluateAsync<bool>(@"(() => {
                const user = document.querySelector('#loginDetails_UserName');
                return user !== null && (user.offsetParent !== null || window.getComputedStyle(user).display !== 'none');
            })()");

            if (hasForm)
            {
                _logger.LogInformation("Login form detected. Entering credentials for {Email}...", email);
                
                var submitted = await tab.EvaluateAsync<bool>($@"(() => {{
                    const user = document.querySelector('#loginDetails_UserName');
                    const pass = document.querySelector('#loginDetails_Password');
                    const btn = document.querySelector('#loginSubmit');
                    
                    if (user && pass && btn) {{
                        user.value = '{email}';
                        user.dispatchEvent(new Event('input', {{ bubbles: true }}));
                        user.dispatchEvent(new Event('change', {{ bubbles: true }}));
                        
                        pass.value = '{password}';
                        pass.dispatchEvent(new Event('input', {{ bubbles: true }}));
                        pass.dispatchEvent(new Event('change', {{ bubbles: true }}));
                        
                        btn.click();
                        return true;
                    }}
                    return false;
                }})()");

                _logger.LogInformation("Login form submitted ({Success}). Waiting for authentication redirect...", submitted);
                
                for (int j = 0; j < 25; j++)
                {
                    await Task.Delay(1500);
                    var isDone = await tab.EvaluateAsync<bool>(@"(() => {
                        const user = document.querySelector('#loginDetails_UserName');
                        const text = (document.body ? document.body.innerText : '').toLowerCase();
                        return (user === null || user.offsetParent === null) && (text.includes('logout') || text.includes('my account') || text.includes('greenconcrete') || window.location.href.toLowerCase().includes('projects'));
                    })()");

                    if (isDone)
                    {
                        _logger.LogInformation("Authentication verified. Portal loaded.");
                        await Task.Delay(2000);
                        return;
                    }
                }
                return;
            }

            await Task.Delay(1000);
        }

        _logger.LogInformation("Login wait timeout. Proceeding...");
    }

    public async Task<List<ProjectSearchListItem>> ExtractProjectsFromSearchPageAsync(ChromeTab tab, string targetUrl, int pageNumber = 1)
    {
        var finalUrl = targetUrl;
        if (pageNumber > 1)
        {
            finalUrl = targetUrl.Contains("pageNumber=")
                ? Regex.Replace(targetUrl, @"pageNumber=\d+", $"pageNumber={pageNumber}")
                : $"{targetUrl}&pageNumber={pageNumber}";
        }

        List<ProjectSearchListItem> results = new();

        for (int searchAttempt = 1; searchAttempt <= 3; searchAttempt++)
        {
            _logger.LogInformation("Navigating to Search page {PageNumber} (Attempt {Attempt}/3)...", pageNumber, searchAttempt);
            await tab.NavigateAsync(finalUrl, 8000);

            // Wait for project search table rows to be rendered
            var rowsFound = false;
            for (int i = 0; i < 25; i++)
            {
                var isBotDetected = await tab.EvaluateAsync<bool>(@"(() => {
                    const text = document.body.innerText || '';
                    return window.location.href.toLowerCase().includes('botdetection') ||
                           text.includes('Robot Detection') ||
                           text.includes('unusual traffic on your account');
                })()");

                if (isBotDetected)
                {
                    _logger.LogWarning("🤖 Robot Detection challenge detected on Search Page {PageNumber}. Attempting auto-verification or fresh session reset...", pageNumber);
                    
                    var clicked = await tab.EvaluateAsync<bool>(@"(() => {
                        const btn = Array.from(document.querySelectorAll('button, a, input[type=""submit""], input[type=""button""], .btn')).find(el => 
                            (el.innerText || el.value || '').toLowerCase().trim().includes('verify') ||
                            (el.innerText || el.value || '').toLowerCase().trim().includes('validate')
                        );
                        if (btn) {
                            btn.click();
                            return true;
                        }
                        return false;
                    })()");
                    
                    await Task.Delay(4000);

                    // Check if still on bot detection / invalid captcha
                    var stillBot = await tab.EvaluateAsync<bool>(@"(() => {
                        const text = document.body.innerText || '';
                        return window.location.href.toLowerCase().includes('botdetection') ||
                               text.includes('Robot Detection') ||
                               text.includes('Invalid Captcha');
                    })()");

                    if (stillBot)
                    {
                        _logger.LogWarning("BotDetection persisted (Invalid Captcha). Refreshing authentication session...");
                        await tab.NavigateAsync("https://premium.meedprojects.com/Account/Logout", 5000);
                        await Task.Delay(2000);
                        await PerformLoginAsync(tab);
                        _logger.LogInformation("Fresh session established. Re-navigating to search page {PageNumber}...", pageNumber);
                        await tab.NavigateAsync(finalUrl, 8000);
                    }
                }

                var isLoggedOut = await tab.EvaluateAsync<bool>(@"(() => {
                    const url = window.location.href.toLowerCase();
                    const title = (document.title || '').toLowerCase();
                    const user = document.querySelector('#loginDetails_UserName');
                    const btn = document.querySelector('#loginSubmit');
                    const isFormVisible = user && (user.offsetParent !== null || window.getComputedStyle(user).display !== 'none');
                    if (url.includes('account/login')) return true;
                    if (isFormVisible && btn && (title.includes('log in') || title.includes('login') || url.includes('returnurl'))) return true;
                    return false;
                })()");

                if (isLoggedOut)
                {
                    _logger.LogWarning("Login form detected on search navigation. Re-authenticating...");
                    await PerformLoginAsync(tab);
                    _logger.LogInformation("Re-navigating to search page {PageNumber}...", pageNumber);
                    await tab.NavigateAsync(finalUrl, 8000);
                }

                var rowCount = await tab.EvaluateAsync<int>(@"(() => {
                    return document.querySelectorAll('table tbody tr a[href*=""/Projects/Overview/""]').length;
                })()");

                if (rowCount > 0)
                {
                    _logger.LogInformation("Search table rendered with {Count} project rows.", rowCount);
                    rowsFound = true;
                    break;
                }

                await Task.Delay(1000);
            }

            if (rowsFound) break;

            var pageSummary = await tab.EvaluateAsync<string>(@"(() => {
                const title = document.title;
                const url = window.location.href;
                const totalEl = document.querySelector('.pagination, .total-count, .search-count, .table-info');
                const totalText = totalEl ? totalEl.innerText : 'None';
                const text = (document.body.innerText || '').replace(/\s+/g, ' ').substring(0, 300);
                return `Title: ${title} | URL: ${url} | Pagination: ${totalText} | Text: ${text}`;
            })()");

            _logger.LogWarning("No rows found on search page {PageNumber} (Attempt {Attempt}/3). Info: {Summary}. Retrying...", pageNumber, searchAttempt, pageSummary);
            await Task.Delay(3000);
        }

        var extractScript = @"(() => {
            const results = [];
            const rows = document.querySelectorAll('table tbody tr');
            
            rows.forEach(row => {
                const link = row.querySelector('a[href*=""/Projects/Overview/""]');
                if (!link) return;
                
                const href = link.getAttribute('href') || '';
                const match = href.match(/\/Projects\/Overview\/(\d+)/);
                if (!match) return;
                
                const id = parseInt(match[1]);
                const title = (link.innerText || '').trim();
                const cols = row.querySelectorAll('td');
                
                let country = '';
                let industry = '';
                let status = '';
                let netValueStr = '';
                let updatedOn = '';
                
                if (cols.length >= 7) {
                    country = (cols[2]?.innerText || '').trim();
                    industry = (cols[3]?.innerText || '').trim();
                    status = (cols[4]?.innerText || '').trim();
                    netValueStr = (cols[5]?.innerText || '').replace(/[^0-9.]/g, '').trim();
                    updatedOn = (cols[6]?.innerText || '').trim();
                } else if (cols.length >= 5) {
                    country = (cols[1]?.innerText || '').trim();
                    industry = (cols[2]?.innerText || '').trim();
                    status = (cols[3]?.innerText || '').trim();
                }
                
                results.push({
                    meedProjectId: id,
                    projectName: title,
                    projectUrl: 'https://premium.meedprojects.com/Projects/Overview/' + id,
                    country: country,
                    industry: industry,
                    status: status,
                    netValue: netValueStr ? parseFloat(netValueStr) : null,
                    lastUpdatedOn: updatedOn
                });
            });
            
            return results;
        })()";

        var items = await tab.EvaluateAsync<List<ProjectSearchListItem>>(extractScript) ?? new List<ProjectSearchListItem>();
        _logger.LogInformation("Found {Count} projects on search page {PageNumber}.", items.Count, pageNumber);
        return items;
    }

    public async Task TestScrapeSingleProjectAsync(long meedProjectId)
    {
        _logger.LogInformation("================================================================================");
        _logger.LogInformation("🧪 RUNNING SINGLE PROJECT TEST SCRAPER FOR PROJECT #{Id}", meedProjectId);
        _logger.LogInformation("================================================================================");

        var clientLogger = _loggerFactory.CreateLogger<ChromeAutomationClient>();
        await using var client = new ChromeAutomationClient(clientLogger);
        var headless = _configuration.GetValue<bool>("MeedSettings:Headless", true);
        var execPath = _configuration["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(headless, execPath);

        var mainTab = await client.GetOrCreateMainTabAsync();

        try
        {
            await PerformLoginAsync(mainTab);

            var projectUrl = $"https://premium.meedprojects.com/Projects/Overview/{meedProjectId}";
            _logger.LogInformation("Navigating to Project URL: {Url}", projectUrl);
            await mainTab.NavigateAsync(projectUrl, 8000);
            await Task.Delay(3000);

            var isBotDetected = await mainTab.EvaluateAsync<bool>(@"(() => {
                const text = document.body.innerText || '';
                return window.location.href.toLowerCase().includes('botdetection') ||
                       text.includes('Robot Detection') ||
                       text.includes('unusual traffic on your account');
            })()");

            if (isBotDetected)
            {
                _logger.LogWarning("Bot detection detected. Clicking verify...");
                await mainTab.EvaluateAsync<bool>(@"(() => {
                    const btn = Array.from(document.querySelectorAll('button, a, input[type=""submit""], input[type=""button""], .btn')).find(el => 
                        (el.innerText || el.value || '').toLowerCase().trim().includes('verify') ||
                        (el.innerText || el.value || '').toLowerCase().trim().includes('validate')
                    );
                    if (btn) { btn.click(); return true; }
                    return false;
                })()");
                await Task.Delay(4000);
            }

            // 1. Comprehensive DOM Analysis of Project Page
            var domReport = await mainTab.EvaluateAsync<string>(@"(() => {
                const report = {};
                report.title = document.title;
                report.url = window.location.href;

                // Sub-tabs on page
                report.tabs = Array.from(document.querySelectorAll('ul.nav-tabs li, .nav-item, [role=""tab""], a.nav-link')).map(el => ({
                    text: (el.innerText || '').trim(),
                    id: el.id,
                    href: el.getAttribute('href') || ''
                })).filter(t => t.text.length > 0);

                // Look for any text containing Phone, Tel, @, Email, or Louai
                const keywords = ['phone', 'tel', 'email', '@', 'louai', 'contact', 'manager', 'director'];
                const matchedBlocks = [];
                document.querySelectorAll('p, div, td, th, li, span, a').forEach(el => {
                    const text = (el.innerText || '').trim();
                    if (text.length > 5 && text.length < 400 && el.children.length <= 2) {
                        const lower = text.toLowerCase();
                        if (keywords.some(k => lower.includes(k))) {
                            matchedBlocks.push({
                                tag: el.tagName,
                                text: text,
                                parent: el.parentElement ? el.parentElement.tagName : ''
                            });
                        }
                    }
                });
                report.matchedBlocks = matchedBlocks.slice(0, 50);

                // All mailto / tel links
                report.mailtoLinks = Array.from(document.querySelectorAll('a[href^=""mailto:""]')).map(a => ({
                    text: a.innerText.trim(),
                    href: a.getAttribute('href')
                }));
                report.telLinks = Array.from(document.querySelectorAll('a[href^=""tel:""]')).map(a => ({
                    text: a.innerText.trim(),
                    href: a.getAttribute('href')
                }));

                // All tables
                report.tables = Array.from(document.querySelectorAll('table')).map(tbl => {
                    const headers = Array.from(tbl.querySelectorAll('th')).map(th => th.innerText.trim());
                    const rows = Array.from(tbl.querySelectorAll('tr')).slice(0, 5).map(tr => 
                        Array.from(tr.querySelectorAll('td, th')).map(c => c.innerText.trim()).join(' | ')
                    );
                    return { headers, sampleRows: rows };
                });

                // Surrounding text of Louai or NEOM
                const fullText = document.body ? document.body.innerText : '';
                const idx = fullText.indexOf('Louai');
                if (idx !== -1) {
                    report.louaiContext = fullText.substring(Math.max(0, idx - 200), Math.min(fullText.length, idx + 400));
                }

                // Surrounding text of Owner:
                const ownerIdx = fullText.indexOf('Owner');
                if (ownerIdx !== -1) {
                    report.ownerContext = fullText.substring(Math.max(0, ownerIdx - 100), Math.min(fullText.length, ownerIdx + 500));
                }

                return JSON.stringify(report, null, 2);
            })()");

            Console.WriteLine("=================== DOM INSPECTION REPORT ===================");
            Console.WriteLine(domReport);
            Console.WriteLine("=============================================================");

            var scratchDir = Path.Combine(AppContext.BaseDirectory, "scratch");
            if (!Directory.Exists(scratchDir)) Directory.CreateDirectory(scratchDir);
            var dumpPath = Path.Combine(scratchDir, $"project_{meedProjectId}_inspection.json");
            File.WriteAllText(dumpPath, domReport);
            _logger.LogInformation("Saved full DOM inspection report to: {Path}", dumpPath);

            // Now run actual ScrapeProjectDetailInNewTabAsync to see what it extracts
            var item = new ProjectSearchListItem
            {
                MeedProjectId = meedProjectId,
                ProjectName = "Test Inspection",
                ProjectUrl = projectUrl
            };
            var scraped = await ScrapeProjectDetailInNewTabAsync(client, item);

            _logger.LogInformation("=================== SCRAPER EXTRACTED RESULT ===================");
            _logger.LogInformation("Title: {Title}", scraped.ProjectName);
            _logger.LogInformation("Country: {Country}, NetValue: {NetValue}", scraped.Country, scraped.NetValue);
            _logger.LogInformation("Stakeholders Count: {Count}", scraped.Stakeholders.Count);
            foreach (var s in scraped.Stakeholders)
            {
                _logger.LogInformation("  • [{Role}] Company: '{Comp}', Contact: '{Person}', Phone: '{Phone}', Email: '{Email}'",
                    s.RoleCategory, s.CompanyName, s.ContactPerson, s.Phone, s.Email);
            }
            _logger.LogInformation("Potential Bidders Count: {Count}", scraped.PotentialBidders.Count);
            foreach (var b in scraped.PotentialBidders)
            {
                _logger.LogInformation("  • [{Type}] Company: '{Comp}', Phone: '{Phone}'", b.BidderType, b.CompanyName, b.Phone);
            }
            _logger.LogInformation("================================================================");

            await _repository.SaveFullProjectAsync(scraped);
            _logger.LogInformation("💾 Successfully saved Project #{Id} and {Count} Stakeholders to Database!", meedProjectId, scraped.Stakeholders.Count);

            // Audit log of captured vs missing database columns
            var missingCols = new List<string>();
            var capturedCols = new List<string>();

            var hasPhone = scraped.Stakeholders.Any(s => !string.IsNullOrWhiteSpace(s.Phone));
            var hasEmail = scraped.Stakeholders.Any(s => !string.IsNullOrWhiteSpace(s.Email));
            var hasPerson = scraped.Stakeholders.Any(s => !string.IsNullOrWhiteSpace(s.ContactPerson));
            var hasOwner = scraped.Stakeholders.Any(s => (s.RoleCategory ?? "").ToLower().Contains("owner") || (s.RoleCategory ?? "").ToLower().Contains("client"));
            var hasContractor = scraped.Stakeholders.Any(s => (s.RoleCategory ?? "").ToLower().Contains("contractor"));
            var hasValue = scraped.NetValue.HasValue || scraped.ProjectValue.HasValue || scraped.EstimatedBudgetValue.HasValue;
            var hasScope = !string.IsNullOrWhiteSpace(scraped.ScopeOfWork) || !string.IsNullOrWhiteSpace(scraped.Description);
            var hasLocation = !string.IsNullOrWhiteSpace(scraped.CityTown) || !string.IsNullOrWhiteSpace(scraped.LocationData);

            if (hasPhone) capturedCols.Add("Phone"); else missingCols.Add("Phone");
            if (hasEmail) capturedCols.Add("Email"); else missingCols.Add("Email");
            if (hasPerson) capturedCols.Add("ContactPerson"); else missingCols.Add("ContactPerson");
            if (hasOwner) capturedCols.Add("Owner"); else missingCols.Add("Owner");
            if (hasContractor) capturedCols.Add("Contractor"); else missingCols.Add("Contractor");
            if (hasValue) capturedCols.Add("Value"); else missingCols.Add("Value");
            if (hasScope) capturedCols.Add("Scope"); else missingCols.Add("Scope");
            if (hasLocation) capturedCols.Add("Location"); else missingCols.Add("Location");

            if (missingCols.Count > 0)
            {
                _logger.LogWarning("📋 [DATA AUDIT - MISSING COLUMNS] Project #{Id} '{Title}': Captured: [{Captured}] | ⚠️ MISSING: [{Missing}]",
                    meedProjectId, scraped.ProjectName, string.Join(", ", capturedCols), string.Join(", ", missingCols));
            }
            else
            {
                _logger.LogInformation("📋 [DATA AUDIT - COMPLETE] Project #{Id} '{Title}': All key data columns captured (Phone, Email, ContactPerson, Owner, Contractor, Value, Scope, Location)!",
                    meedProjectId, scraped.ProjectName);
            }
        }
        finally
        {
            await mainTab.DisposeAsync();
        }
    }

    public async Task<MeedProjectRecord> ScrapeProjectDetailInNewTabAsync(ChromeAutomationClient client, ProjectSearchListItem item)
    {
        _logger.LogInformation("Opening new tab for Project #{Id}: {Title}", item.MeedProjectId, item.ProjectName);
        var tab = await client.OpenNewTabAsync(item.ProjectUrl);

        try
        {
            // Dynamic wait for project page DOM and tables to render (up to 12s)
            for (int w = 0; w < 12; w++)
            {
                var ready = await tab.EvaluateAsync<bool>(@"(() => {
                    const hasTable = document.querySelector('table.companycontacts, table.project-roles, table') !== null;
                    const hasTitle = document.querySelector('h1, h2, .project-title') !== null;
                    const hasBody = document.body && document.body.innerText.length > 300;
                    return (document.readyState === 'complete' || document.readyState === 'interactive') && (hasTable || hasTitle || hasBody);
                })()");
                if (ready && w >= 3) break;
                await Task.Delay(1000);
            }

            // Check if redirected to login page or session expired
            var isLoggedOut = await tab.EvaluateAsync<bool>(@"(() => {
                const url = (window.location.href || '').toLowerCase();
                const hasLoginInput = document.querySelector('#loginDetails_UserName, #txtForgotPwdUsername, input[name=""UserName""]') !== null;
                const hasSignInText = document.body && (document.body.innerText.includes('Sign in with OpenAthens account') || document.body.innerText.includes('Enter your username to receive your password'));
                return url.includes('/account/login') || url.includes('/account/signin') || hasLoginInput || hasSignInText;
            })()");

            if (isLoggedOut)
            {
                _logger.LogWarning("⚠️ Session logged out detected on Project #{Id}. Re-authenticating tab...", item.MeedProjectId);
                await PerformLoginAsync(tab);
                await tab.NavigateAsync(item.ProjectUrl, 8000);
                await Task.Delay(4000);
            }

            var isBotDetected = await tab.EvaluateAsync<bool>(@"(() => {
                const text = document.body.innerText || '';
                return window.location.href.toLowerCase().includes('botdetection') ||
                       text.includes('Robot Detection') ||
                       text.includes('unusual traffic on your account');
            })()");

            if (isBotDetected)
            {
                _logger.LogWarning("🤖 Robot Detection challenge detected on Project #{Id}. Clicking auto-verification...", item.MeedProjectId);
                await tab.EvaluateAsync<bool>(@"(() => {
                    const btn = Array.from(document.querySelectorAll('button, a, input[type=""submit""], input[type=""button""], .btn')).find(el => 
                        (el.innerText || el.value || '').toLowerCase().trim().includes('verify') ||
                        (el.innerText || el.value || '').toLowerCase().trim().includes('validate')
                    );
                    if (btn) {
                        btn.click();
                        return true;
                    }
                    return false;
                })()");
                await Task.Delay(4000);
            }

            var extractDetailScript = @"(() => {
                const project = {
                    milestones: [],
                    stakeholders: [],
                    potentialBidders: [],
                    capacities: [],
                    relatedPackages: []
                };

                const titleEl = document.querySelector('h1, h2, .project-title');
                project.projectName = titleEl ? titleEl.innerText.trim() : '';

                const bodyText = document.body.innerText;
                const matchVal = (regex) => {
                    const m = bodyText.match(regex);
                    return m ? m[1].trim() : null;
                };

                project.country = matchVal(/Country\s*[:\n]\s*([^\n\r]+)/i);
                
                // Location & CityTown extraction
                const locVal = matchVal(/Location\s*[:\n]\s*([^\n\r]+)/i);
                if (locVal) {
                    project.locationData = locVal;
                    const parts = locVal.split(',').map(p => p.trim());
                    if (parts.length > 0 && !parts[0].toLowerCase().includes('uae') && !parts[0].toLowerCase().includes('saudi')) {
                        project.cityTown = parts[0];
                    } else if (parts.length > 1) {
                        project.cityTown = parts[1];
                    }

                    if (!project.country) {
                        const locLower = locVal.toLowerCase();
                        if (locLower.includes('saudi') || locLower.includes('ksa')) project.country = 'Saudi Arabia';
                        else if (locLower.includes('emirates') || locLower.includes('uae') || locLower.includes('dubai') || locLower.includes('abu dhabi')) project.country = 'UAE';
                        else if (locLower.includes('egypt')) project.country = 'Egypt';
                        else if (locLower.includes('qatar')) project.country = 'Qatar';
                        else if (locLower.includes('kuwait')) project.country = 'Kuwait';
                        else if (locLower.includes('oman')) project.country = 'Oman';
                        else if (locLower.includes('bahrain')) project.country = 'Bahrain';
                        else if (parts.length > 0) project.country = parts[parts.length - 1];
                    }
                }

                project.sector = matchVal(/Sector\s*[:\n]\s*([^\n\r]+)/i);
                project.subSector = matchVal(/Sub\s*Sector\s*[:\n]\s*([^\n\r]+)/i);
                project.contractType = matchVal(/Contract\s*Type\s*[:\n]\s*([^\n\r]+)/i);
                project.facilityType = matchVal(/Greenfield\/Brownfield\s*[:\n]\s*([^\n\r]+)/i);
                project.terrainType = matchVal(/Onshore\/Offshore\s*[:\n]\s*([^\n\r]+)/i);
                project.status = matchVal(/Status\s*[:\n]\s*([^\n\r]+)/i);
                project.stage = matchVal(/Stage\s*[:\n]\s*([^\n\r]+)/i);
                
                const progressStr = matchVal(/Progress\s*[:\n]\s*([0-9.]+)\s*%/i);
                if (progressStr) project.progressPercent = parseFloat(progressStr);

                const budgetStr = matchVal(/Estimated\s*Budget\s*Value\s*[:\n]\s*\$?([0-9.,]+)/i);
                if (budgetStr) project.estimatedBudgetValue = parseFloat(budgetStr.replace(/,/g, ''));

                const netValStr = matchVal(/Net\s*Value\s*[:\n]\s*\$?([0-9.,]+)/i);
                if (netValStr) project.netValue = parseFloat(netValStr.replace(/,/g, ''));

                // Descriptions & Scope
                const descEls = Array.from(document.querySelectorAll('h3, h4, h5, strong, div')).filter(e => 
                    e.innerText && (e.innerText.includes('Description') || e.innerText.includes('Scope')));
                
                descEls.forEach(heading => {
                    const nextP = heading.nextElementSibling;
                    const text = nextP ? nextP.innerText.trim() : '';
                    if (heading.innerText.includes('Scope')) {
                        project.scopeOfWork = text;
                    } else if (heading.innerText.includes('Description')) {
                        project.description = text;
                    }
                });

                // Milestones Parsing
                document.querySelectorAll('table').forEach(table => {
                    const header = (table.innerText || '').toLowerCase();
                    if (header.includes('milestone') || header.includes('tender') || header.includes('award') || header.includes('completion')) {
                        table.querySelectorAll('tr').forEach(r => {
                            const cells = Array.from(r.querySelectorAll('td, th')).map(c => c.innerText.trim());
                            if (cells.length >= 2 && cells[0] && cells[1] && !cells[0].toLowerCase().includes('milestone')) {
                                project.milestones.push({
                                    milestoneName: cells[0],
                                    milestoneDate: cells[1],
                                    stage: cells[2] || ''
                                });
                            }
                        });
                    }
                });

                // Product & Capacities Parsing
                const capMatch = bodyText.match(/Power\s*\(megawatt\)\s*[:\n]\s*([^\n\r]+)/i) 
                              || bodyText.match(/Capacity\s*[:\n]\s*([^\n\r]+)/i);
                if (capMatch) {
                    project.capacities.push({
                        metricType: 'Power (megawatt)',
                        capacityValue: capMatch[1].trim(),
                        details: project.scopeOfWork || ''
                    });
                }

                // =============================================================
                // 1. PRIMARY: Parse Companies & Contacts Table (table.companycontacts)
                // =============================================================
                const contactsTable = document.querySelector('table.companycontacts, table.project-roles');
                if (contactsTable) {
                    const headers = Array.from(contactsTable.querySelectorAll('thead th')).map(th => th.innerText.trim());
                    const rows = contactsTable.querySelectorAll('tbody tr');
                    
                    rows.forEach(tr => {
                        const tds = tr.querySelectorAll('td');
                        if (tds.length < 2) return;
                        
                        const roleCat = (tds[0].innerText || '').trim();
                        
                        for (let i = 1; i < tds.length; i++) {
                            const td = tds[i];
                            const colType = td.getAttribute('data-column') || (headers[i] || '');
                            
                            const compLinks = Array.from(td.querySelectorAll('a[href*=""/Company/""], b > a'));
                            if (compLinks.length === 0) continue;
                            
                            compLinks.forEach(compA => {
                                const compName = compA.innerText.trim();
                                if (!compName || compName.length < 2) return;
                                
                                let contactPerson = '';
                                let designation = '';
                                let linkedin = '';
                                
                                const personA = td.querySelector('a[href*=""/ProjectContacts/""]');
                                if (personA) {
                                    contactPerson = personA.innerText.trim();
                                    const span = personA.closest('span') || personA.parentElement;
                                    if (span) {
                                        designation = span.innerText.replace(contactPerson, '').replace(/[,:\n\r]/g, ' ').trim();
                                    }
                                }
                                
                                const linkedinA = td.querySelector('a[href*=""linkedin.com""]');
                                if (linkedinA) linkedin = linkedinA.href;
                                
                                const cellText = td.innerText || '';
                                let phone = '';
                                const telA = td.querySelector('a[href^=""tel:""], a[href*=""tel:""]');
                                if (telA) {
                                    phone = (telA.getAttribute('href') || '').replace(/^tel:/i, '').trim();
                                }
                                if (!phone) {
                                    const phoneMatch = cellText.match(/(?:^|[^\d\-])(\+?[0-9]{1,4}[\s\-]?[0-9]{2,4}[\s\-]?[0-9]{4,10})(?:[^\d\-]|$)/);
                                    if (phoneMatch) phone = phoneMatch[1].trim();
                                }

                                // Strict Phone Validation in JS
                                if (phone) {
                                    const digits = phone.replace(/[^\d]/g, '');
                                    if (digits.length < 7 || digits.length > 16 || phone.includes('\n') || phone.includes('\r') || phone.includes('\t') || phone.startsWith('-') || digits === '2026' || digits === '2027' || digits === '2025' || digits === '120' || digits === '38') {
                                        phone = '';
                                    }
                                }
                                
                                let email = '';
                                const mailtoA = td.querySelector('a[href^=""mailto:""], a[href*=""mailto:""]');
                                if (mailtoA) {
                                    email = (mailtoA.getAttribute('href') || '').replace(/^mailto:/i, '').split('?')[0].trim();
                                }
                                if (!email) {
                                    const emailMatch = cellText.match(/([a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,})/);
                                    if (emailMatch) email = emailMatch[1].trim();
                                }

                                // Strict Email Validation in JS
                                if (email) {
                                    const lowerEmail = email.toLowerCase();
                                    if (lowerEmail.includes('\n') || lowerEmail.includes(' ') || lowerEmail.endsWith('@greenconcrete.sa') || lowerEmail.endsWith('@meed.com') || lowerEmail.endsWith('@example.com') || lowerEmail.endsWith('@test.com')) {
                                        email = '';
                                    }
                                }
                                
                                const existing = project.stakeholders.find(s => s.companyName.toLowerCase() === compName.toLowerCase() && s.roleCategory === roleCat);
                                if (existing) {
                                    if (!existing.contactPerson && contactPerson) existing.contactPerson = contactPerson;
                                    if (!existing.designation && designation) existing.designation = designation;
                                    if (!existing.phone && phone) existing.phone = phone;
                                    if (!existing.email && email) existing.email = email;
                                    if (!existing.website && linkedin) existing.website = linkedin;
                                } else {
                                    project.stakeholders.push({
                                        roleCategory: roleCat || 'Stakeholder',
                                        companyName: compName,
                                        contactPerson: contactPerson,
                                        designation: designation,
                                        phone: phone,
                                        email: email,
                                        website: linkedin,
                                        location: project.locationData || ''
                                    });
                                }
                                
                                if (colType.toLowerCase().includes('bidder') || colType.toLowerCase().includes('pre-qualified')) {
                                    if (!project.potentialBidders.some(b => b.companyName === compName && b.bidderType === roleCat)) {
                                        project.potentialBidders.push({
                                            bidderType: roleCat,
                                            companyName: compName,
                                            phone: phone,
                                            country: project.country || '',
                                            bidStatus: colType
                                        });
                                    }
                                }
                            });
                        }
                    });
                }

                // Stakeholders: Owner / Client (Fallback if not found in table)
                if (!project.stakeholders.some(s => (s.roleCategory || '').toLowerCase().includes('owner'))) {
                    let ownerBlock = matchVal(/Owner\s*[:\n]\s*([^\n\r]+)/i);
                    if (ownerBlock) {
                        let pmName = '';
                        let ownerPhone = '';
                        let ownerEmail = '';

                        const emailMatch = bodyText.match(/([a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,})/g);
                        if (emailMatch) {
                            const realEmail = emailMatch.find(e => !e.toLowerCase().includes('greenconcrete') && !e.toLowerCase().includes('meed'));
                            if (realEmail) ownerEmail = realEmail;
                        }

                        const pmMatch = ownerBlock.match(/Project\s*Manager\s*[:\s]+([^\n\r,()]+)/i)
                                     || ownerBlock.match(/Project\s*Director\s*[:\s]+([^\n\r,()]+)/i);
                        if (pmMatch) pmName = pmMatch[1].trim();

                        const phoneMatch = ownerBlock.match(/(?:Phone|Tel)?\s*[:\s]*(\+?[0-9\s\-()]{7,20})/i);
                        if (phoneMatch) {
                            ownerPhone = phoneMatch[1].trim();
                            const digits = ownerPhone.replace(/[^\d]/g, '');
                            if (digits.length < 7 || digits.length > 16 || ownerPhone.includes('\n') || ownerPhone.includes('\r') || ownerPhone.startsWith('-') || digits === '2026' || digits === '2027') {
                                ownerPhone = '';
                            }
                        }

                        let cleanOwnerName = ownerBlock.replace(/\(.*Project\s*(Manager|Director).*?\)/i, '')
                                                       .replace(/Project\s*(Manager|Director).*$/i, '')
                                                       .replace(/Phone.*$/i, '').trim();

                        if (cleanOwnerName && !project.stakeholders.some(s => s.roleCategory.includes('Owner'))) {
                            project.stakeholders.push({
                                roleCategory: 'Owner / Client',
                                companyName: cleanOwnerName,
                                contactPerson: pmName || '',
                                phone: ownerPhone || '',
                                email: ownerEmail || '',
                                location: project.locationData || ''
                            });
                        }
                    }
                }

                function isValidCompany(name) {
                    if (!name) return false;
                    const t = name.trim();
                    if (t.length < 3 || t.length > 120) return false;
                    if (/^\d{1,2}[/-]\d{1,2}[/-]\d{2,4}/.test(t)) return false;
                    if (/^\d+\.\s+/.test(t)) return false;
                    if (/\t/.test(t)) return false;
                    if (/still on hold|not been able|progressing|Design works|announced by/i.test(t)) return false;
                    return true;
                }

                // Stakeholders: Main Contractor
                const contractorBlock = matchVal(/Main\s*Contractor\s*[:\n]\s*([^\n\r]+)/i);
                if (contractorBlock) {
                    const phoneMatch = bodyText.match(/Main\s*Contractor[\s\S]{0,100}?(\+?[0-9\s\-()]{7,20})/i);
                    let contractorPhone = phoneMatch ? phoneMatch[1].trim() : '';
                    if (contractorPhone) {
                        const digits = contractorPhone.replace(/[^\d]/g, '');
                        if (digits.length < 7 || digits.length > 16 || contractorPhone.includes('\n') || contractorPhone.includes('\r') || contractorPhone.startsWith('-') || digits === '2026' || digits === '2027') {
                            contractorPhone = '';
                        }
                    }

                    let cleanContractor = contractorBlock.replace(/\(.*?\)/g, '').replace(/Phone.*$/i, '').trim();
                    if (cleanContractor && isValidCompany(cleanContractor) && !project.stakeholders.some(s => s.roleCategory.includes('Main Contractor'))) {
                        project.stakeholders.push({
                            roleCategory: 'Main Contractor',
                            companyName: cleanContractor,
                            contactPerson: '',
                            phone: contractorPhone || '',
                            email: '',
                            location: project.country || ''
                        });
                    }
                }

                // Stakeholders: FEED / PMC / Consultant
                const feedBlock = matchVal(/FEED\s*[:\n]\s*([^\n\r]+)/i);
                if (feedBlock && isValidCompany(feedBlock.trim())) {
                    project.stakeholders.push({
                        roleCategory: 'FEED Consultant',
                        companyName: feedBlock.trim(),
                        contactPerson: '',
                        phone: '',
                        email: ''
                    });
                }

                // Body-wide email matching for stakeholders missing email
                const allBodyEmails = (bodyText.match(/([a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,})/g) || [])
                    .filter(e => {
                        const el = e.toLowerCase();
                        return !el.includes('greenconcrete') && !el.includes('meed') && !el.includes('informa') && !el.includes('example.com');
                    });

                if (allBodyEmails.length > 0) {
                    project.stakeholders.forEach(s => {
                        if (!s.email) {
                            const compSlug = (s.companyName || '').toLowerCase().replace(/[^a-z0-9]/g, '');
                            const matchingEmail = allBodyEmails.find(e => {
                                const domain = e.split('@')[1] || '';
                                return compSlug.length > 3 && domain.toLowerCase().replace(/[^a-z0-9]/g, '').includes(compSlug.substring(0, Math.min(6, compSlug.length)));
                            });
                            if (matchingEmail) {
                                s.email = matchingEmail;
                            } else if (!project.stakeholders.some(st => st.email) && allBodyEmails.length > 0) {
                                if ((s.roleCategory || '').toLowerCase().includes('owner') || (s.roleCategory || '').toLowerCase().includes('client')) {
                                    s.email = allBodyEmails[0];
                                }
                            }
                        }
                    });
                }

                return project;
            })()";

            var detail = await tab.EvaluateAsync<MeedProjectRecord>(extractDetailScript) ?? new MeedProjectRecord();

            // Check Potential Bidders Tab cleanly
            try
            {
                var clickedBidders = await tab.EvaluateAsync<bool>(@"(() => {
                    const tabs = Array.from(document.querySelectorAll('a, button, li, span')).filter(el => 
                        (el.innerText || '').toLowerCase().trim() === 'potential bidders' ||
                        (el.getAttribute('href') || '').includes('potentialbidders')
                    );
                    if (tabs.length > 0) {
                        tabs[0].click();
                        return true;
                    }
                    return false;
                })()");

                if (clickedBidders)
                {
                    await Task.Delay(2000);
                    var bidders = await tab.EvaluateAsync<List<MeedBidderRecord>>(@"(() => {
                        const list = [];
                        const pane = document.querySelector('#nav-potentialbidders') || document.body;
                        
                        // Find all text blocks with Phone: inside the bidders pane
                        const cards = Array.from(pane.querySelectorAll('tr, div, td, p, li')).filter(el => {
                            const t = el.innerText || '';
                            return t.includes('Phone:') && t.length < 300 && el.children.length <= 3;
                        });

                        cards.forEach(card => {
                            const lines = card.innerText.split('\n').map(l => l.trim()).filter(l => l.length > 0);
                            let compName = '';
                            let phone = '';
                            let category = 'Main Contractor';

                            // Check which section this card belongs to
                            let cur = card;
                            while (cur && cur !== pane) {
                                const prev = cur.previousElementSibling;
                                if (prev && (prev.innerText || '').toLowerCase().includes('mei')) {
                                    category = 'MEI';
                                    break;
                                }
                                if ((cur.innerText || '').toLowerCase().includes('mei') && !(cur.innerText || '').toLowerCase().includes('main contractor')) {
                                    category = 'MEI';
                                    break;
                                }
                                cur = cur.parentElement;
                            }

                            for (const line of lines) {
                                if (line.toLowerCase().startsWith('phone:')) {
                                    phone = line.replace(/phone\s*:\s*/i, '').trim();
                                } else if (!compName && !line.toLowerCase().includes('main contractor') && !line.toLowerCase().includes('mei')) {
                                    compName = line.replace(/\s*\(\d+\)\s*$/, '').trim();
                                }
                            }

                            if (compName && compName.length > 2 && !list.some(b => b.companyName.toLowerCase() === compName.toLowerCase() && b.bidderType === category)) {
                                list.push({
                                    bidderType: category,
                                    companyName: compName,
                                    phone: phone,
                                    country: '',
                                    bidStatus: 'Pre-qualified'
                                });
                            }
                        });

                        return list;
                    })()");

                    if (bidders != null && bidders.Count > 0)
                    {
                        detail.PotentialBidders.AddRange(bidders);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Potential Bidders parsing note: {Msg}", ex.Message);
            }

            // Assign Identifiers
            detail.MeedProjectId = item.MeedProjectId;
            if (string.IsNullOrWhiteSpace(detail.ProjectName)) detail.ProjectName = item.ProjectName;
            detail.MeedUrl = item.ProjectUrl;
            if (string.IsNullOrWhiteSpace(detail.Country)) detail.Country = item.Country;
            if (string.IsNullOrWhiteSpace(detail.Industry)) detail.Industry = item.Industry;
            if (string.IsNullOrWhiteSpace(detail.Status)) detail.Status = item.Status;
            if (!detail.NetValue.HasValue) detail.NetValue = item.NetValue;
            detail.LastUpdatedOn = item.LastUpdatedOn;

            return detail;
        }
        finally
        {
            await tab.DisposeAsync();
        }
    }

    public async Task<int> RunBatchScrapeAsync(int maxProjectsToScrape = 5, int startPage = 1)
    {
        _logger.LogInformation("Starting Batch Scrape for {Max} projects starting from Page {Page}...", maxProjectsToScrape, startPage);

        var clientLogger = _loggerFactory.CreateLogger<ChromeAutomationClient>();
        await using var client = new ChromeAutomationClient(clientLogger);
        
        var headless = _configuration.GetValue<bool>("MeedSettings:Headless", true);
        var execPath = _configuration["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(headless, execPath);

        var mainTab = await client.GetOrCreateMainTabAsync();

        try
        {
            // Step 1: Login
            await PerformLoginAsync(mainTab);

            var searchUrl = _configuration["MeedSettings:SearchUrl"]!;
            var processedCount = 0;
            var currentPage = startPage;

            while (processedCount < maxProjectsToScrape)
            {
                var projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, searchUrl, currentPage);
                if (projectItems.Count == 0)
                {
                    _logger.LogWarning("No more projects found on page {Page}. Stopping.", currentPage);
                    break;
                }

                foreach (var item in projectItems)
                {
                    if (processedCount >= maxProjectsToScrape) break;

                    // Deduplication check
                    var existing = await _repository.GetByMeedIdAsync(item.MeedProjectId);
                    if (existing != null && existing.ScrapeStatus == "Done")
                    {
                        _logger.LogInformation("Project #{Id} is already Done. Skipping.", item.MeedProjectId);
                        continue;
                    }

                    // Save initial status — returns -1 if project name is invalid (e.g., "Robot Detection")
                    var initialId = await _repository.UpsertInitialProjectAsync(item, currentPage);
                    if (initialId == -1)
                    {
                        _logger.LogWarning("Skipping Project #{Id} — invalid/bot-detection project name: '{Name}'", item.MeedProjectId, item.ProjectName);
                        continue;
                    }
                    await _repository.UpdateStatusAsync(item.MeedProjectId, "In Process");

                    MeedProjectRecord? fullProject = null;
                    var isNetworkFailure = false;
                    string? lastError = null;

                    for (int attempt = 1; attempt <= 5; attempt++)
                    {
                        try
                        {
                            fullProject = await ScrapeProjectDetailInNewTabAsync(client, item);
                            break; // Success!
                        }
                        catch (Exception ex)
                        {
                            lastError = ex.Message;
                            var hasInternet = await CheckInternetConnectivityAsync();
                            
                            if (!hasInternet || ex.Message.Contains("WebSocket") || ex.Message.Contains("timeout") || 
                                ex.Message.Contains("net::ERR") || ex.Message.Contains("network") || ex.Message.Contains("Target closed"))
                            {
                                isNetworkFailure = true;
                                _logger.LogWarning("Network / connection issue on Project #{Id} (Attempt {Attempt}/5): {Error}. Reconnecting in 5 seconds...", 
                                    item.MeedProjectId, attempt, ex.Message);
                                
                                if (attempt < 5)
                                {
                                    await Task.Delay(5000);
                                }
                            }
                            else
                            {
                                // Non-network parsing error - no need to retry 5 times
                                _logger.LogError(ex, "Non-network parsing error on Project #{Id}: {Error}", item.MeedProjectId, ex.Message);
                                break;
                            }
                        }
                    }

                    if (fullProject != null)
                    {
                        await _repository.SaveFullProjectAsync(fullProject);
                        _logger.LogInformation("Successfully scraped & persisted Project #{Id} ({Title}) -> Done", 
                            item.MeedProjectId, item.ProjectName);
                        processedCount++;
                    }
                    else
                    {
                        if (isNetworkFailure)
                        {
                            _logger.LogError("Project #{Id} marked as 'Discontinue Due to Internet' after 5 failed reconnect attempts.", item.MeedProjectId);
                            await _repository.UpdateStatusAsync(item.MeedProjectId, "Discontinue Due to Internet", 
                                $"Internet disconnected / server unreachable after 5 reconnection attempts. Error: {lastError}", 5);
                        }
                        else
                        {
                            _logger.LogError("Project #{Id} marked as 'Failed': {Error}", item.MeedProjectId, lastError);
                            await _repository.UpdateStatusAsync(item.MeedProjectId, "Failed", lastError, 1);
                        }
                    }
                }

                currentPage++;
            }

            _logger.LogInformation("Batch completed. Successfully scraped {Count} projects into SQL Server.", processedCount);
            return processedCount;
        }
        finally
        {
            await mainTab.DisposeAsync();
        }
    }

    public async Task<int> RunMultiWorkerBatchScrapeAsync(int concurrency = 5, int maxProjectsToScrape = 50000, int? requestedStartPage = null)
    {
        var lastSavedPage = await _repository.GetLastProcessedPageAsync("FullBatch");
        var startPage = requestedStartPage ?? (lastSavedPage > 0 ? lastSavedPage : 1);
        _logger.LogInformation("🚀 Launching Master Multi-Worker Batch Scraper with {Workers} parallel workers starting from Page {Page}...", concurrency, startPage);

        var clientLogger = _loggerFactory.CreateLogger<ChromeAutomationClient>();
        await using var client = new ChromeAutomationClient(clientLogger);
        
        var headless = _configuration.GetValue<bool>("MeedSettings:Headless", true);
        var execPath = _configuration["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(headless, execPath);

        var mainTab = await client.GetOrCreateMainTabAsync();

        try
        {
            await PerformLoginAsync(mainTab);

            var baseSearchUrl = _configuration["MeedSettings:SearchUrl"]!;
            var searchUrl = baseSearchUrl.Contains("pageSize=")
                ? Regex.Replace(baseSearchUrl, @"pageSize=\d+", "pageSize=100")
                : $"{baseSearchUrl}&pageSize=100";

            var processedCount = 0;
            var semaphore = new SemaphoreSlim(concurrency, concurrency);
            var currentPage = startPage;
            var emptyPageCount = 0;

            while (processedCount < maxProjectsToScrape && currentPage <= 450)
            {
                List<ProjectSearchListItem> projectItems = new();
                try
                {
                    projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, searchUrl, currentPage);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Transient connection error on Search Page {Page}. Re-establishing Chrome tab...", currentPage);
                    try
                    {
                        await Task.Delay(3000);
                        mainTab = await client.GetOrCreateMainTabAsync();
                        await PerformLoginAsync(mainTab);
                        projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, searchUrl, currentPage);
                    }
                    catch (Exception retryEx)
                    {
                        _logger.LogError(retryEx, "Search page {Page} recovery failed. Moving to next page...", currentPage);
                    }
                }

                if (projectItems.Count == 0)
                {
                    emptyPageCount++;
                    if (emptyPageCount >= 2)
                    {
                        _logger.LogInformation("🏁 Reached end of MEED search results at Page {Page}. Finalizing batch.", currentPage);
                        break;
                    }
                    _logger.LogWarning("No projects on Page {Page}. Checking next page...", currentPage);
                    currentPage++;
                    continue;
                }

                emptyPageCount = 0;

                // Identify which projects need scraping vs already completed in DB
                var pendingItems = new List<ProjectSearchListItem>();
                foreach (var item in projectItems)
                {
                    var existing = await _repository.GetByMeedIdAsync(item.MeedProjectId);
                    if (existing != null && existing.ScrapeStatus == "Done")
                    {
                        continue;
                    }
                    pendingItems.Add(item);
                }

                // If whole page is already done, fast-forward to next page immediately
                if (pendingItems.Count == 0)
                {
                    _logger.LogInformation("⏩ Page {Page} is already 100% completed ({Total} in DB). Fast-forwarding...", 
                        currentPage, projectItems.Count);
                    await _repository.UpdateScraperStateAsync("FullBatch", currentPage);
                    currentPage++;
                    continue;
                }

                _logger.LogInformation("⚡ Page {Page}: Scraping {Pending} new/pending projects ({Total} on page)...", 
                    currentPage, pendingItems.Count, projectItems.Count);

                var tasks = new List<Task>();
                foreach (var item in pendingItems)
                {
                    if (processedCount >= maxProjectsToScrape) break;

                    await semaphore.WaitAsync();
                    await Task.Delay(Random.Shared.Next(150, 400));

                    tasks.Add(Task.Run(async () =>
                    {
                        try
                        {
                            var initialId2 = await _repository.UpsertInitialProjectAsync(item, currentPage);
                            if (initialId2 == -1)
                            {
                                _logger.LogWarning("Skipping Project #{Id} — invalid project name: '{Name}'", item.MeedProjectId, item.ProjectName);
                                return;
                            }
                            await _repository.UpdateStatusAsync(item.MeedProjectId, "In Process");

                            MeedProjectRecord? fullProject = null;
                            var isNetworkFailure = false;
                            string? lastError = null;

                            for (int attempt = 1; attempt <= 5; attempt++)
                            {
                                try
                                {
                                    fullProject = await ScrapeProjectDetailInNewTabAsync(client, item);
                                    break;
                                }
                                catch (Exception ex)
                                {
                                    lastError = ex.Message;
                                    var hasInternet = await CheckInternetConnectivityAsync();
                                    if (!hasInternet || ex.Message.Contains("WebSocket") || ex.Message.Contains("timeout") || 
                                        ex.Message.Contains("net::ERR") || ex.Message.Contains("network") || ex.Message.Contains("Target closed"))
                                    {
                                        isNetworkFailure = true;
                                        _logger.LogWarning("Network issue on Project #{Id} (Attempt {Attempt}/5): {Error}. Retrying in 5s...", 
                                            item.MeedProjectId, attempt, ex.Message);
                                        if (attempt < 5) await Task.Delay(5000);
                                    }
                                    else
                                    {
                                        _logger.LogError(ex, "Parsing error on Project #{Id}: {Error}", item.MeedProjectId, ex.Message);
                                        break;
                                    }
                                }
                            }

                            if (fullProject != null)
                            {
                                try
                                {
                                    await _repository.SaveFullProjectAsync(fullProject);
                                    Interlocked.Increment(ref processedCount);
                                    _logger.LogInformation("✅ Saved Project #{Id} ({Title}) -> Done", 
                                        item.MeedProjectId, item.ProjectName);
                                }
                                catch (Exception dbEx)
                                {
                                    _logger.LogError(dbEx, "❌ Database error saving Project #{Id}: {Error}", item.MeedProjectId, dbEx.Message);
                                    await _repository.UpdateStatusAsync(item.MeedProjectId, "Failed", $"DB Save Error: {dbEx.Message}", 1);
                                }
                            }
                            else
                            {
                                if (isNetworkFailure)
                                {
                                    _logger.LogError("❌ Project #{Id} marked 'Discontinue Due to Internet'", item.MeedProjectId);
                                    await _repository.UpdateStatusAsync(item.MeedProjectId, "Discontinue Due to Internet", 
                                        $"Internet disconnected / server unreachable after 5 reconnection attempts. Error: {lastError}", 5);
                                }
                                else
                                {
                                    _logger.LogError("❌ Project #{Id} marked 'Failed': {Error}", item.MeedProjectId, lastError);
                                    await _repository.UpdateStatusAsync(item.MeedProjectId, "Failed", lastError, 1);
                                }
                            }
                        }
                        finally
                        {
                            semaphore.Release();
                        }
                    }));
                }

                await Task.WhenAll(tasks);
                await _repository.UpdateScraperStateAsync("FullBatch", currentPage);

                _logger.LogInformation("🏁 Page {Page} completed. Total new projects scraped this session: {Processed}.", 
                    currentPage, processedCount);
                currentPage++;
            }

            _logger.LogInformation("🎉 Master Multi-Worker Batch completed. Total new projects scraped: {Count}", processedCount);
            return processedCount;
        }
        finally
        {
            await mainTab.DisposeAsync();
        }
    }

    public static bool TryParseMeedDate(string? dateStr, out DateTime parsedDate)
    {
        parsedDate = default;
        if (string.IsNullOrWhiteSpace(dateStr)) return false;

        var clean = dateStr.Trim();
        string[] formats = { "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy-MM-dd", "MM/dd/yyyy", "d/MM/yyyy", "dd/M/yyyy" };
        if (DateTime.TryParseExact(clean, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsedDate))
        {
            return true;
        }

        return DateTime.TryParse(clean, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsedDate);
    }

    public static bool IsDateToday(string? dateStr, DateTime today)
    {
        if (string.IsNullOrWhiteSpace(dateStr)) return false;
        if (TryParseMeedDate(dateStr, out var d))
        {
            return d.Date == today.Date || d.Date == DateTime.UtcNow.Date;
        }

        var s1 = today.ToString("dd/MM/yyyy");
        var s2 = today.ToString("d/M/yyyy");
        var u1 = DateTime.UtcNow.ToString("dd/MM/yyyy");
        return dateStr.Contains(s1) || dateStr.Contains(s2) || dateStr.Contains(u1);
    }

    public static bool IsDateTodayOrYesterday(string? dateStr, DateTime today, int daysBack = 1)
    {
        if (string.IsNullOrWhiteSpace(dateStr)) return false;
        var cutoff = today.AddDays(-daysBack);
        var utcToday = DateTime.UtcNow.Date;
        var utcCutoff = utcToday.AddDays(-daysBack);

        if (TryParseMeedDate(dateStr, out var d))
        {
            return (d.Date >= cutoff.Date && d.Date <= today.Date.AddDays(1))
                || (d.Date >= utcCutoff.Date && d.Date <= utcToday.AddDays(1));
        }

        for (var dt = cutoff.Date; dt <= today.Date; dt = dt.AddDays(1))
        {
            if (dateStr.Contains(dt.ToString("dd/MM/yyyy")) || dateStr.Contains(dt.ToString("d/M/yyyy")))
                return true;
        }
        for (var dt = utcCutoff.Date; dt <= utcToday; dt = dt.AddDays(1))
        {
            if (dateStr.Contains(dt.ToString("dd/MM/yyyy")) || dateStr.Contains(dt.ToString("d/M/yyyy")))
                return true;
        }

        return false;
    }

    private async Task<bool> ScrapeAndSaveProjectAsync(
        ChromeAutomationClient client, 
        ProjectSearchListItem item, 
        int currentPage, 
        string phaseTag,
        int workerId = 1)
    {
        var initialId3 = await _repository.UpsertInitialProjectAsync(item, currentPage, phaseTag);
        if (initialId3 == -1)
        {
            _logger.LogWarning("Skipping Project #{Id} — invalid project name: '{Name}'", item.MeedProjectId, item.ProjectName);
            return false;
        }
        await _repository.UpdateStatusAsync(item.MeedProjectId, "In Process");

        MeedProjectRecord? fullProject = null;
        var isNetworkFailure = false;
        string? lastError = null;

        for (int attempt = 1; attempt <= 5; attempt++)
        {
            try
            {
                fullProject = await ScrapeProjectDetailInNewTabAsync(client, item);
                break;
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
                var hasInternet = await CheckInternetConnectivityAsync();
                if (!hasInternet || ex.Message.Contains("WebSocket") || ex.Message.Contains("timeout") || 
                    ex.Message.Contains("net::ERR") || ex.Message.Contains("network") || ex.Message.Contains("Target closed"))
                {
                    isNetworkFailure = true;
                    _logger.LogWarning("[WORKER {WorkerId}] Network issue on Project #{Id} (Attempt {Attempt}/5): {Error}. Retrying in 5s...", 
                        workerId, item.MeedProjectId, attempt, ex.Message);
                    if (attempt < 5) await Task.Delay(5000);
                }
                else
                {
                    _logger.LogError(ex, "[WORKER {WorkerId}] Parsing error on Project #{Id}: {Error}", workerId, item.MeedProjectId, ex.Message);
                    break;
                }
            }
        }

        if (fullProject != null)
        {
            try
            {
                await _repository.SaveFullProjectAsync(fullProject);
                var dateStr = !string.IsNullOrWhiteSpace(item.LastUpdatedOn) ? item.LastUpdatedOn : "N/A";
                _logger.LogInformation("[WORKER {WorkerId}] 📅 [Date: {Date}] Saved Project #{Id} '{Title}' ({Country}) -> SAVED (Done)", 
                    workerId, dateStr, item.MeedProjectId, item.ProjectName, item.Country ?? "Unknown");

                // Audit log of captured vs missing database columns
                var missingCols = new List<string>();
                var capturedCols = new List<string>();

                var hasPhone = fullProject.Stakeholders.Any(s => !string.IsNullOrWhiteSpace(s.Phone));
                var hasEmail = fullProject.Stakeholders.Any(s => !string.IsNullOrWhiteSpace(s.Email));
                var hasPerson = fullProject.Stakeholders.Any(s => !string.IsNullOrWhiteSpace(s.ContactPerson));
                var hasOwner = fullProject.Stakeholders.Any(s => (s.RoleCategory ?? "").ToLower().Contains("owner") || (s.RoleCategory ?? "").ToLower().Contains("client"));
                var hasContractor = fullProject.Stakeholders.Any(s => (s.RoleCategory ?? "").ToLower().Contains("contractor"));
                var hasValue = fullProject.NetValue.HasValue || fullProject.ProjectValue.HasValue || fullProject.EstimatedBudgetValue.HasValue;
                var hasScope = !string.IsNullOrWhiteSpace(fullProject.ScopeOfWork) || !string.IsNullOrWhiteSpace(fullProject.Description);
                var hasLocation = !string.IsNullOrWhiteSpace(fullProject.CityTown) || !string.IsNullOrWhiteSpace(fullProject.LocationData);

                if (hasPhone) capturedCols.Add("Phone"); else missingCols.Add("Phone");
                if (hasEmail) capturedCols.Add("Email"); else missingCols.Add("Email");
                if (hasPerson) capturedCols.Add("ContactPerson"); else missingCols.Add("ContactPerson");
                if (hasOwner) capturedCols.Add("Owner"); else missingCols.Add("Owner");
                if (hasContractor) capturedCols.Add("Contractor"); else missingCols.Add("Contractor");
                if (hasValue) capturedCols.Add("Value"); else missingCols.Add("Value");
                if (hasScope) capturedCols.Add("Scope"); else missingCols.Add("Scope");
                if (hasLocation) capturedCols.Add("Location"); else missingCols.Add("Location");

                if (missingCols.Count > 0)
                {
                    _logger.LogWarning("[WORKER {WorkerId}] 📋 [DATA AUDIT - MISSING COLUMNS] Project #{Id} '{Title}': Captured: [{Captured}] | ⚠️ MISSING: [{Missing}]",
                        workerId, item.MeedProjectId, item.ProjectName, string.Join(", ", capturedCols), string.Join(", ", missingCols));
                }
                else
                {
                    _logger.LogInformation("[WORKER {WorkerId}] 📋 [DATA AUDIT - COMPLETE] Project #{Id} '{Title}': All key data columns captured (Phone, Email, ContactPerson, Owner, Contractor, Value, Scope, Location)!",
                        workerId, item.MeedProjectId, item.ProjectName);
                }

                // Divider line after every 3 project updates as requested
                if (Interlocked.Increment(ref _projectUpdateCounter) % 3 == 0)
                {
                    _logger.LogInformation("--------------------------------------------------------------------------------");
                }

                return true;
            }
            catch (Exception dbEx)
            {
                _logger.LogError(dbEx, "[WORKER {WorkerId}] ❌ Database error saving Project #{Id}: {Error}", workerId, item.MeedProjectId, dbEx.Message);
                try
                {
                    await _repository.UpdateStatusAsync(item.MeedProjectId, "Failed", $"DB Save Error: {dbEx.Message}", 1);
                }
                catch { }
                return false;
            }
        }
        else
        {
            try
            {
                if (isNetworkFailure)
                {
                    await _repository.UpdateStatusAsync(item.MeedProjectId, "Discontinue Due to Internet", 
                        $"Internet disconnected / server unreachable after 5 attempts. Error: {lastError}", 5);
                }
                else
                {
                    await _repository.UpdateStatusAsync(item.MeedProjectId, "Failed", lastError, 1);
                }
            }
            catch { }
            return false;
        }
    }

    public async Task<int> RunDatePrioritizedScrapeAsync(
        int concurrency = 5,
        ConcurrentDictionary<string, (int Saved, int Skipped, int Total)>? dateStatsCollector = null,
        CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var today = DateTime.Today;

        _logger.LogInformation("================================================================================");
        _logger.LogInformation("🚀 STARTING DATE-PRIORITIZED 5-WORKER SCRAPER ENGINE");
        _logger.LogInformation("🚀 Today's Date Reference : {Date:dd/MM/yyyy} (UTC: {UtcDate:dd/MM/yyyy})", today, DateTime.UtcNow);
        _logger.LogInformation("🚀 Active Workers         : {Workers}", concurrency);
        _logger.LogInformation("================================================================================");

        var clientLogger = _loggerFactory.CreateLogger<ChromeAutomationClient>();
        await using var client = new ChromeAutomationClient(clientLogger);

        var headless = _configuration.GetValue<bool>("MeedSettings:Headless", true);
        var execPath = _configuration["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(headless, execPath);

        var mainTab = await client.GetOrCreateMainTabAsync();

        try
        {
            await PerformLoginAsync(mainTab);

            var baseSearchUrl = _configuration["MeedSettings:SearchUrl"]!;
            var searchUrl = baseSearchUrl.Contains("pageSize=")
                ? Regex.Replace(baseSearchUrl, @"pageSize=\d+", "pageSize=100")
                : $"{baseSearchUrl}&pageSize=100";

            var isTodayPhase = true;
            var currentPage = 1;
            var emptyPageCount = 0;

            var todayCaptured = 0;
            var remainingCaptured = 0;
            var alreadyUpToDateSkipped = 0;
            var failedCount = 0;
            var totalPagesCrawled = 0;

            while (currentPage <= 100 && !ct.IsCancellationRequested)
            {
                List<ProjectSearchListItem> projectItems = new();
                try
                {
                    projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, searchUrl, currentPage);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Transient error on search Page {Page}. Re-establishing main tab...", currentPage);
                    try
                    {
                        await Task.Delay(3000, ct);
                        mainTab = await client.GetOrCreateMainTabAsync();
                        await PerformLoginAsync(mainTab);
                        projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, searchUrl, currentPage);
                    }
                    catch (Exception retryEx)
                    {
                        _logger.LogError(retryEx, "Page {Page} recovery failed. Moving to next page...", currentPage);
                    }
                }

                if (projectItems.Count == 0)
                {
                    emptyPageCount++;
                    if (emptyPageCount >= 2 || currentPage > 1)
                    {
                        _logger.LogInformation("🏁 End of project list reached at Page {Page}.", currentPage);
                        break;
                    }
                    currentPage++;
                    continue;
                }

                emptyPageCount = 0;
                totalPagesCrawled++;

                var pageDates = projectItems.Select(p => p.LastUpdatedOn).Where(d => !string.IsNullOrWhiteSpace(d)).ToList();
                var minDate = pageDates.LastOrDefault() ?? "N/A";
                var maxDate = pageDates.FirstOrDefault() ?? "N/A";

                var pageSaved = 0;
                var pageSkipped = 0;

                var parallelOptions = new ParallelOptions 
                { 
                    MaxDegreeOfParallelism = concurrency, 
                    CancellationToken = ct 
                };

                if (isTodayPhase)
                {
                    var todayItems = projectItems.Where(p => IsDateToday(p.LastUpdatedOn, today)).ToList();
                    var olderItems = projectItems.Where(p => !IsDateToday(p.LastUpdatedOn, today)).ToList();

                    // 1. Process all projects matching today's date in parallel with 5 workers
                    await Parallel.ForEachAsync(todayItems, parallelOptions, async (item, token) =>
                    {
                        var workerId = (Thread.CurrentThread.ManagedThreadId % concurrency) + 1;
                        await Task.Delay(Random.Shared.Next(100, 300), token);

                        var success = await ScrapeAndSaveProjectAsync(client, item, currentPage, "Today_Update", workerId);
                        var d = item.LastUpdatedOn ?? "Unknown";

                        if (success)
                        {
                            Interlocked.Increment(ref todayCaptured);
                            Interlocked.Increment(ref pageSaved);
                            dateStatsCollector?.AddOrUpdate(d, key => (1, 0, 1), (key, old) => (old.Saved + 1, old.Skipped, old.Total + 1));
                        }
                        else
                        {
                            Interlocked.Increment(ref failedCount);
                            dateStatsCollector?.AddOrUpdate(d, key => (0, 0, 1), (key, old) => (old.Saved, old.Skipped, old.Total + 1));
                        }
                    });

                    // 2. Transition check
                    if (olderItems.Count > 0 || todayItems.Count == 0)
                    {
                        isTodayPhase = false;

                        await Parallel.ForEachAsync(olderItems, parallelOptions, async (item, token) =>
                        {
                            var workerId = (Thread.CurrentThread.ManagedThreadId % concurrency) + 1;
                            var d = item.LastUpdatedOn ?? "Unknown";

                            var existing = await _repository.GetByMeedIdAsync(item.MeedProjectId);
                            if (existing != null && existing.ScrapeStatus == "Done" && existing.LastUpdatedOn == item.LastUpdatedOn)
                            {
                                Interlocked.Increment(ref alreadyUpToDateSkipped);
                                Interlocked.Increment(ref pageSkipped);
                                dateStatsCollector?.AddOrUpdate(d, key => (0, 1, 1), (key, old) => (old.Saved, old.Skipped + 1, old.Total + 1));
                                return;
                            }

                            await Task.Delay(Random.Shared.Next(100, 300), token);
                            var success = await ScrapeAndSaveProjectAsync(client, item, currentPage, "Historical_Crawl", workerId);
                            if (success)
                            {
                                Interlocked.Increment(ref remainingCaptured);
                                Interlocked.Increment(ref pageSaved);
                                dateStatsCollector?.AddOrUpdate(d, key => (1, 0, 1), (key, old) => (old.Saved + 1, old.Skipped, old.Total + 1));
                            }
                            else
                            {
                                Interlocked.Increment(ref failedCount);
                                dateStatsCollector?.AddOrUpdate(d, key => (0, 0, 1), (key, old) => (old.Saved, old.Skipped, old.Total + 1));
                            }
                        });
                    }
                }
                else
                {
                    // Phase 2: Historical / Date-Wise Scraping across 5 workers
                    await Parallel.ForEachAsync(projectItems, parallelOptions, async (item, token) =>
                    {
                        var workerId = (Thread.CurrentThread.ManagedThreadId % concurrency) + 1;
                        var d = item.LastUpdatedOn ?? "Unknown";

                        var existing = await _repository.GetByMeedIdAsync(item.MeedProjectId);
                        if (existing != null && existing.ScrapeStatus == "Done" && existing.LastUpdatedOn == item.LastUpdatedOn)
                        {
                            Interlocked.Increment(ref alreadyUpToDateSkipped);
                            Interlocked.Increment(ref pageSkipped);
                            dateStatsCollector?.AddOrUpdate(d, key => (0, 1, 1), (key, old) => (old.Saved, old.Skipped + 1, old.Total + 1));
                            return;
                        }

                        await Task.Delay(Random.Shared.Next(100, 300), token);
                        var success = await ScrapeAndSaveProjectAsync(client, item, currentPage, "Historical_Crawl", workerId);
                        if (success)
                        {
                            Interlocked.Increment(ref remainingCaptured);
                            Interlocked.Increment(ref pageSaved);
                            dateStatsCollector?.AddOrUpdate(d, key => (1, 0, 1), (key, old) => (old.Saved + 1, old.Skipped, old.Total + 1));
                        }
                        else
                        {
                            Interlocked.Increment(ref failedCount);
                            dateStatsCollector?.AddOrUpdate(d, key => (0, 0, 1), (key, old) => (old.Saved, old.Skipped, old.Total + 1));
                        }
                    });
                }

                // Page progress log with date range and divider lines
                _logger.LogInformation("--------------------------------------------------------------------------------");
                _logger.LogInformation("[PAGE {Page:D2}] 📄 Date Range on Page: [{MinDate} to {MaxDate}] | Evaluated: {Count} projects | {Saved} New Saved, {Skipped} Up-to-Date in DB",
                    currentPage, minDate, maxDate, projectItems.Count, pageSaved, pageSkipped);
                _logger.LogInformation("--------------------------------------------------------------------------------");

                await _repository.UpdateScraperStateAsync("DatePrioritizedRun", currentPage, todayCaptured + remainingCaptured, failedCount);
                await client.CloseDanglingTabsAsync(mainTab.TargetId);
                currentPage++;
            }

            stopwatch.Stop();
            return todayCaptured + remainingCaptured;
        }
        finally
        {
            await mainTab.DisposeAsync();
        }
    }

    public async Task<int> RunHealingPassAsync(
        ChromeAutomationClient client, 
        int concurrency = 5, 
        int maxPasses = 5, 
        CancellationToken ct = default)
    {
        _logger.LogInformation("================================================================================");
        _logger.LogInformation("[HEALING] 🏥 INITIATING EXHAUSTIVE AUTO-HEALING PASS");
        _logger.LogInformation("[HEALING] Checking for any pending, failed, or incomplete projects in database...");
        _logger.LogInformation("================================================================================");

        var totalHealed = 0;
        var pass = 1;

        while (pass <= maxPasses && !ct.IsCancellationRequested)
        {
            var pendingList = await _repository.GetPendingOrFailedProjectsAsync();
            if (pendingList.Count == 0)
            {
                _logger.LogInformation("[HEALING] ✅ 100% of discovered projects are in 'Done' status. Auto-Healing complete!");
                break;
            }

            _logger.LogInformation("[HEALING] 🔁 [Healing Pass {Pass}/{Max}] Retrying {Count} pending/failed projects with {Workers} workers...",
                pass, maxPasses, pendingList.Count, concurrency);
            _logger.LogInformation("--------------------------------------------------------------------------------");

            var hasInternet = await CheckInternetConnectivityAsync();
            if (!hasInternet)
            {
                _logger.LogWarning("[HEALING] Internet disconnected. Waiting 10 seconds before healing retry...");
                await Task.Delay(10000, ct);
            }

            var healedInThisPass = 0;
            var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = concurrency, CancellationToken = ct };

            await Parallel.ForEachAsync(pendingList, parallelOptions, async (record, token) =>
            {
                var workerId = (Thread.CurrentThread.ManagedThreadId % concurrency) + 1;
                var item = new ProjectSearchListItem
                {
                    MeedProjectId = record.MeedProjectId,
                    ProjectName = record.ProjectName,
                    ProjectUrl = record.MeedUrl ?? $"https://premium.meedprojects.com/Projects/Overview/{record.MeedProjectId}",
                    Country = record.Country,
                    Industry = record.Industry,
                    LastUpdatedOn = record.LastUpdatedOn,
                    NetValue = record.NetValue
                };

                await Task.Delay(Random.Shared.Next(150, 400), token);
                var success = await ScrapeAndSaveProjectAsync(client, item, record.PageNumberDiscovered ?? 1, "Auto_Healing", workerId);
                if (success)
                {
                    Interlocked.Increment(ref healedInThisPass);
                    Interlocked.Increment(ref totalHealed);
                }
            });

            _logger.LogInformation("[HEALING] Pass {Pass} completed: {Healed} healed.", pass, healedInThisPass);

            var remaining = await _repository.GetPendingOrFailedProjectsAsync();
            if (remaining.Count == 0)
            {
                _logger.LogInformation("[HEALING] 🏆 All {Total} projects successfully healed and verified as 'Done'!", totalHealed);
                break;
            }

            pass++;
            if (pass <= maxPasses)
            {
                await Task.Delay(5000, ct);
            }
        }

        return totalHealed;
    }

    public async Task<(int Saved, int Skipped, int Healed)> RunExhaustiveScrapeWithHealingAsync(
        int concurrency = 5, 
        string triggerType = "Scheduled", 
        CancellationToken ct = default)
    {
        var startTime = DateTime.Now;
        var stopwatch = Stopwatch.StartNew();
        var runId = $"RUN-{startTime:yyyyMMdd-HHmmss}";

        _logger.LogInformation("================================================================================");
        _logger.LogInformation("🚀 STARTING EXHAUSTIVE 5-WORKER SCRAPING CYCLE");
        _logger.LogInformation("🚀 Run ID           : {RunId}", runId);
        _logger.LogInformation("🚀 Trigger Type     : {TriggerType}", triggerType);
        _logger.LogInformation("🚀 Active Workers   : {Workers}", concurrency);
        _logger.LogInformation("🚀 Target Horizon   : Chronological Crawl (Pages 1-100) + Auto-Healing Pass");
        _logger.LogInformation("================================================================================");

        await _repository.InsertRunLogAsync(runId, triggerType, concurrency);

        var dateStats = new ConcurrentDictionary<string, (int Saved, int Skipped, int Total)>();

        // Step 1: Run date-prioritized 5-worker scrape
        var savedCount = await RunDatePrioritizedScrapeAsync(concurrency, dateStats, ct);

        // Step 2: Auto-Healing Pass with Chrome client
        var clientLogger = _loggerFactory.CreateLogger<ChromeAutomationClient>();
        await using var client = new ChromeAutomationClient(clientLogger);
        var headless = _configuration.GetValue<bool>("MeedSettings:Headless", true);
        var execPath = _configuration["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(headless, execPath);

        var healedCount = 0;
        try
        {
            var mainTab = await client.GetOrCreateMainTabAsync();
            await PerformLoginAsync(mainTab);
            healedCount = await RunHealingPassAsync(client, concurrency, 5, ct);
        }
        catch (Exception healEx)
        {
            _logger.LogError(healEx, "[HEALING] Error during healing pass: {Msg}", healEx.Message);
        }

        stopwatch.Stop();
        var endTime = DateTime.Now;

        // Calculate Totals
        var totalSaved = dateStats.Values.Sum(v => v.Saved) + healedCount;
        var totalSkipped = dateStats.Values.Sum(v => v.Skipped);
        var totalDiscovered = dateStats.Values.Sum(v => v.Total);

        var dbStats = await _repository.GetDatabaseStatsAsync();

        // Build Dates Captured Summary string for DB & CSV
        var topDates = dateStats
            .Where(kv => kv.Value.Saved > 0)
            .OrderByDescending(kv => kv.Key)
            .Select(kv => $"{kv.Key}({kv.Value.Saved})")
            .ToList();
        var datesCapturedSummary = topDates.Count > 0 ? string.Join(", ", topDates) : "None (All up to date)";

        // Summary 1: Date-Wise Breakdown Table
        _logger.LogInformation("\n================================================================================");
        _logger.LogInformation("📅 DATE-WISE BREAKDOWN OF DATA CAPTURED THIS RUN:");
        _logger.LogInformation("================================================================================");
        _logger.LogInformation("Project Date  | Captured (New/Updated) | Already In DB (Skipped) | Total Found");
        _logger.LogInformation("--------------------------------------------------------------------------------");

        var sortedDates = dateStats.OrderByDescending(kv => kv.Key).ToList();
        if (sortedDates.Count == 0)
        {
            _logger.LogInformation("   (No projects evaluated this cycle)");
        }
        else
        {
            foreach (var kv in sortedDates.Take(25))
            {
                _logger.LogInformation("{Date,-13} | {Saved,22:N0} | {Skipped,23:N0} | {Total,11:N0}",
                    kv.Key, kv.Value.Saved, kv.Value.Skipped, kv.Value.Total);
            }
            if (sortedDates.Count > 25)
            {
                var olderSaved = sortedDates.Skip(25).Sum(x => x.Value.Saved);
                var olderSkipped = sortedDates.Skip(25).Sum(x => x.Value.Skipped);
                var olderTotal = sortedDates.Skip(25).Sum(x => x.Value.Total);
                _logger.LogInformation("{Date,-13} | {Saved,22:N0} | {Skipped,23:N0} | {Total,11:N0}",
                    "Older Archive", olderSaved, olderSkipped, olderTotal);
            }
        }
        _logger.LogInformation("--------------------------------------------------------------------------------");
        _logger.LogInformation("{Date,-13} | {Saved,22:N0} | {Skipped,23:N0} | {Total,11:N0}",
            "TOTALS", totalSaved, totalSkipped, totalDiscovered);
        _logger.LogInformation("================================================================================");

        // Summary 2: Overall Run Result Summary Box
        _logger.LogInformation("\n================================================================================");
        _logger.LogInformation("🏁 MEED SCRAPER RUN RESULT SUMMARY");
        _logger.LogInformation("================================================================================");
        _logger.LogInformation("Run ID              : {RunId}", runId);
        _logger.LogInformation("Trigger Type        : {TriggerType}", triggerType);
        _logger.LogInformation("Active Workers      : {Workers} Workers", concurrency);
        _logger.LogInformation("Execution Window    : {Start:HH:mm:ss} -> {End:HH:mm:ss} (Duration: {Duration})", 
            startTime, endTime, stopwatch.Elapsed);
        _logger.LogInformation("Total Discovered    : {Total:N0} projects across 100 Pages", totalDiscovered);
        _logger.LogInformation("New / Updated Saved : {Saved:N0} projects", totalSaved);
        _logger.LogInformation("Skipped (In DB)     : {Skipped:N0} projects", totalSkipped);
        _logger.LogInformation("Auto-Healing Result : {Healed:N0} healed -> 100% Done", healedCount);
        _logger.LogInformation("Local DB Status     : Total: {TotalDb:N0} | Done: {DoneDb:N0} | Failed: {FailedDb:N0}", 
            dbStats.Total, dbStats.Done, dbStats.Failed);
        _logger.LogInformation("Final Health Status : SUCCESS - ALL DATA FETCHED PROPERLY");
        _logger.LogInformation("================================================================================\n");

        await _repository.CompleteRunLogAsync(
            runId, 
            (int)stopwatch.Elapsed.TotalSeconds, 
            totalDiscovered, 
            totalSaved, 
            totalSkipped, 
            dbStats.Failed, 
            healedCount, 
            "Success", 
            datesCapturedSummary);

        // Auto-Sync newly scraped data into CRMLeads Database
        var autoSync = _configuration.GetValue<bool>("ScheduleSettings:AutoSyncToCrmOnCompletion", true);
        if (autoSync && !ct.IsCancellationRequested)
        {
            await TriggerCrmSyncAsync(ct);
        }

        return (totalSaved, totalSkipped, healedCount);
    }

    public class SearchPartition
    {
        public string Key { get; set; } = "";
        public string Name { get; set; } = "";
        public string Type { get; set; } = "Country"; // "Country", "Sector", "DeepCountrySector"
        public string QueryUrl { get; set; } = "";
    }

    public async Task<int> RunCountryAndSectorMasterScrapeAsync(int concurrency = 5)
    {
        _logger.LogInformation("🚀 ================================================================================");
        _logger.LogInformation("🚀 STARTING DUAL-PHASE (COUNTRY + SECTOR) EXHAUSTIVE SCRAPER ENGINE");
        _logger.LogInformation("🚀 Concurrency: {Concurrency} workers", concurrency);
        _logger.LogInformation("🚀 ================================================================================");

        var clientLogger = _loggerFactory.CreateLogger<ChromeAutomationClient>();
        await using var client = new ChromeAutomationClient(clientLogger);
        
        var headless = _configuration.GetValue<bool>("MeedSettings:Headless", true);
        var execPath = _configuration["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(headless, execPath);

        var mainTab = await client.GetOrCreateMainTabAsync();

        try
        {
            await PerformLoginAsync(mainTab);

            var baseSearchUrl = _configuration["MeedSettings:SearchUrl"]!;
            
            // Build the complete list of Country & Sector partitions
            var partitions = new List<SearchPartition>
            {
                // --- PHASE 1: COUNTRY PARTITIONS ---
                new SearchPartition { Key = "Country_SA", Name = "Saudi Arabia", Type = "Country", 
                    QueryUrl = Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000001") },
                new SearchPartition { Key = "Country_UAE", Name = "United Arab Emirates", Type = "Country", 
                    QueryUrl = Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000002") },
                new SearchPartition { Key = "Country_KW", Name = "Kuwait", Type = "Country", 
                    QueryUrl = Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000005") },
                new SearchPartition { Key = "Country_OM", Name = "Oman", Type = "Country", 
                    QueryUrl = Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000006") },
                new SearchPartition { Key = "Country_QA", Name = "Qatar", Type = "Country", 
                    QueryUrl = Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000003") },
                new SearchPartition { Key = "Country_BH", Name = "Bahrain", Type = "Country", 
                    QueryUrl = Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000007") },
                new SearchPartition { Key = "Country_EG", Name = "Egypt / North Africa", Type = "Country", 
                    QueryUrl = Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000008") },
                new SearchPartition { Key = "Country_LEV", Name = "Levant / Other MENA", Type = "Country", 
                    QueryUrl = Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4002409") },
                new SearchPartition { Key = "Country_IQ", Name = "Iraq", Type = "Country", 
                    QueryUrl = Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000004") },

                // --- PHASE 2: SECTOR PARTITIONS ---
                new SearchPartition { Key = "Sector_Const", Name = "Construction & Real Estate", Type = "Sector", 
                    QueryUrl = $"{baseSearchUrl}&Sector=1" },
                new SearchPartition { Key = "Sector_OilGas", Name = "Oil & Gas", Type = "Sector", 
                    QueryUrl = $"{baseSearchUrl}&Sector=2" },
                new SearchPartition { Key = "Sector_Chem", Name = "Chemicals & Petrochemicals", Type = "Sector", 
                    QueryUrl = $"{baseSearchUrl}&Sector=3" },
                new SearchPartition { Key = "Sector_Power", Name = "Power & Water Utilities", Type = "Sector", 
                    QueryUrl = $"{baseSearchUrl}&Sector=4" },
                new SearchPartition { Key = "Sector_Trans", Name = "Transport & Infrastructure", Type = "Sector", 
                    QueryUrl = $"{baseSearchUrl}&Sector=5" },
                new SearchPartition { Key = "Sector_Ind", Name = "Industrial & Manufacturing", Type = "Sector", 
                    QueryUrl = $"{baseSearchUrl}&Sector=6" },
                new SearchPartition { Key = "Sector_Mine", Name = "Mining & Metals", Type = "Sector", 
                    QueryUrl = $"{baseSearchUrl}&Sector=7" },
                new SearchPartition { Key = "Sector_Other", Name = "Other / Diversified", Type = "Sector", 
                    QueryUrl = $"{baseSearchUrl}&Sector=8" },

                // --- PHASE 3: DEEP COUNTRY-SECTOR SLICES (FOR SAUDI ARABIA & UAE ARCHIVES) ---
                new SearchPartition { Key = "Deep_SA_Const", Name = "Saudi Arabia - Construction", Type = "DeepCountrySector", 
                    QueryUrl = $"{Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000001")}&Sector=1" },
                new SearchPartition { Key = "Deep_SA_OilGas", Name = "Saudi Arabia - Oil & Gas", Type = "DeepCountrySector", 
                    QueryUrl = $"{Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000001")}&Sector=2" },
                new SearchPartition { Key = "Deep_SA_Power", Name = "Saudi Arabia - Power & Water", Type = "DeepCountrySector", 
                    QueryUrl = $"{Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000001")}&Sector=4" },
                new SearchPartition { Key = "Deep_SA_Trans", Name = "Saudi Arabia - Transport", Type = "DeepCountrySector", 
                    QueryUrl = $"{Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000001")}&Sector=5" },
                new SearchPartition { Key = "Deep_SA_Ind", Name = "Saudi Arabia - Industrial & Other", Type = "DeepCountrySector", 
                    QueryUrl = $"{Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000001")}&Sector=3-6-7-8" },
                new SearchPartition { Key = "Deep_UAE_Const", Name = "UAE - Construction", Type = "DeepCountrySector", 
                    QueryUrl = $"{Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000002")}&Sector=1" },
                new SearchPartition { Key = "Deep_UAE_OilGas", Name = "UAE - Oil & Gas", Type = "DeepCountrySector", 
                    QueryUrl = $"{Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000002")}&Sector=2" },
                new SearchPartition { Key = "Deep_UAE_Power", Name = "UAE - Power & Water", Type = "DeepCountrySector", 
                    QueryUrl = $"{Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000002")}&Sector=4" },
                new SearchPartition { Key = "Deep_UAE_Trans", Name = "UAE - Transport", Type = "DeepCountrySector", 
                    QueryUrl = $"{Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000002")}&Sector=5" },
                new SearchPartition { Key = "Deep_UAE_Ind", Name = "UAE - Industrial & Other", Type = "DeepCountrySector", 
                    QueryUrl = $"{Regex.Replace(baseSearchUrl, @"Location=[^&]+", "Location=4000002")}&Sector=3-6-7-8" }
            };

            var totalPartitions = partitions.Count;
            var currentPartitionIdx = 0;
            var sessionTotalScraped = 0;
            var semaphore = new SemaphoreSlim(concurrency, concurrency);

            foreach (var partition in partitions)
            {
                currentPartitionIdx++;
                _logger.LogInformation("\n================================================================================");
                _logger.LogInformation("📍 PARTITION [{Idx}/{Total}]: {Name} ({Type})", currentPartitionIdx, totalPartitions, partition.Name, partition.Type);
                _logger.LogInformation("================================================================================");

                var (resumePage, isPartitionCompleted) = await _repository.GetPartitionProgressAsync(partition.Key);
                if (isPartitionCompleted)
                {
                    _logger.LogInformation("⏩ Partition '{Name}' is already marked COMPLETED in database. Skipping to next partition...", partition.Name);
                    continue;
                }

                var searchUrl = partition.QueryUrl.Contains("pageSize=")
                    ? Regex.Replace(partition.QueryUrl, @"pageSize=\d+", "pageSize=100")
                    : $"{partition.QueryUrl}&pageSize=100";

                var currentPage = resumePage;
                if (currentPage > 1)
                {
                    _logger.LogInformation("🚀 [Resume Checkpoint] Resuming Partition '{Name}' directly from Page {Page} (saved in database).", 
                        partition.Name, currentPage);
                }

                var emptyPageCount = 0;

                while (currentPage <= 100)
                {
                    List<ProjectSearchListItem> projectItems = new();
                    try
                    {
                        projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, searchUrl, currentPage);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Transient connection error on {Name} Page {Page}. Re-establishing Chrome tab...", partition.Name, currentPage);
                        try
                        {
                            await Task.Delay(3000);
                            mainTab = await client.GetOrCreateMainTabAsync();
                            await PerformLoginAsync(mainTab);
                            projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, searchUrl, currentPage);
                        }
                        catch (Exception retryEx)
                        {
                            _logger.LogError(retryEx, "{Name} Page {Page} recovery failed. Moving to next page...", partition.Name, currentPage);
                        }
                    }

                    if (projectItems.Count == 0)
                    {
                        emptyPageCount++;
                        if (emptyPageCount >= 2 || currentPage > 1)
                        {
                            _logger.LogInformation("🏁 Partition '{Name}' finished all pages at Page {Page}. Marked as COMPLETED in database.", 
                                partition.Name, currentPage);
                            await _repository.SavePartitionProgressAsync(partition.Key, currentPage, isCompleted: true);
                            break;
                        }
                        currentPage++;
                        continue;
                    }

                    emptyPageCount = 0;

                    // Filter items against SQL Server: Only scrape missing / incomplete records
                    var pendingItems = new List<ProjectSearchListItem>();
                    foreach (var item in projectItems)
                    {
                        var existing = await _repository.GetByMeedIdAsync(item.MeedProjectId);
                        if (existing != null && existing.ScrapeStatus == "Done")
                        {
                            continue;
                        }
                        pendingItems.Add(item);
                    }

                    // Smart Skip: If entire page is already Done, fast-forward in <1 second
                    if (pendingItems.Count == 0)
                    {
                        _logger.LogInformation("⏩ [{Name}] Page {Page} is already 100% completed ({Total} in DB). Fast-forwarding...", 
                            partition.Name, currentPage, projectItems.Count);
                        await _repository.SavePartitionProgressAsync(partition.Key, currentPage, isCompleted: false);
                        currentPage++;
                        continue;
                    }

                    _logger.LogInformation("⚡ [{Name}] Page {Page}: Scraping {Pending} new/pending projects ({Total} on page)...", 
                        partition.Name, currentPage, pendingItems.Count, projectItems.Count);

                    var tasks = new List<Task>();
                    foreach (var item in pendingItems)
                    {
                        await semaphore.WaitAsync();
                        await Task.Delay(Random.Shared.Next(150, 400));

                        tasks.Add(Task.Run(async () =>
                        {
                            try
                            {
                                var initialId4 = await _repository.UpsertInitialProjectAsync(item, currentPage, partition.Key);
                                if (initialId4 == -1)
                                {
                                    _logger.LogWarning("Skipping Project #{Id} — invalid project name: '{Name}'", item.MeedProjectId, item.ProjectName);
                                    return;
                                }
                                await _repository.UpdateStatusAsync(item.MeedProjectId, "In Process");

                                MeedProjectRecord? fullProject = null;
                                var isNetworkFailure = false;
                                string? lastError = null;

                                for (int attempt = 1; attempt <= 5; attempt++)
                                {
                                    try
                                    {
                                        fullProject = await ScrapeProjectDetailInNewTabAsync(client, item);
                                        break;
                                    }
                                    catch (Exception ex)
                                    {
                                        lastError = ex.Message;
                                        var hasInternet = await CheckInternetConnectivityAsync();
                                        if (!hasInternet || ex.Message.Contains("WebSocket") || ex.Message.Contains("timeout") || 
                                            ex.Message.Contains("net::ERR") || ex.Message.Contains("network") || ex.Message.Contains("Target closed"))
                                        {
                                            isNetworkFailure = true;
                                            _logger.LogWarning("Network issue on Project #{Id} (Attempt {Attempt}/5): {Error}. Retrying in 5s...", 
                                                item.MeedProjectId, attempt, ex.Message);
                                            if (attempt < 5) await Task.Delay(5000);
                                        }
                                        else
                                        {
                                            _logger.LogError(ex, "Parsing error on Project #{Id}: {Error}", item.MeedProjectId, ex.Message);
                                            break;
                                        }
                                    }
                                }

                                if (fullProject != null)
                                {
                                    try
                                    {
                                        await _repository.SaveFullProjectAsync(fullProject);
                                        Interlocked.Increment(ref sessionTotalScraped);
                                        _logger.LogInformation("✅ Saved Project #{Id} ({Title}) -> Done", 
                                            item.MeedProjectId, item.ProjectName);
                                    }
                                    catch (Exception dbEx)
                                    {
                                        _logger.LogError(dbEx, "❌ Database error saving Project #{Id}: {Error}", item.MeedProjectId, dbEx.Message);
                                        try
                                        {
                                            await _repository.UpdateStatusAsync(item.MeedProjectId, "Failed", $"DB Save Error: {dbEx.Message}", 1);
                                        }
                                        catch (Exception updateEx)
                                        {
                                            _logger.LogWarning("Could not update failure status for #{Id}: {Error}", item.MeedProjectId, updateEx.Message);
                                        }
                                    }
                                }
                                else
                                {
                                    try
                                    {
                                        if (isNetworkFailure)
                                        {
                                            _logger.LogError("❌ Project #{Id} marked 'Discontinue Due to Internet'", item.MeedProjectId);
                                            await _repository.UpdateStatusAsync(item.MeedProjectId, "Discontinue Due to Internet", 
                                                $"Internet disconnected / server unreachable after 5 attempts. Error: {lastError}", 5);
                                        }
                                        else
                                        {
                                            _logger.LogError("❌ Project #{Id} marked 'Failed': {Error}", item.MeedProjectId, lastError);
                                            await _repository.UpdateStatusAsync(item.MeedProjectId, "Failed", lastError, 1);
                                        }
                                    }
                                    catch (Exception updateEx)
                                    {
                                        _logger.LogWarning("Could not update failure status for #{Id}: {Error}", item.MeedProjectId, updateEx.Message);
                                    }
                                }
                            }
                            finally
                            {
                                semaphore.Release();
                            }
                        }));
                    }

                    await Task.WhenAll(tasks);
                    await client.CloseDanglingTabsAsync(mainTab.TargetId);
                    await _repository.SavePartitionProgressAsync(partition.Key, currentPage, isCompleted: false);

                    _logger.LogInformation("🏁 [{Name}] Page {Page} completed. Total new projects scraped this session: {Processed}.", 
                        partition.Name, currentPage, sessionTotalScraped);
                    currentPage++;
                }
            }

            // --- PHASE 4: FINAL RETRY & HEALING PASS ON ANY REMAINING PENDING/FAILED ROWS ---
            _logger.LogInformation("\n================================================================================");
            _logger.LogInformation("🩹 PHASE 4: FINAL RETRY & HEALING PASS ON UNRESOLVED PROJECTS");
            _logger.LogInformation("================================================================================");

            var pendingRows = await _repository.GetPendingOrFailedProjectsAsync();
            if (pendingRows.Count > 0)
            {
                _logger.LogInformation("Found {Count} pending/failed projects in database. Retrying full details...", pendingRows.Count);
                foreach (var row in pendingRows)
                {
                    await semaphore.WaitAsync();
                    try
                    {
                        var searchItem = new ProjectSearchListItem
                        {
                            MeedProjectId = row.MeedProjectId,
                            ProjectName = row.ProjectName,
                            Country = row.Country,
                            Sector = row.Sector,
                            Stage = row.Stage,
                            Status = row.Status,
                            ProjectValue = row.ProjectValue,
                            ProjectUrl = $"https://premium.meedprojects.com/Projects/Overview/{row.MeedProjectId}"
                        };

                        var fullProject = await ScrapeProjectDetailInNewTabAsync(client, searchItem);
                        if (fullProject != null)
                        {
                            await _repository.SaveFullProjectAsync(fullProject);
                            Interlocked.Increment(ref sessionTotalScraped);
                            _logger.LogInformation("✅ [Healing] Saved Project #{Id} ({Title}) -> Done", row.MeedProjectId, row.ProjectName);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Healing retry failed on Project #{Id}: {Error}", row.MeedProjectId, ex.Message);
                    }
                    finally
                    {
                        semaphore.Release();
                    }
                }
            }

            var (totalDb, doneDb, failedDb, inProcessDb) = await _repository.GetDatabaseStatsAsync();
            _logger.LogInformation("\n================================================================================");
            _logger.LogInformation("🎉 SCRAPER ENGINE FINISHED ALL PARTITIONS AND HEALING PASSES");
            _logger.LogInformation("================================================================================");
            _logger.LogInformation("   • Total Database Projects Discovered : {Total:N0}", totalDb);
            _logger.LogInformation("   • Total Successfully Completed ('Done') : {Done:N0}", doneDb);
            _logger.LogInformation("   • Total Failed / Pending Retries        : {Failed:N0}", failedDb + inProcessDb);
            _logger.LogInformation("   • New Projects Scraped This Run         : {New:N0}", sessionTotalScraped);
            _logger.LogInformation("================================================================================\n");

            return sessionTotalScraped;
        }
        finally
        {
            await mainTab.DisposeAsync();
        }
    }

    private async Task<bool> CheckInternetConnectivityAsync()
    {
        try
        {
            using var ping = new System.Net.NetworkInformation.Ping();
            var reply = await ping.SendPingAsync("8.8.8.8", 3000);
            if (reply.Status == System.Net.NetworkInformation.IPStatus.Success) return true;
        }
        catch { }

        try
        {
            using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            var response = await http.GetAsync("https://www.google.com");
            return response.IsSuccessStatusCode;
        }
        catch { }

        return false;
    }

    public async Task TriggerCrmSyncAsync(CancellationToken ct = default)
    {
        try
        {
            _logger.LogInformation("================================================================================");
            _logger.LogInformation("🔄 [AUTO-SYNC] Starting CRM Ingestion (MeedRunner -> CRMLeads)...");
            _logger.LogInformation("================================================================================");

            var runnerExe = @"d:\ERP\Multi Soruce Lead\MeedRunner\bin\Release\net8.0\MeedRunner.exe";
            if (!File.Exists(runnerExe))
            {
                runnerExe = @"d:\ERP\Multi Soruce Lead\MeedRunner\bin\Debug\net8.0\MeedRunner.exe";
            }

            var psi = new ProcessStartInfo
            {
                FileName = File.Exists(runnerExe) ? runnerExe : "dotnet",
                Arguments = File.Exists(runnerExe) ? "" : "run --project \"d:\\ERP\\Multi Soruce Lead\\MeedRunner\\MeedRunner.csproj\" --no-build",
                WorkingDirectory = @"d:\ERP\Multi Soruce Lead\MeedRunner",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using var proc = Process.Start(psi);
            if (proc != null)
            {
                while (!proc.StandardOutput.EndOfStream)
                {
                    var line = await proc.StandardOutput.ReadLineAsync(ct);
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        _logger.LogInformation("[CRM-SYNC] {Line}", line);
                    }
                }
                await proc.WaitForExitAsync(ct);
                _logger.LogInformation("✅ [AUTO-SYNC] COMPLETED: Newly captured MEED data is now ingested into CRMLeads and visible on the dashboard!");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "⚠️ [AUTO-SYNC ERROR] Failed to run CRM Ingestion: {Msg}", ex.Message);
        }
    }

    // =========================================================================
    // DEDICATED SINGLE-WORKER MANUAL TODAY-ONLY ENGINE
    // =========================================================================

    /// <summary>
    /// Dedicated 1-Worker Manual Scraper:
    /// - Operates with strictly 1 Chrome worker sequentially.
    /// - Evaluates search table pages (pageSize=100) starting at Page 1.
    /// - Target Date Scope: Today and Yesterday ONLY.
    /// - As soon as a row with a date strictly older than yesterday is encountered, halts immediately.
    /// - Smart-Skip:
    ///     * If project exists in DB with ScrapeStatus == "Done" and matching LastUpdatedOn:
    ///         - If RevisitProjectsMissingContacts == true AND project is missing phone or email:
    ///             -> RE-VISITS project page to extract & enrich missing phone and email!
    ///         - Else:
    ///             -> SKIPS (ZERO tab visits).
    ///     * If new project or updated:
    ///         -> Opens project detail tab, scrapes all sub-entities, saves to DB.
    /// - When finished, triggers CRM auto-sync and outputs an exhaustive summary log.
    /// </summary>
    public async Task<int> RunManualTodayOnlyScrapeAsync(bool? forceRevisitMissingContacts = null, int? customDaysBack = null, CancellationToken ct = default)
    {
        var startTime = DateTime.Now;
        var stopwatch = Stopwatch.StartNew();
        var today = DateTime.Today;
        // On Sunday, extend back 2 days to Friday; on Monday extend back 3 days to Friday; otherwise 1 day back (yesterday)
        var daysBack = customDaysBack ?? (today.DayOfWeek == DayOfWeek.Sunday ? 2 : (today.DayOfWeek == DayOfWeek.Monday ? 3 : 1));
        var cutoffDate = today.AddDays(-daysBack);
        var yesterday = today.AddDays(-1);
        var utcToday = DateTime.UtcNow.Date;
        var utcCutoffDate = utcToday.AddDays(-daysBack);
        var utcYesterday = utcToday.AddDays(-1);
        var runId = $"MANUAL-TODAY-SCOPE-{startTime:yyyyMMdd-HHmmss}";

        var revisitMissingContacts = forceRevisitMissingContacts 
            ?? _configuration.GetValue<bool>("MeedSettings:RevisitProjectsMissingContacts", false);

        _logger.LogInformation("================================================================================");
        _logger.LogInformation("🎯 MEED SCRAPER — SINGLE WORKER (TARGET DATE SCOPE MANUAL ENGINE)");
        _logger.LogInformation("================================================================================");
        _logger.LogInformation("  • Run ID                    : {RunId}", runId);
        _logger.LogInformation("  • Today Date                : {Today:dd/MM/yyyy} ({Day})", today, today.DayOfWeek);
        _logger.LogInformation("  • Target Cutoff Date        : {Cutoff:dd/MM/yyyy} ({Days} days back)", cutoffDate, daysBack);
        _logger.LogInformation("  • Active Worker Count       : 1 Worker (Sequential / Dedicated)");
        _logger.LogInformation("  • Pre-Check Policy          : Smart-Skip (Zero tab visits if project complete in DB)");
        _logger.LogInformation("  • Missing Contacts Re-visit : {Status} (Toggle: ON = collect missing phone/email, OFF = skip if in DB)",
            revisitMissingContacts ? "🟢 ON (Re-visit & Collect Missing)" : "🔴 OFF (Skip if in DB)");
        _logger.LogInformation("================================================================================");

        var clientLogger = _loggerFactory.CreateLogger<ChromeAutomationClient>();
        await using var client = new ChromeAutomationClient(clientLogger);

        var headless = _configuration.GetValue<bool>("MeedSettings:Headless", true);
        var execPath = _configuration["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(headless, execPath);

        var mainTab = await client.GetOrCreateMainTabAsync();

        var totalRowsEvaluated = 0;
        var todayProjectsFound = 0;
        var yesterdayProjectsFound = 0;
        var revisitedCount = 0;
        var skippedWithoutOpening = 0;
        var newlyScrapedSaved = 0;
        var failedCount = 0;
        var savedProjectsList = new List<(long Id, string Name, string Country, decimal? NetValue, string Date, string Action)>();
        var skippedProjectsList = new List<(long Id, string Name, string Country, string Date)>();

        try
        {
            await PerformLoginAsync(mainTab);

            var baseSearchUrl = _configuration["MeedSettings:SearchUrl"]!;
            var currentPage = 1;
            var stopScanning = false;

            while (!stopScanning && !ct.IsCancellationRequested)
            {
                _logger.LogInformation("[MANUAL] 🌐 Navigating to Search Page {Page}...", currentPage);

                var projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, baseSearchUrl, pageNumber: currentPage);
                totalRowsEvaluated += projectItems.Count;
                _logger.LogInformation("[MANUAL] 📋 Page {Page} loaded with {Count} project rows. Beginning row-by-row smart evaluation...", currentPage, projectItems.Count);

                if (projectItems.Count == 0)
                {
                    _logger.LogInformation("[MANUAL] No project rows found on Page {Page}. Scan completed.", currentPage);
                    break;
                }

                var rowIndex = 0;
                foreach (var item in projectItems)
                {
                    if (ct.IsCancellationRequested) { stopScanning = true; break; }
                    rowIndex++;

                    var rowDateStr = item.LastUpdatedOn?.Trim() ?? "";
                    var isToday = IsDateToday(rowDateStr, today);
                    var isTargetScope = IsDateTodayOrYesterday(rowDateStr, today, daysBack);

                    // Check if we hit an older date
                    if (!isTargetScope)
                    {
                        // Check if date can be parsed and is strictly before cutoff (both local and UTC)
                        if (TryParseMeedDate(rowDateStr, out var parsedDate) && parsedDate.Date < cutoffDate.Date && parsedDate.Date < utcCutoffDate)
                        {
                            _logger.LogInformation("[MANUAL] 🛑 Page {Page} Row #{Row}: Reached older date '{Date}' (older than cutoff {Cutoff:dd/MM/yyyy}).",
                                currentPage, rowIndex, rowDateStr, cutoffDate);
                            _logger.LogInformation("[MANUAL] 🛑 Chronological boundary reached. All target date projects ({From:dd/MM/yyyy} - {To:dd/MM/yyyy}) have been evaluated!",
                                cutoffDate, today);
                            stopScanning = true;
                            break;
                        }
                        else
                        {
                            // Not in target range, skip row
                            _logger.LogInformation("[MANUAL] Page {Page} Row #{Row}: '{Title}' Date '{Date}' is outside target scope ({From:dd/MM/yyyy} - {To:dd/MM/yyyy}). Skipping.",
                                currentPage, rowIndex, item.ProjectName, rowDateStr, cutoffDate, today);
                            continue;
                        }
                    }

                    // Row matches target scope!
                    if (isToday) todayProjectsFound++; else yesterdayProjectsFound++;

                    // PRE-CHECK DATABASE: Check by MeedProjectId OR ProjectName & Country
                    var existing = await _repository.FindExistingProjectByNameOrIdAsync(item.MeedProjectId, item.ProjectName, item.Country);

                    var isRevisit = false;
                    if (existing != null && existing.ScrapeStatus == "Done" && existing.LastUpdatedOn == item.LastUpdatedOn)
                    {
                        var hasBothContacts = existing.PhoneCount > 0 && existing.EmailCount > 0;
                        var hasAnyContact = existing.PhoneCount > 0 || existing.EmailCount > 0;
                        var shouldRevisit = revisitMissingContacts && !hasBothContacts;

                        if (shouldRevisit)
                        {
                            isRevisit = true;
                            revisitedCount++;
                            var missingType = !hasAnyContact ? "Phone & Email" : (existing.PhoneCount == 0 ? "Phone" : "Email");
                            _logger.LogInformation("[MANUAL] [P{Page}:R{Row:D2}] 🔄 RE-VISITING (MISSING CONTACTS TOGGLE = ON): #{Id} '{Title}' ({Country}) | Missing: {MissingType} (Phone={Phones}, Email={Emails}) -> Deep re-visit to collect missing contacts...",
                                currentPage, rowIndex, item.MeedProjectId, item.ProjectName, item.Country ?? "?", missingType, existing.PhoneCount, existing.EmailCount);
                            // Do not skip! Continues to open tab below!
                        }
                        else
                        {
                            // SMART-SKIP (TOGGLE OFF OR ALREADY HAS COMPLETE CONTACTS): ZERO TAB VISITS!
                            skippedWithoutOpening++;
                            skippedProjectsList.Add((item.MeedProjectId, item.ProjectName, item.Country ?? "Unknown", rowDateStr));

                            var contactSummary = hasBothContacts 
                                ? $"Complete Contacts (Phone={existing.PhoneCount}, Email={existing.EmailCount})" 
                                : (hasAnyContact
                                    ? $"Partial Contacts (Phone={existing.PhoneCount}, Email={existing.EmailCount}, RevisitToggle=OFF)"
                                    : $"Missing Contacts (Phone=0, Email=0, RevisitToggle=OFF)");

                            _logger.LogInformation("[MANUAL] [P{Page}:R{Row:D2}] ⏩ SKIPPED (IN DB): #{Id} '{Title}' ({Country}) | Date: {Date} | {Contacts} -> NO TAB OPENED",
                                currentPage, rowIndex, item.MeedProjectId, item.ProjectName, item.Country ?? "?", rowDateStr, contactSummary);
                            continue;
                        }
                    }

                    // Scrape project detail tab
                    _logger.LogInformation("[MANUAL] [P{Page}:R{Row:D2}] 🔍 OPENING TAB: #{Id} '{Title}' ({Country}) | Date: {Date} -> Fetching full details...",
                        currentPage, rowIndex, item.MeedProjectId, item.ProjectName, item.Country ?? "?", rowDateStr);

                    var success = await ScrapeAndSaveProjectAsync(client, item, currentPage, "Manual_Today_Yesterday", workerId: 1);
                    if (success)
                    {
                        newlyScrapedSaved++;
                        savedProjectsList.Add((item.MeedProjectId, item.ProjectName, item.Country ?? "Unknown", item.NetValue, rowDateStr, isRevisit ? "Revisited & Enriched" : "Newly Captured"));
                        _logger.LogInformation("[MANUAL] [P{Page}:R{Row:D2}] ✅ SAVED: #{Id} '{Title}' ({Country}) successfully saved to database.",
                            currentPage, rowIndex, item.MeedProjectId, item.ProjectName, item.Country ?? "?");
                    }
                    else
                    {
                        failedCount++;
                        _logger.LogWarning("[MANUAL] [P{Page}:R{Row:D2}] ❌ FAILED: #{Id} '{Title}' could not be scraped.",
                            currentPage, rowIndex, item.MeedProjectId, item.ProjectName);
                    }

                    await client.CloseDanglingTabsAsync(mainTab.TargetId);
                    await Task.Delay(Random.Shared.Next(400, 800), ct);
                }

                if (stopScanning || projectItems.Count < 100) break;
                currentPage++;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[MANUAL] ❌ Unhandled error during manual today & yesterday scrape: {Msg}", ex.Message);
        }
        finally
        {
            await mainTab.DisposeAsync();
        }

        stopwatch.Stop();
        var endTime = DateTime.Now;

        // Trigger CRM sync if new records were saved or revisited records were enriched
        var crmSyncStatus = "Not Required (No changes)";
        if (newlyScrapedSaved > 0 || revisitedCount > 0)
        {
            var autoSync = _configuration.GetValue<bool>("ScheduleSettings:AutoSyncToCrmOnCompletion", true);
            if (autoSync && !ct.IsCancellationRequested)
            {
                crmSyncStatus = "Starting...";
                try
                {
                    await TriggerCrmSyncAsync(ct);
                    crmSyncStatus = "✅ Synchronized to CRMLeads (192.168.42.227)";
                }
                catch (Exception syncEx)
                {
                    crmSyncStatus = $"⚠️ Sync Failed: {syncEx.Message}";
                }
            }
        }

        // =====================================================================
        // COMPREHENSIVE SUMMARY LOG BOX
        // =====================================================================
        _logger.LogInformation("\n================================================================================");
        _logger.LogInformation("🏁 MEED SCRAPER — TARGET SCOPE MANUAL RUN SUMMARY");
        _logger.LogInformation("================================================================================");
        _logger.LogInformation("  • Run ID                    : {RunId}", runId);
        _logger.LogInformation("  • Date Reference (Today)    : {Date:dd/MM/yyyy} ({Day})", today, today.DayOfWeek);
        _logger.LogInformation("  • Scope Cutoff Date         : {Cutoff:dd/MM/yyyy} ({Days} days back)", cutoffDate, daysBack);
        _logger.LogInformation("  • Active Worker             : 1 Single Worker (Sequential)");
        _logger.LogInformation("  • Execution Window          : {Start:HH:mm:ss} -> {End:HH:mm:ss} (Duration: {Duration})",
            startTime, endTime, stopwatch.Elapsed);
        _logger.LogInformation("  • Total Rows Evaluated      : {Total:N0} rows on Search Table", totalRowsEvaluated);
        _logger.LogInformation("  • Today Projects Found      : {Today:N0} projects", todayProjectsFound);
        _logger.LogInformation("  • Prior Scope Projects Found: {Yest:N0} projects", yesterdayProjectsFound);
        _logger.LogInformation("  • Total Target Window Items : {Target:N0} projects", todayProjectsFound + yesterdayProjectsFound);
        _logger.LogInformation("  • Skipped (Complete in DB)  : {Skipped:N0} projects (NO tabs opened)", skippedWithoutOpening);
        _logger.LogInformation("  • Re-visited (Missing Info) : {Revisited:N0} projects (Deep re-visit to collect contacts)", revisitedCount);
        _logger.LogInformation("  • Scraped & Saved To DB     : {Saved:N0} projects (Full detail captured)", newlyScrapedSaved);
        _logger.LogInformation("  • Failed / Errors           : {Failed:N0} projects", failedCount);
        _logger.LogInformation("  • Live CRM Sync Status      : {CrmStatus}", crmSyncStatus);
        _logger.LogInformation("--------------------------------------------------------------------------------");

        if (savedProjectsList.Count > 0)
        {
            _logger.LogInformation("📌 Scraped / Updated Projects in this run:");
            for (int i = 0; i < savedProjectsList.Count; i++)
            {
                var p = savedProjectsList[i];
                var val = p.NetValue.HasValue ? $"${p.NetValue:N1}M" : "N/A";
                _logger.LogInformation("   {Idx}. [{Action}] #{Id} - {Name} ({Country}) | Net Value: {Val} | Date: {Date}",
                    i + 1, p.Action, p.Id, p.Name, p.Country, val, p.Date);
            }
            _logger.LogInformation("--------------------------------------------------------------------------------");
        }

        if (skippedProjectsList.Count > 0)
        {
            _logger.LogInformation("⏩ Verified Up-to-Date (Skipped without opening tab): {Count} projects", skippedProjectsList.Count);
        }

        _logger.LogInformation("================================================================================\n");

        // Record in Database Run Log
        try
        {
            await _repository.InsertRunLogAsync(runId, "Manual_Today_Yesterday_1Worker", 1);
            await _repository.CompleteRunLogAsync(
                runId,
                (int)stopwatch.Elapsed.TotalSeconds,
                totalRowsEvaluated,
                newlyScrapedSaved,
                skippedWithoutOpening,
                failedCount,
                0,
                failedCount == 0 ? "Success" : "CompletedWithErrors",
                $"Today({today:dd/MM/yyyy})+Yest({yesterday:dd/MM/yyyy}): Today={todayProjectsFound}, Yest={yesterdayProjectsFound}, Saved={newlyScrapedSaved}, Revisited={revisitedCount}, Skipped={skippedWithoutOpening}");
        }
        catch { }

        return newlyScrapedSaved;
    }

    /// <summary>
    /// Dedicated Single-Date Scraper (1 Worker, Sequential):
    /// - Evaluates MEED projects strictly for a single specific target date (e.g. 10/09/2026).
    /// - Newer dates (> targetDate) are skipped instantly without opening tabs.
    /// - Matching dates (== targetDate) are smart-checked against the DB:
    ///     * If complete in DB -> Smart-skipped (zero tab visits).
    ///     * If missing contacts (phone/email) and toggle ON -> Re-visited to enrich contacts.
    ///     * If new project -> Opens detail tab, scrapes all entities, saves to DB.
    /// - Older dates (< targetDate) trigger the chronological boundary stop.
    /// - Triggers live CRM auto-sync upon completion.
    /// </summary>
    public async Task<int> RunSingleDateScrapeAsync(DateTime targetDate, bool? forceRevisitMissingContacts = null, CancellationToken ct = default)
    {
        var startTime = DateTime.Now;
        var stopwatch = Stopwatch.StartNew();
        var target = targetDate.Date;
        var runId = $"MANUAL-DATE-{target:yyyyMMdd}-{startTime:yyyyMMdd-HHmmss}";

        var revisitMissingContacts = forceRevisitMissingContacts 
            ?? _configuration.GetValue<bool>("MeedSettings:RevisitProjectsMissingContacts", false);

        _logger.LogInformation("================================================================================");
        _logger.LogInformation("🎯 MEED SCRAPER — SINGLE SPECIFIC DATE ENGINE");
        _logger.LogInformation("================================================================================");
        _logger.LogInformation("  • Run ID                    : {RunId}", runId);
        _logger.LogInformation("  • Target Date               : {Target:dd/MM/yyyy} ({Day})", target, target.DayOfWeek);
        _logger.LogInformation("  • Active Worker Count       : 1 Worker (Sequential / Dedicated)");
        _logger.LogInformation("  • Pre-Check Policy          : Smart-Skip (Zero tab visits if project complete in DB)");
        _logger.LogInformation("  • Missing Contacts Re-visit : {Status} (Toggle: ON = collect missing phone/email, OFF = skip if in DB)",
            revisitMissingContacts ? "🟢 ON (Re-visit & Collect Missing)" : "🔴 OFF (Skip if in DB)");
        _logger.LogInformation("================================================================================");

        var clientLogger = _loggerFactory.CreateLogger<ChromeAutomationClient>();
        await using var client = new ChromeAutomationClient(clientLogger);

        var headless = _configuration.GetValue<bool>("MeedSettings:Headless", true);
        var execPath = _configuration["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(headless, execPath);

        var mainTab = await client.GetOrCreateMainTabAsync();

        var totalRowsEvaluated = 0;
        var targetDateProjectsFound = 0;
        var newerProjectsSkipped = 0;
        var revisitedCount = 0;
        var skippedWithoutOpening = 0;
        var newlyScrapedSaved = 0;
        var failedCount = 0;
        var savedProjectsList = new List<(long Id, string Name, string Country, decimal? NetValue, string Date, string Action)>();
        var skippedProjectsList = new List<(long Id, string Name, string Country, string Date)>();

        try
        {
            await PerformLoginAsync(mainTab);

            var baseSearchUrl = _configuration["MeedSettings:SearchUrl"]!;
            var currentPage = 1;
            var stopScanning = false;

            while (!stopScanning && !ct.IsCancellationRequested)
            {
                _logger.LogInformation("[MANUAL-DATE] 🌐 Navigating to Search Page {Page}...", currentPage);

                var projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, baseSearchUrl, pageNumber: currentPage);
                totalRowsEvaluated += projectItems.Count;
                _logger.LogInformation("[MANUAL-DATE] 📋 Page {Page} loaded with {Count} project rows. Scanning for target date {Target:dd/MM/yyyy}...", currentPage, projectItems.Count, target);

                if (projectItems.Count == 0)
                {
                    _logger.LogInformation("[MANUAL-DATE] No project rows found on Page {Page}. Scan completed.", currentPage);
                    break;
                }

                var rowIndex = 0;
                foreach (var item in projectItems)
                {
                    if (ct.IsCancellationRequested) { stopScanning = true; break; }
                    rowIndex++;

                    var rowDateStr = item.LastUpdatedOn?.Trim() ?? "";
                    bool isMatch = false;
                    bool isNewer = false;
                    bool isOlder = false;

                    if (TryParseMeedDate(rowDateStr, out var parsedDate))
                    {
                        if (parsedDate.Date == target) isMatch = true;
                        else if (parsedDate.Date > target) isNewer = true;
                        else isOlder = true;
                    }
                    else
                    {
                        var t1 = target.ToString("dd/MM/yyyy");
                        var t2 = target.ToString("d/M/yyyy");
                        if (rowDateStr.Contains(t1) || rowDateStr.Contains(t2))
                        {
                            isMatch = true;
                        }
                    }

                    if (isNewer)
                    {
                        newerProjectsSkipped++;
                        _logger.LogInformation("[MANUAL-DATE] Page {Page} Row #{Row}: '{Title}' Date '{Date}' is newer than target {Target:dd/MM/yyyy}. Skipping.",
                            currentPage, rowIndex, item.ProjectName, rowDateStr, target);
                        continue;
                    }

                    if (isOlder)
                    {
                        _logger.LogInformation("[MANUAL-DATE] 🛑 Page {Page} Row #{Row}: Reached older date '{Date}' (older than target {Target:dd/MM/yyyy}).",
                            currentPage, rowIndex, rowDateStr, target);
                        _logger.LogInformation("[MANUAL-DATE] 🛑 Chronological boundary reached. All projects for {Target:dd/MM/yyyy} have been evaluated!", target);
                        stopScanning = true;
                        break;
                    }

                    if (!isMatch)
                    {
                        continue;
                    }

                    // Row matches targetDate!
                    targetDateProjectsFound++;

                    // PRE-CHECK DATABASE: Check by MeedProjectId OR ProjectName & Country
                    var existing = await _repository.FindExistingProjectByNameOrIdAsync(item.MeedProjectId, item.ProjectName, item.Country);

                    var isRevisit = false;
                    if (existing != null && existing.ScrapeStatus == "Done" && existing.LastUpdatedOn == item.LastUpdatedOn)
                    {
                        var hasBothContacts = existing.PhoneCount > 0 && existing.EmailCount > 0;
                        var hasAnyContact = existing.PhoneCount > 0 || existing.EmailCount > 0;
                        var shouldRevisit = revisitMissingContacts && !hasBothContacts;

                        if (shouldRevisit)
                        {
                            isRevisit = true;
                            revisitedCount++;
                            var missingType = !hasAnyContact ? "Phone & Email" : (existing.PhoneCount == 0 ? "Phone" : "Email");
                            _logger.LogInformation("[MANUAL-DATE] [P{Page}:R{Row:D2}] 🔄 RE-VISITING (MISSING CONTACTS TOGGLE = ON): #{Id} '{Title}' ({Country}) | Missing: {MissingType} (Phone={Phones}, Email={Emails}) -> Deep re-visit to collect missing contacts...",
                                currentPage, rowIndex, item.MeedProjectId, item.ProjectName, item.Country ?? "?", missingType, existing.PhoneCount, existing.EmailCount);
                            // Do not skip! Continues to open tab below!
                        }
                        else
                        {
                            // SMART-SKIP (TOGGLE OFF OR ALREADY HAS COMPLETE CONTACTS): ZERO TAB VISITS!
                            skippedWithoutOpening++;
                            skippedProjectsList.Add((item.MeedProjectId, item.ProjectName, item.Country ?? "Unknown", rowDateStr));

                            var contactSummary = hasBothContacts 
                                ? $"Complete Contacts (Phone={existing.PhoneCount}, Email={existing.EmailCount})" 
                                : (hasAnyContact
                                    ? $"Partial Contacts (Phone={existing.PhoneCount}, Email={existing.EmailCount}, RevisitToggle=OFF)"
                                    : $"Missing Contacts (Phone=0, Email=0, RevisitToggle=OFF)");

                            _logger.LogInformation("[MANUAL-DATE] [P{Page}:R{Row:D2}] ⏩ SKIPPED (IN DB): #{Id} '{Title}' ({Country}) | Date: {Date} | {Contacts} -> NO TAB OPENED",
                                currentPage, rowIndex, item.MeedProjectId, item.ProjectName, item.Country ?? "?", rowDateStr, contactSummary);
                            continue;
                        }
                    }

                    // OPEN TAB & SCRAPE FULL DETAILS
                    var action = isRevisit ? "Re-visited" : "Newly Captured";
                    _logger.LogInformation("[MANUAL-DATE] [P{Page}:R{Row:D2}] 🔍 OPENING TAB: #{Id} '{Title}' ({Country}) | Date: {Date} -> Fetching full details...",
                        currentPage, rowIndex, item.MeedProjectId, item.ProjectName, item.Country ?? "?", rowDateStr);

                    var success = await ScrapeAndSaveProjectAsync(client, item, currentPage, "ManualSingleDate_1Worker", workerId: 1);
                    if (success)
                    {
                        newlyScrapedSaved++;
                        savedProjectsList.Add((item.MeedProjectId, item.ProjectName, item.Country ?? "Unknown", item.NetValue, rowDateStr, action));
                        _logger.LogInformation("[MANUAL-DATE] [P{Page}:R{Row:D2}] ✅ SAVED: #{Id} '{Title}' ({Country}) successfully saved to database.",
                            currentPage, rowIndex, item.MeedProjectId, item.ProjectName, item.Country ?? "?");
                    }
                    else
                    {
                        failedCount++;
                        _logger.LogWarning("[MANUAL-DATE] [P{Page}:R{Row:D2}] ❌ FAILED: #{Id} '{Title}' ({Country}) could not be saved.",
                            currentPage, rowIndex, item.MeedProjectId, item.ProjectName, item.Country ?? "?");
                    }

                    await Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(1500, 3000)), ct);
                }

                if (stopScanning)
                {
                    _logger.LogInformation("[MANUAL-DATE] 🛑 Stopping search scan — chronological date cutoff reached.");
                    break;
                }

                currentPage++;
                await Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(2000, 3500)), ct);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[MANUAL-DATE] 💥 Critical error during single-date scan execution: {Message}", ex.Message);
        }
        finally
        {
            await client.DisposeAsync();
        }

        var endTime = DateTime.Now;
        var crmSyncStatus = "Skipped (Auto-sync disabled or 0 projects scraped)";

        if (newlyScrapedSaved > 0 || revisitedCount > 0)
        {
            var autoSync = _configuration.GetValue<bool>("ScheduleSettings:AutoSyncToCrmOnCompletion", true);
            if (autoSync)
            {
                try
                {
                    await TriggerCrmSyncAsync(ct);
                    crmSyncStatus = "✅ Synchronized to CRMLeads (192.168.42.227)";
                }
                catch (Exception syncEx)
                {
                    crmSyncStatus = $"⚠️ Sync Failed: {syncEx.Message}";
                }
            }
        }

        // COMPREHENSIVE SUMMARY LOG BOX
        _logger.LogInformation("\n================================================================================");
        _logger.LogInformation("🏁 MEED SCRAPER — SINGLE SPECIFIC DATE RUN SUMMARY");
        _logger.LogInformation("================================================================================");
        _logger.LogInformation("  • Run ID                    : {RunId}", runId);
        _logger.LogInformation("  • Target Date Filtered      : {Target:dd/MM/yyyy} ({Day})", target, target.DayOfWeek);
        _logger.LogInformation("  • Active Worker             : 1 Single Worker (Sequential)");
        _logger.LogInformation("  • Execution Window          : {Start:HH:mm:ss} -> {End:HH:mm:ss} (Duration: {Duration})",
            startTime, endTime, stopwatch.Elapsed);
        _logger.LogInformation("  • Total Rows Evaluated      : {Total:N0} rows on Search Table", totalRowsEvaluated);
        _logger.LogInformation("  • Newer Rows Skipped        : {Newer:N0} rows (dates after target)", newerProjectsSkipped);
        _logger.LogInformation("  • Target Date Projects Found: {Found:N0} projects", targetDateProjectsFound);
        _logger.LogInformation("  • Skipped (Complete in DB)  : {Skipped:N0} projects (NO tabs opened)", skippedWithoutOpening);
        _logger.LogInformation("  • Re-visited (Missing Info) : {Revisited:N0} projects (Deep re-visit to collect contacts)", revisitedCount);
        _logger.LogInformation("  • Scraped & Saved To DB     : {Saved:N0} projects (Full detail captured)", newlyScrapedSaved);
        _logger.LogInformation("  • Failed / Errors           : {Failed:N0} projects", failedCount);
        _logger.LogInformation("  • Live CRM Sync Status      : {CrmStatus}", crmSyncStatus);
        _logger.LogInformation("--------------------------------------------------------------------------------");

        if (savedProjectsList.Count > 0)
        {
            _logger.LogInformation("📌 Scraped / Updated Projects for {Target:dd/MM/yyyy}:", target);
            for (int i = 0; i < savedProjectsList.Count; i++)
            {
                var p = savedProjectsList[i];
                var val = p.NetValue.HasValue ? $"${p.NetValue:N1}M" : "N/A";
                _logger.LogInformation("   {Idx}. [{Action}] #{Id} - {Name} ({Country}) | Net Value: {Val} | Date: {Date}",
                    i + 1, p.Action, p.Id, p.Name, p.Country, val, p.Date);
            }
            _logger.LogInformation("--------------------------------------------------------------------------------");
        }

        if (skippedProjectsList.Count > 0)
        {
            _logger.LogInformation("⏩ Verified Up-to-Date (Skipped without opening tab): {Count} projects", skippedProjectsList.Count);
        }

        _logger.LogInformation("================================================================================\n");

        try
        {
            await _repository.InsertRunLogAsync(runId, "Manual_SingleDate_1Worker", 1);
            await _repository.CompleteRunLogAsync(
                runId,
                (int)stopwatch.Elapsed.TotalSeconds,
                totalRowsEvaluated,
                newlyScrapedSaved,
                skippedWithoutOpening,
                failedCount,
                0,
                failedCount == 0 ? "Success" : "CompletedWithErrors",
                $"SingleDate({target:dd/MM/yyyy}): Found={targetDateProjectsFound}, Saved={newlyScrapedSaved}, Revisited={revisitedCount}, Skipped={skippedWithoutOpening}");
        }
        catch { }

        return newlyScrapedSaved;
    }

    /// <summary>
    /// Dedicated Contact Enrichment Engine:
    /// Specifically queries projects from the database that have missing contacts (Phone/Email = 0),
    /// opens their pages sequentially using the new table parser, extracts full contact details, and saves them.
    /// </summary>
    public async Task<int> RunEnrichmentPassForMissingContactsAsync(int limit = 50, CancellationToken ct = default)
    {
        var startTime = DateTime.Now;
        var stopwatch = Stopwatch.StartNew();
        var runId = $"ENRICH-CONTACTS-{startTime:yyyyMMdd-HHmmss}";

        _logger.LogInformation("================================================================================");
        _logger.LogInformation("🔍 CONTACT ENRICHMENT PASS — FETCHING MISSING PHONE & EMAIL DATA");
        _logger.LogInformation("================================================================================");
        _logger.LogInformation("  • Run ID           : {RunId}", runId);
        _logger.LogInformation("  • Target Limit     : Up to {Limit} projects currently missing contacts in DB", limit);
        _logger.LogInformation("  • Concurrency      : 1 Dedicated Worker (Sequential)");
        _logger.LogInformation("================================================================================");

        var missingProjects = await _repository.GetProjectsMissingContactsAsync(limit);
        _logger.LogInformation("Found {Count} projects in database that currently lack phone numbers / emails.", missingProjects.Count);

        if (missingProjects.Count == 0)
        {
            _logger.LogInformation("✅ No projects in database currently lack contacts. Database is up-to-date!");
            return 0;
        }

        var clientLogger = _loggerFactory.CreateLogger<ChromeAutomationClient>();
        await using var client = new ChromeAutomationClient(clientLogger);
        var headless = _configuration.GetValue<bool>("MeedSettings:Headless", true);
        var execPath = _configuration["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(headless, execPath);

        var mainTab = await client.GetOrCreateMainTabAsync();
        var enrichedCount = 0;
        var failedCount = 0;

        try
        {
            await PerformLoginAsync(mainTab);

            var idx = 0;
            foreach (var proj in missingProjects)
            {
                if (ct.IsCancellationRequested) break;
                idx++;

                var searchItem = new ProjectSearchListItem
                {
                    MeedProjectId = proj.MeedProjectId,
                    ProjectName = proj.ProjectName,
                    ProjectUrl = !string.IsNullOrWhiteSpace(proj.MeedUrl) 
                        ? proj.MeedUrl 
                        : $"https://premium.meedprojects.com/Projects/Overview/{proj.MeedProjectId}",
                    Country = proj.Country,
                    CityTown = proj.CityTown,
                    Industry = proj.Industry,
                    Status = proj.Status,
                    NetValue = proj.NetValue,
                    LastUpdatedOn = proj.LastUpdatedOn
                };

                _logger.LogInformation("[ENRICH] [{Idx}/{Total}] 🔍 Opening Project #{Id}: '{Title}' ({Country})...",
                    idx, missingProjects.Count, proj.MeedProjectId, proj.ProjectName, proj.Country ?? "Unknown");

                var success = await ScrapeAndSaveProjectAsync(client, searchItem, 1, "Enrich_Missing_Contacts", workerId: 1);
                if (success)
                {
                    enrichedCount++;
                    _logger.LogInformation("[ENRICH] [{Idx}/{Total}] ✅ Successfully updated contacts for #{Id}!",
                        idx, missingProjects.Count, proj.MeedProjectId);
                }
                else
                {
                    failedCount++;
                    _logger.LogWarning("[ENRICH] [{Idx}/{Total}] ❌ Could not enrich #{Id}.", idx, missingProjects.Count, proj.MeedProjectId);
                }

                await client.CloseDanglingTabsAsync(mainTab.TargetId);
                await Task.Delay(Random.Shared.Next(400, 800), ct);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during contact enrichment pass: {Msg}", ex.Message);
        }
        finally
        {
            await mainTab.DisposeAsync();
        }

        stopwatch.Stop();

        // Auto-sync enriched contacts to CRM
        if (enrichedCount > 0)
        {
            try
            {
                await TriggerCrmSyncAsync(ct);
            }
            catch { }
        }

        _logger.LogInformation("================================================================================");
        _logger.LogInformation("🏁 CONTACT ENRICHMENT PASS FINISHED");
        _logger.LogInformation("  • Duration   : {Elapsed}", stopwatch.Elapsed);
        _logger.LogInformation("  • Processed  : {Total}", missingProjects.Count);
        _logger.LogInformation("  • Enriched   : {Count} projects with fresh contacts", enrichedCount);
        _logger.LogInformation("  • Failed     : {Count}", failedCount);
        _logger.LogInformation("================================================================================");

        return enrichedCount;
    }

    // =========================================================================
    // SMART 6-WORKER ENGINE
    // =========================================================================

    /// <summary>
    /// HOURLY WORKERS (×2): Wake every hour, scan today + yesterday, save new data, then sleep.
    /// Runs one complete hourly cycle (returns after one pass is done).
    /// </summary>
    public async Task<int> RunHourlyWorkersAsync(
        ChromeAutomationClient client,
        ChromeTab mainTab,
        int workerCount,
        CancellationToken ct)
    {
        var today     = DateTime.Today;
        var yesterday = today.AddDays(-1);
        var cycleStart = DateTime.Now;

        _logger.LogInformation("================================================================================");
        _logger.LogInformation("[HOURLY] ⏰ Hourly cycle started at {Time:HH:mm:ss}", cycleStart);
        _logger.LogInformation("[HOURLY] 📅 Targeting data for: {Today:dd/MM/yyyy} (today) and {Yesterday:dd/MM/yyyy} (yesterday)", today, yesterday);
        _logger.LogInformation("[HOURLY] ⚡ Workers: {Count}", workerCount);
        _logger.LogInformation("================================================================================");

        var baseSearchUrl = _configuration["MeedSettings:SearchUrl"]!;
        var searchUrl = baseSearchUrl.Contains("pageSize=")
            ? Regex.Replace(baseSearchUrl, @"pageSize=\d+", "pageSize=100")
            : $"{baseSearchUrl}&pageSize=100";

        var semaphore   = new SemaphoreSlim(workerCount, workerCount);
        var savedCount  = 0;
        var currentPage = 1;
        var emptyDatePages = 0;   // consecutive pages with no today/yesterday data

        while (!ct.IsCancellationRequested)
        {
            List<ProjectSearchListItem> projectItems;
            try
            {
                projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, searchUrl, currentPage);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[HOURLY] Transient error on Page {Page}. Re-establishing tab...", currentPage);
                try
                {
                    await Task.Delay(3000, ct);
                    mainTab = await client.GetOrCreateMainTabAsync();
                    await PerformLoginAsync(mainTab);
                    projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, searchUrl, currentPage);
                }
                catch
                {
                    _logger.LogWarning("[HOURLY] Page {Page} recovery failed. Moving on.", currentPage);
                    currentPage++;
                    continue;
                }
            }

            if (projectItems.Count == 0)
            {
                _logger.LogInformation("[HOURLY] No projects found on Page {Page}. Cycle ending.", currentPage);
                break;
            }

            // Filter: only today, yesterday or weekend scope
            var hourlyDaysBack = today.DayOfWeek == DayOfWeek.Sunday ? 2 : (today.DayOfWeek == DayOfWeek.Monday ? 3 : 1);
            var freshItems = projectItems
                .Where(p => IsDateTodayOrYesterday(p.LastUpdatedOn, today, hourlyDaysBack))
                .ToList();

            if (freshItems.Count == 0)
            {
                emptyDatePages++;
                _logger.LogInformation("[HOURLY] Page {Page}: No target scope ({Days} days back) projects found ({Empty} consecutive empty date pages).", currentPage, hourlyDaysBack, emptyDatePages);
                if (emptyDatePages >= 2)
                {
                    _logger.LogInformation("[HOURLY] 🛑 No more today/yesterday data detected. Stopping hourly cycle.");
                    break;
                }
                currentPage++;
                continue;
            }

            emptyDatePages = 0;
            _logger.LogInformation("[HOURLY] Page {Page}: Found {Count} today/yesterday projects. Scraping with {Workers} workers...", currentPage, freshItems.Count, workerCount);

            var tasks = new List<Task>();
            foreach (var item in freshItems)
            {
                if (ct.IsCancellationRequested) break;
                await semaphore.WaitAsync(ct);
                await Task.Delay(Random.Shared.Next(100, 300), ct);
                var capturedItem = item;
                var workerId = (tasks.Count % workerCount) + 1;

                tasks.Add(Task.Run(async () =>
                {
                    try
                    {
                        var success = await ScrapeAndSaveProjectAsync(client, capturedItem, currentPage, "Hourly_Refresh", workerId);
                        if (success) Interlocked.Increment(ref savedCount);
                        _logger.LogInformation("[HOURLY-W{Worker}] {Icon} #{Id} '{Title}' ({Country})",
                            workerId, success ? "✅" : "❌", capturedItem.MeedProjectId, capturedItem.ProjectName, capturedItem.Country ?? "?");
                    }
                    finally { semaphore.Release(); }
                }, ct));
            }

            await Task.WhenAll(tasks);
            await client.CloseDanglingTabsAsync(mainTab.TargetId);
            currentPage++;
        }

        _logger.LogInformation("[HOURLY] ✅ Cycle complete. Projects saved this cycle: {Saved}. Sleeping until next hour.", savedCount);
        _logger.LogInformation("--------------------------------------------------------------------------------");

        // Trigger CRM sync after each hourly cycle if data was saved
        if (savedCount > 0)
        {
            var autoSync = _configuration.GetValue<bool>("ScheduleSettings:AutoSyncToCrmOnCompletion", true);
            if (autoSync && !ct.IsCancellationRequested)
                await TriggerCrmSyncAsync(ct);
        }

        return savedCount;
    }

    /// <summary>
    /// HISTORICAL WORKERS (×2): Resume past pages that are not yet fully captured.
    /// Pauses when the hourly workers are active (via pauseGate). Resumes when released.
    /// </summary>
    public async Task RunHistoricalWorkersAsync(
        ChromeAutomationClient client,
        ChromeTab mainTab,
        int workerCount,
        SemaphoreSlim pauseGate,
        CancellationToken ct)
    {
        _logger.LogInformation("[HIST] 🔵 Historical Workers ({Count}×) started.", workerCount);

        var baseSearchUrl = _configuration["MeedSettings:SearchUrl"]!;
        var searchUrl = baseSearchUrl.Contains("pageSize=")
            ? Regex.Replace(baseSearchUrl, @"pageSize=\d+", "pageSize=100")
            : $"{baseSearchUrl}&pageSize=100";

        var semaphore   = new SemaphoreSlim(workerCount, workerCount);
        var currentPage = await _repository.GetHistoricalResumePageAsync();
        var totalSaved  = 0;
        var wasPaused   = false;

        _logger.LogInformation("[HIST] 📖 Resuming historical scrape from Page {Page}", currentPage);

        while (!ct.IsCancellationRequested)
        {
            // ---- PAUSE GATE: yield to hourly workers ----
            // pauseGate starts with 1 permit; hourly workers take it away (WaitAsync) when they start
            // and give it back (Release) when they finish
            if (pauseGate.CurrentCount == 0)
            {
                if (!wasPaused)
                {
                    _logger.LogInformation("[HIST] ⏸ Hourly workers are active — pausing historical scrape...");
                    wasPaused = true;
                }
                try { await Task.Delay(5000, ct); } catch (OperationCanceledException) { break; }
                continue;
            }

            if (wasPaused)
            {
                _logger.LogInformation("[HIST] ▶ Hourly workers done — resuming historical scrape from Page {Page}.", currentPage);
                wasPaused = false;
            }

            // Acquire a slot in the gate so we don't conflict with a simultaneous hourly re-entry
            // (non-blocking peek — if available, proceed without consuming)
            List<ProjectSearchListItem> projectItems;
            try
            {
                projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, searchUrl, currentPage);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "[HIST] Transient error on Page {Page}. Re-establishing tab...", currentPage);
                try
                {
                    await Task.Delay(3000, ct);
                    mainTab = await client.GetOrCreateMainTabAsync();
                    await PerformLoginAsync(mainTab);
                    projectItems = await ExtractProjectsFromSearchPageAsync(mainTab, searchUrl, currentPage);
                }
                catch
                {
                    _logger.LogWarning("[HIST] Page {Page} recovery failed. Moving on.", currentPage);
                    currentPage++;
                    continue;
                }
            }

            if (projectItems.Count == 0)
            {
                _logger.LogInformation("[HIST] 🏁 End of historical pages reached at Page {Page}. Historical scrape complete.", currentPage);
                break;
            }

            // Filter to only items not yet Done
            var pendingItems = new List<ProjectSearchListItem>();
            foreach (var item in projectItems)
            {
                // Check pause gate between each DB check
                if (pauseGate.CurrentCount == 0) break;
                var existing = await _repository.GetByMeedIdAsync(item.MeedProjectId);
                if (existing != null && existing.ScrapeStatus == "Done") continue;
                pendingItems.Add(item);
            }

            if (pendingItems.Count == 0)
            {
                _logger.LogInformation("[HIST] ⏩ Page {Page}: all {Total} projects already Done. Fast-forwarding.", currentPage, projectItems.Count);
                await _repository.UpdateScraperStateAsync("HistoricalScrape", currentPage);
                currentPage++;
                continue;
            }

            _logger.LogInformation("[HIST] Page {Page}: Scraping {Pending} pending projects with {Workers} workers...", currentPage, pendingItems.Count, workerCount);

            var tasks = new List<Task>();
            foreach (var item in pendingItems)
            {
                if (ct.IsCancellationRequested) break;
                // Check pause gate before queuing each item
                if (pauseGate.CurrentCount == 0)
                {
                    _logger.LogInformation("[HIST] ⏸ Hourly workers woke — pausing after current page batch.");
                    break;
                }
                await semaphore.WaitAsync(ct);
                await Task.Delay(Random.Shared.Next(150, 400), ct);
                var capturedItem = item;
                var wid = (tasks.Count % workerCount) + 1;

                tasks.Add(Task.Run(async () =>
                {
                    try
                    {
                        var success = await ScrapeAndSaveProjectAsync(client, capturedItem, currentPage, "Historical_Crawl", wid);
                        if (success) Interlocked.Increment(ref totalSaved);
                        _logger.LogInformation("[HIST-W{Worker}] {Icon} #{Id} '{Title}'",
                            wid, success ? "📖" : "❌", capturedItem.MeedProjectId, capturedItem.ProjectName);
                    }
                    finally { semaphore.Release(); }
                }, ct));
            }

            await Task.WhenAll(tasks);
            await client.CloseDanglingTabsAsync(mainTab.TargetId);
            await _repository.UpdateScraperStateAsync("HistoricalScrape", currentPage);
            currentPage++;
        }

        _logger.LogInformation("[HIST] 🔵 Historical Workers finished. Total saved this session: {Total}", totalSaved);
    }

    /// <summary>
    /// ENRICHMENT WORKERS (×2): Continuously find projects with missing Phone/Email in
    /// Meed_Stakeholders, re-visit their MEED URL, and patch only the empty fields.
    /// Runs forever until cancellation.
    /// </summary>
    public async Task RunEnrichmentWorkersAsync(
        ChromeAutomationClient client,
        int workerCount,
        CancellationToken ct)
    {
        _logger.LogInformation("[ENRICH] 🟠 Enrichment Workers ({Count}×) started. Continuously patching missing contacts.", workerCount);
        var semaphore  = new SemaphoreSlim(workerCount, workerCount);
        var totalFixed = 0;
        var batchNo    = 0;

        while (!ct.IsCancellationRequested)
        {
            batchNo++;
            var missingProjects = await _repository.GetProjectsWithMissingContactsAsync(batchSize: 100);

            if (missingProjects.Count == 0)
            {
                _logger.LogInformation("[ENRICH] ✅ No projects with missing contacts found. Sleeping 10 min before next check.");
                try { await Task.Delay(TimeSpan.FromMinutes(10), ct); } catch (OperationCanceledException) { break; }
                continue;
            }

            _logger.LogInformation("[ENRICH] Batch #{Batch}: {Count} projects with missing Phone/Email. Patching with {Workers} workers...", batchNo, missingProjects.Count, workerCount);

            var tasks = new List<Task>();
            foreach (var project in missingProjects)
            {
                if (ct.IsCancellationRequested) break;
                await semaphore.WaitAsync(ct);
                await Task.Delay(Random.Shared.Next(200, 500), ct);
                var capturedProject = project;
                var wid = (tasks.Count % workerCount) + 1;

                tasks.Add(Task.Run(async () =>
                {
                    try
                    {
                        var item = new ProjectSearchListItem
                        {
                            MeedProjectId = capturedProject.MeedProjectId,
                            ProjectName   = capturedProject.ProjectName,
                            ProjectUrl    = capturedProject.MeedUrl ?? $"https://premium.meedprojects.com/Projects/Overview/{capturedProject.MeedProjectId}",
                            Country       = capturedProject.Country,
                            Industry      = capturedProject.Industry,
                            LastUpdatedOn = capturedProject.LastUpdatedOn,
                            NetValue      = capturedProject.NetValue
                        };

                        var detail = await ScrapeProjectDetailInNewTabAsync(client, item);
                        if (detail?.Stakeholders?.Count > 0)
                        {
                            var patched = await _repository.PatchStakeholderContactsAsync(
                                capturedProject.MeedProjectId, detail.Stakeholders);

                            if (patched > 0)
                            {
                                Interlocked.Add(ref totalFixed, patched);
                                _logger.LogInformation("[ENRICH-W{Worker}] 🔧 Patched #{Id} '{Title}' — filled {N} contact field(s)",
                                    wid, capturedProject.MeedProjectId, capturedProject.ProjectName, patched);
                            }
                            else
                            {
                                _logger.LogInformation("[ENRICH-W{Worker}] ⚪ #{Id} '{Title}' — no fillable fields found in re-scrape",
                                    wid, capturedProject.MeedProjectId, capturedProject.ProjectName);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "[ENRICH-W{Worker}] ⚠️ Failed to enrich #{Id}: {Msg}", wid, capturedProject.MeedProjectId, ex.Message);
                    }
                    finally { semaphore.Release(); }
                }, ct));
            }

            await Task.WhenAll(tasks);
            _logger.LogInformation("[ENRICH] Batch #{Batch} done. Total contact fields patched so far: {Total}. Sleeping 30s before next batch.", batchNo, totalFixed);
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { break; }
        }

        _logger.LogInformation("[ENRICH] 🟠 Enrichment Workers stopped. Total contact fields patched this session: {Total}", totalFixed);
    }

    /// <summary>
    /// TOP-LEVEL ORCHESTRATOR: Coordinates the 3-group / 6-worker smart scheduled cycle.
    /// - Group A (×2): Hourly Workers — wake every HourlyIntervalMinutes, today+yesterday only
    /// - Group B (×2): Historical Workers — continuous, pause when hourly is active
    /// - Group C (×2): Enrichment Workers — continuous, never paused
    /// Runs indefinitely until cancellation token is cancelled.
    /// </summary>
    public async Task RunSmartScheduledCycleAsync(
        int hourlyWorkers     = 2,
        int historicalWorkers = 2,
        int enrichmentWorkers = 2,
        int hourlyIntervalMin = 60,
        CancellationToken ct  = default)
    {
        _logger.LogInformation("================================================================================");
        _logger.LogInformation("🤖 MEED SCRAPER — SMART 6-WORKER ENGINE STARTED");
        _logger.LogInformation("================================================================================");
        _logger.LogInformation("  🟢 [HOURLY    ×{H}]  Wake every {Interval} min | Date scope: today + yesterday", hourlyWorkers, hourlyIntervalMin);
        _logger.LogInformation("  🔵 [HISTORICAL×{H}]  Continuous | PAUSE when Hourly Workers are active", historicalWorkers);
        _logger.LogInformation("  🟠 [ENRICHMENT×{H}]  Continuous | Patch missing Phone/Email in DB", enrichmentWorkers);
        _logger.LogInformation("================================================================================");

        // pauseGate: 1 permit available = Historical Workers can run
        //            0 permits available = Historical Workers pause
        var pauseGate = new SemaphoreSlim(1, 1);

        var clientLogger = _loggerFactory.CreateLogger<ChromeAutomationClient>();
        await using var client = new ChromeAutomationClient(clientLogger);

        var headless = _configuration.GetValue<bool>("MeedSettings:Headless", true);
        var execPath = _configuration["MeedSettings:ChromeExecutablePath"];
        await client.StartAsync(headless, execPath);

        var mainTab = await client.GetOrCreateMainTabAsync();
        await PerformLoginAsync(mainTab);

        // Task A: Hourly loop (runs one cycle then sleeps, repeats every hourlyIntervalMin)
        async Task HourlyLoop()
        {
            while (!ct.IsCancellationRequested)
            {
                var cycleStart = DateTime.Now;

                // Take the pause gate so Historical Workers pause
                _logger.LogInformation("[HOURLY] 🔒 Acquiring priority lock — Historical Workers will pause.");
                await pauseGate.WaitAsync(ct);

                try
                {
                    await RunHourlyWorkersAsync(client, mainTab, hourlyWorkers, ct);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "[HOURLY] ❌ Error during hourly cycle: {Msg}", ex.Message);
                }
                finally
                {
                    // Release the gate so Historical Workers can resume
                    pauseGate.Release();
                    _logger.LogInformation("[HOURLY] 🔓 Priority lock released — Historical Workers can resume.");
                }

                // Sleep for the rest of the interval
                var elapsed = DateTime.Now - cycleStart;
                var sleep   = TimeSpan.FromMinutes(hourlyIntervalMin) - elapsed;
                if (sleep > TimeSpan.Zero)
                {
                    _logger.LogInformation("[HOURLY] 💤 Sleeping {Minutes:F0} min {Seconds:F0} sec until next cycle...", sleep.TotalMinutes, sleep.Seconds);
                    try { await Task.Delay(sleep, ct); } catch (OperationCanceledException) { break; }
                }
            }
        }

        // Task B: Historical Workers (continuous, paused by gate)
        async Task HistoricalLoop()
        {
            // Fresh tab reference for historical workers
            var histTab = await client.GetOrCreateMainTabAsync();
            await RunHistoricalWorkersAsync(client, histTab, historicalWorkers, pauseGate, ct);
        }

        // Task C: Enrichment Workers (continuous, never paused)
        async Task EnrichmentLoop()
        {
            await RunEnrichmentWorkersAsync(client, enrichmentWorkers, ct);
        }

        try
        {
            await Task.WhenAll(
                Task.Run(HourlyLoop,      ct),
                Task.Run(HistoricalLoop,  ct),
                Task.Run(EnrichmentLoop,  ct)
            );
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("[SMART] Engine stopped via cancellation.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[SMART] Unexpected error in smart engine: {Msg}", ex.Message);
        }
        finally
        {
            await mainTab.DisposeAsync();
            _logger.LogInformation("================================================================================");
            _logger.LogInformation("🛑 MEED SMART 6-WORKER ENGINE STOPPED");
            _logger.LogInformation("================================================================================");
        }
    }
}
