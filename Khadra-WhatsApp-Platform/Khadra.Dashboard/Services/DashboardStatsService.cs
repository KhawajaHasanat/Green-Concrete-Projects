using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Khadra.Dashboard.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Khadra.Dashboard.Services;

public class DashboardStatsService
{
    private readonly string _connectionString;
    private readonly WhatsAppInquiryService _inquiryService;
    private readonly ILogger<DashboardStatsService> _logger;

    public DashboardStatsService(
        IConfiguration config, 
        WhatsAppInquiryService inquiryService,
        ILogger<DashboardStatsService> logger)
    {
        _inquiryService = inquiryService;
        _logger = logger;
        _connectionString = config.GetConnectionString("DefaultConnection") 
            ?? throw new InvalidOperationException("DefaultConnection string not found.");
    }

    public async Task<DashboardOverviewDto> GetOverviewStatsAsync()
    {
        var overview = new DashboardOverviewDto();

        try
        {
            using var conn = new SqlConnection(_connectionString);
            await conn.OpenAsync();

            // 1. Total Contacts
            overview.TotalContacts = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM Contacts WHERE IsActive = 1");

            // 2. Total Messages all time
            overview.TotalMessagesAllTime = await conn.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM Messages");

            // 3. Messages Today
            const string todaySql = @"
                SELECT 
                    COUNT(*) AS TotalToday,
                    ISNULL(SUM(CASE WHEN LOWER(Direction) = 'incoming' THEN 1 ELSE 0 END), 0) AS IncomingToday,
                    ISNULL(SUM(CASE WHEN LOWER(Direction) = 'outgoing' THEN 1 ELSE 0 END), 0) AS OutgoingToday
                FROM Messages
                WHERE ReceivedAt >= CAST(GETUTCDATE() AS DATE)
            ";

            var todayStats = await conn.QueryFirstOrDefaultAsync(todaySql);
            if (todayStats != null)
            {
                overview.MessagesToday = (int)todayStats.TotalToday;
                overview.IncomingToday = (int)todayStats.IncomingToday;
                overview.OutgoingToday = (int)todayStats.OutgoingToday;
            }

            // 4. Tickets stats (from unified CRM support queue)
            const string ticketSql = @"
                SELECT 
                    ISNULL(SUM(CASE WHEN LOWER(Status) != 'resolved' THEN 1 ELSE 0 END), 0) AS OpenTickets,
                    ISNULL(SUM(CASE WHEN LOWER(Status) = 'resolved' THEN 1 ELSE 0 END), 0) AS ResolvedTickets
                FROM CRMLeads.dbo.WhatsAppInquiryTickets
            ";

            var ticketStats = await conn.QueryFirstOrDefaultAsync(ticketSql);
            if (ticketStats != null && ((int)ticketStats.OpenTickets > 0 || (int)ticketStats.ResolvedTickets > 0))
            {
                overview.OpenTickets = (int)ticketStats.OpenTickets;
                overview.ResolvedTickets = (int)ticketStats.ResolvedTickets;
            }
            else
            {
                var fbStats = await conn.QueryFirstOrDefaultAsync(@"
                    SELECT 
                        ISNULL(SUM(CASE WHEN LOWER(Status) != 'resolved' THEN 1 ELSE 0 END), 0) AS OpenTickets,
                        ISNULL(SUM(CASE WHEN LOWER(Status) = 'resolved' THEN 1 ELSE 0 END), 0) AS ResolvedTickets
                    FROM Tickets
                ");
                if (fbStats != null)
                {
                    overview.OpenTickets = (int)fbStats.OpenTickets;
                    overview.ResolvedTickets = (int)fbStats.ResolvedTickets;
                }
            }

            // 5. Department Summary
            overview.DeptSummary = await _inquiryService.GetDepartmentSummaryAsync();

            // 6. 7-Day message trend
            const string trendSql = @"
                SELECT 
                    FORMAT(ReceivedAt, 'yyyy-MM-dd') AS DayStr,
                    ISNULL(SUM(CASE WHEN LOWER(Direction) = 'incoming' THEN 1 ELSE 0 END), 0) AS Incoming,
                    ISNULL(SUM(CASE WHEN LOWER(Direction) = 'outgoing' THEN 1 ELSE 0 END), 0) AS Outgoing
                FROM Messages
                WHERE ReceivedAt >= DATEADD(day, -6, CAST(GETUTCDATE() AS DATE))
                GROUP BY FORMAT(ReceivedAt, 'yyyy-MM-dd')
                ORDER BY DayStr ASC
            ";

            var trendRows = (await conn.QueryAsync(trendSql)).ToList();
            var trendMap = trendRows.ToDictionary(r => (string)r.DayStr, r => (Incoming: (int)r.Incoming, Outgoing: (int)r.Outgoing));

            for (int i = 6; i >= 0; i--)
            {
                var dt = DateTime.UtcNow.Date.AddDays(-i);
                var key = dt.ToString("yyyy-MM-dd");
                var label = dt.ToString("MMM dd");

                if (trendMap.TryGetValue(key, out var counts))
                {
                    overview.DailyTrend.Add(new DailyMessageStatDto
                    {
                        DateLabel = label,
                        Incoming = counts.Incoming,
                        Outgoing = counts.Outgoing
                    });
                }
                else
                {
                    overview.DailyTrend.Add(new DailyMessageStatDto
                    {
                        DateLabel = label,
                        Incoming = 0,
                        Outgoing = 0
                    });
                }
            }

            // 7. Recent Inquiries (top 6)
            var inquiries = await _inquiryService.GetInquiriesAsync(null, null, null);
            overview.RecentInquiries = inquiries.Take(6).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting overview stats");
        }

        return overview;
    }
}
