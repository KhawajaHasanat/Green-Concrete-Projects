using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using MeedScraper.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MeedScraper;

public class DomInspector
{
    private readonly IConfiguration _configuration;
    private readonly ILoggerFactory _loggerFactory;

    public DomInspector(IConfiguration configuration, ILoggerFactory loggerFactory)
    {
        _configuration = configuration;
        _loggerFactory = loggerFactory;
    }

    public async Task InspectProjectAsync(long meedId)
    {
        var clientLogger = _loggerFactory.CreateLogger<ChromeAutomationClient>();
        await using var client = new ChromeAutomationClient(clientLogger);
        await client.StartAsync(true, _configuration["MeedSettings:ChromeExecutablePath"]);

        var mainTab = await client.GetOrCreateMainTabAsync();

        try
        {
            var email = _configuration["MeedSettings:Email"] ?? "baics@greenconcrete.sa";
            var password = _configuration["MeedSettings:Password"] ?? "Jor@2002";

            var loginUrl = "https://premium.meedprojects.com";
            await mainTab.NavigateAsync(loginUrl, 6000);

            for (int i = 0; i < 15; i++)
            {
                var hasForm = await mainTab.EvaluateAsync<bool>(@"(() => {
                    const user = document.querySelector('#loginDetails_UserName');
                    const pass = document.querySelector('#loginDetails_Password');
                    const btn = document.querySelector('#loginSubmit');
                    if (user && pass && btn) {
                        user.value = '" + email + @"';
                        user.dispatchEvent(new Event('input', { bubbles: true }));
                        pass.value = '" + password + @"';
                        pass.dispatchEvent(new Event('input', { bubbles: true }));
                        btn.click();
                        return true;
                    }
                    return false;
                })()");

                if (hasForm)
                {
                    await Task.Delay(4000);
                    break;
                }
                await Task.Delay(1000);
            }

            var projectUrl = $"https://premium.meedprojects.com/Projects/Overview/{meedId}";
            Console.WriteLine($"=== INSPECTING PROJECT: {projectUrl} ===");
            await mainTab.NavigateAsync(projectUrl, 8000);
            await Task.Delay(3000);

            var inspection = await mainTab.EvaluateAsync<string>(@"(() => {
                const report = {};

                // 1. All Navigation Tabs on the page
                report.tabs = Array.from(document.querySelectorAll('a, button, li[role=""presentation""], .nav-link, .nav-item, [role=""tab""]'))
                    .map(el => ({ text: (el.innerText || '').trim(), href: el.getAttribute('href') || '', role: el.getAttribute('role') || '' }))
                    .filter(t => t.text.length > 0 && t.text.length < 50);

                // 2. All elements containing 'Phone', 'Tel', 'Email', '@', 'Contact', 'Owner', 'Client', 'Louai'
                const keywords = ['phone', 'tel', 'email', '@', 'contact', 'owner', 'client', 'louai'];
                const matchedElements = [];
                document.querySelectorAll('*').forEach(el => {
                    const text = (el.innerText || '').trim();
                    if (text.length > 0 && text.length < 300 && el.children.length <= 3) {
                        const lower = text.toLowerCase();
                        if (keywords.some(k => lower.includes(k))) {
                            matchedElements.push({
                                tag: el.tagName,
                                id: el.id,
                                className: el.className,
                                text: text,
                                html: el.outerHTML.substring(0, 300)
                            });
                        }
                    }
                });
                report.matchedElements = matchedElements.slice(0, 60);

                // 3. All mailto and tel links
                report.links = Array.from(document.querySelectorAll('a[href^=""mailto:""], a[href^=""tel:""], a[href*=""Contact""], a[href*=""Company""]'))
                    .map(a => ({ text: a.innerText.trim(), href: a.getAttribute('href') }));

                // 4. Any tables on the page
                report.tables = Array.from(document.querySelectorAll('table')).map(tbl => {
                    const headers = Array.from(tbl.querySelectorAll('th')).map(th => th.innerText.trim());
                    const rows = Array.from(tbl.querySelectorAll('tr')).slice(0, 5).map(tr => 
                        Array.from(tr.querySelectorAll('td, th')).map(c => c.innerText.trim()).join(' | ')
                    );
                    return { headers, sampleRows: rows };
                });

                // 5. Raw text around 'Owner' or 'Stakeholder'
                const fullText = document.body ? document.body.innerText : '';
                const ownerIdx = fullText.indexOf('Owner');
                if (ownerIdx !== -1) {
                    report.ownerSurroundingText = fullText.substring(Math.max(0, ownerIdx - 200), Math.min(fullText.length, ownerIdx + 800));
                }

                return JSON.stringify(report, null, 2);
            })()");

