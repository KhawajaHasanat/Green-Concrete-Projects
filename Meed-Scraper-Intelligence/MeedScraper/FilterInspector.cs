using System;
using System.Text.Json;
using System.Threading.Tasks;
using MeedScraper.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MeedScraper;

public class FilterInspector
{
    public static async Task RunAsync()
    {
        var config = new ConfigurationBuilder().AddJsonFile("appsettings.json").Build();
        using var loggerFactory = LoggerFactory.Create(b => b.AddConsole());
        var clientLogger = loggerFactory.CreateLogger<ChromeAutomationClient>();

        await using var client = new ChromeAutomationClient(clientLogger);
        await client.StartAsync(true, config["MeedSettings:ChromeExecutablePath"]);
        var tab = await client.GetOrCreateMainTabAsync();

        try
        {
            var email = config["MeedSettings:Email"] ?? "baics@greenconcrete.sa";
            var password = config["MeedSettings:Password"] ?? "Jor@2002";

            await tab.NavigateAsync("https://premium.meedprojects.com", 6000);
            for (int i = 0; i < 15; i++)
            {
                var isDone = await tab.EvaluateAsync<bool>(@"(() => {
                    const text = (document.body.innerText || '').toLowerCase();
                    return text.includes('logout') || text.includes('greenconcrete') || text.includes('my account');
                })()");
                if (isDone) break;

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
                if (hasForm) await Task.Delay(4000);
                else await Task.Delay(1000);
            }

            Console.WriteLine("Navigating to MEED search page...");
            await tab.NavigateAsync("https://premium.meedprojects.com/Projects", 8000);
            await Task.Delay(3000);

            var filterJson = await tab.EvaluateAsync<string>(@"(() => {
                // Find all Sector and Country checkboxes/inputs or dropdowns
                const results = [];
                const allInputs = Array.from(document.querySelectorAll('input, select, a[data-id], .filter-option, [data-filter-type]'));
                allInputs.forEach(el => {
                    const name = el.name || el.getAttribute('data-filter-type') || el.id || '';
                    const val = el.value || el.getAttribute('data-id') || el.getAttribute('data-value') || '';
                    const text = (el.parentElement ? el.parentElement.innerText : el.innerText || '').replace(/\s+/g, ' ').trim();
                    if (text.length > 0 && text.length < 60) {
                        results.push({ name, val, text });
                    }
                });

                // Also grab sidebar filter links / items
                const sidebarLinks = Array.from(document.querySelectorAll('.filter-container a, .filter-body a, .filter-item, [id*=""Sector""], [id*=""sector""], [id*=""Industry""]')).map(a => ({
                    id: a.id,
                    href: a.getAttribute('href') || '',
                    text: (a.innerText || '').trim(),
                    dataId: a.getAttribute('data-id') || a.getAttribute('data-value') || ''
                }));

                return JSON.stringify({
                    sidebarLinks: sidebarLinks.slice(0, 50),
                    inputs: results.filter(r => r.name.toLowerCase().includes('sector') || r.name.toLowerCase().includes('industry') || r.name.toLowerCase().includes('location') || r.text.toLowerCase().includes('construction') || r.text.toLowerCase().includes('oil')).slice(0, 50)
                }, null, 2);
            })()");

            Console.WriteLine("=== FILTER ELEMENTS FOUND ===");
            Console.WriteLine(filterJson);
        }
        finally
        {
            await tab.DisposeAsync();
        }
    }
}