            Console.WriteLine(inspection);
            File.WriteAllText("inspection_379865.json", inspection);
            Console.WriteLine("Inspection saved to inspection_379865.json");
        }
        finally
        {
            await mainTab.DisposeAsync();
        }
    }

    public async Task InspectFiltersAsync()
    {
        var clientLogger = _loggerFactory.CreateLogger<ChromeAutomationClient>();
        await using var client = new ChromeAutomationClient(clientLogger);
        await client.StartAsync(true, _configuration["MeedSettings:ChromeExecutablePath"]);

        var mainTab = await client.GetOrCreateMainTabAsync();

        try
        {
            var email = _configuration["MeedSettings:Email"] ?? "baics@greenconcrete.sa";
            var password = _configuration["MeedSettings:Password"] ?? "Jor@2002";

            var loginUrl = "https://premium.meedprojects.com";
            await mainTab.NavigateAsync(loginUrl, 6000);

            for (int i = 0; i < 15; i++)
            {
                var hasForm = await mainTab.EvaluateAsync<bool>(@"(() => {
                    const user = document.querySelector('#loginDetails_UserName');
                    const pass = document.querySelector('#loginDetails_Password');
                    const btn = document.querySelector('#loginSubmit');
                    if (user && pass && btn) {
                        user.value = '" + email + @"';
                        user.dispatchEvent(new Event('input', { bubbles: true }));
                        pass.value = '" + password + @"';
                        pass.dispatchEvent(new Event('input', { bubbles: true }));
                        btn.click();
                        return true;
                    }
                    return false;
                })()");

                if (hasForm)
                {
                    await Task.Delay(4000);
                    break;
                }
                await Task.Delay(1000);
            }

            var searchUrl = "https://premium.meedprojects.com/Projects";
            Console.WriteLine($"=== INSPECTING SEARCH FILTERS: {searchUrl} ===");
            await mainTab.NavigateAsync(searchUrl, 8000);
            await Task.Delay(3000);

            var filtersDump = await mainTab.EvaluateAsync<string>(@"(() => {
                const filters = [];
                // Look for checkboxes, select options, or filter inputs
                document.querySelectorAll('input[type=""checkbox""], input[type=""radio""], select option, .filter-item, [data-filter]').forEach(el => {
                    const name = el.name || el.getAttribute('data-name') || el.id || '';
                    const value = el.value || el.getAttribute('data-value') || '';
                    const label = (el.parentElement ? el.parentElement.innerText : el.innerText || '').replace(/\s+/g, ' ').trim();
                    if (label.length > 0 && label.length < 50) {
                        filters.push({ name, value, label });
                    }
                });

                // Also look for filter headers / sections
                const filterSections = Array.from(document.querySelectorAll('.filter-group, .accordion-item, .panel, fieldset, .filter-section')).map(s => {
                    return s.innerText.replace(/\s+/g, ' ').substring(0, 200);
                });

                return JSON.stringify({
                    filterCount: filters.length,
                    sampleFilters: filters.slice(0, 40),
                    sections: filterSections.slice(0, 10)
                }, null, 2);
            })()");

            Console.WriteLine(filtersDump);
        }
        finally
        {
            await mainTab.DisposeAsync();
        }
    }
}
