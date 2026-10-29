using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WhatsAppWebhook.Data;
using WhatsAppWebhook.Models;

namespace WhatsAppWebhook.Services;

public class TicketService : ITicketService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TicketService> _logger;
    private static int _seqCounter = 1234;
    private static readonly object _counterLock = new();
    
    // In-memory cache for ultra-fast lookup and fallback
    private static readonly ConcurrentDictionary<string, Ticket> _ticketCache = new(StringComparer.OrdinalIgnoreCase);

    // Debounce tracker: phone -> (lastHash, lastTicket, timestamp)
    private static readonly ConcurrentDictionary<string, (string Hash, Ticket Ticket, DateTime Timestamp)> _recentSubmissions = new();

    private static bool _initialized = false;

    public TicketService(IServiceScopeFactory scopeFactory, ILogger<TicketService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    private void EnsureSequenceInitialized()
    {
        if (_initialized) return;
        lock (_counterLock)
        {
            if (_initialized) return;
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var maxSeq = db.Database.SqlQueryRaw<int?>(
                    "SELECT MAX(TRY_CAST(RIGHT(TicketNumber, 6) AS INT)) AS Value FROM Tickets").FirstOrDefault();
                if (maxSeq.HasValue && maxSeq.Value > _seqCounter)
                {
                    _seqCounter = maxSeq.Value;
                }
                _logger.LogInformation("TicketService sequence initialized at {Seq}", _seqCounter);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not initialize ticket sequence from DB, using fallback {Seq}", _seqCounter);
            }
            finally
            {
                _initialized = true;
            }
        }
    }

    public Ticket CreateTicket(
        string phoneNumber,
        string category,
        string department,
        string summary,
        Dictionary<string, string> details,
        string? customerName = null)
    {
        EnsureSequenceInitialized();

        // ── 1. Deduplication check (within 5 seconds) ─────────────────────────
        var payloadJson = JsonSerializer.Serialize(details);
        var hash = $"{category}_{department}_{summary}_{payloadJson}";
        if (_recentSubmissions.TryGetValue(phoneNumber, out var recent))
        {
            if (recent.Hash == hash && (DateTime.UtcNow - recent.Timestamp).TotalSeconds < 5)
            {
                _logger.LogInformation("Deduplicating ticket submission for {Phone} -> Returning {Ticket}", phoneNumber, recent.Ticket.TicketNumber);
                return recent.Ticket;
            }
        }

        // ── 2. Generate Reference Prefix ──────────────────────────────────────
        string prefix = category.ToUpperInvariant() switch
        {
            "QUOTE" or "QUOTATION" => "GC-QT",
            "BOOKING" or "ORDER"   => "GC-BK",
            "DELIVERY" or "STATUS"  => "GC-DLV",
            "CHANGE"               => "GC-CHG",
            "CANCEL"               => "GC-CAN",
            "URGENT"               => "GC-URG",
            "QC" or "QUALITY"      => "GC-QC",
            "ACCOUNTS" or "INVOICE"=> "GC-ACC",
            "COMPLAINT"            => "GC-CMP",
            "CALLBACK"             => "GC-CB",
            _                      => "GC-SUP"
        };

        int number;
        lock (_counterLock)
        {
            number = ++_seqCounter;
        }

        var ticketNumber = $"{prefix}-{number:D6}";

        var ticket = new Ticket
        {
            TicketNumber = ticketNumber,
            PhoneNumber  = phoneNumber,
            CustomerName = customerName ?? "",
            Category     = category,
            Department   = department,
            Status       = category.Equals("Urgent", StringComparison.OrdinalIgnoreCase) 
                            ? "Waiting for an Operations agent" 
                            : "Awaiting review",
            Summary      = summary,
            DetailsJson  = payloadJson,
            CreatedAt    = DateTime.UtcNow
        };

        // Cache in memory
        _ticketCache[ticketNumber] = ticket;
        _recentSubmissions[phoneNumber] = (hash, ticket, DateTime.UtcNow);

        // ── 3. DB persistence & cross-sync to CRMLeads in background task ──────────────────
        Task.Run(async () =>
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                db.Tickets.Add(ticket);
                await db.SaveChangesAsync();
                _logger.LogInformation("Saved ticket {Ticket} to WhatsAppDb", ticketNumber);

                // Cross-sync to CRMLeads.dbo.WhatsAppInquiryTickets
                try
                {
                    const string syncSql = @"
                        UPDATE CRMLeads.dbo.WhatsAppInquiryTickets
                        SET TicketNumber = @p0,
                            Department = @p1,
                            Status = @p2,
                            LastInquiryMessage = @p3,
                            LastInquiryAt = GETUTCDATE()
                        WHERE CustomerPhone = @p4 OR CustomerPhone LIKE '%' + RIGHT(@p4, 9);
                    ";

                    var rowsAffected = await db.Database.ExecuteSqlRawAsync(
                        syncSql,
                        ticketNumber,
                        department,
                        ticket.Status,
                        summary,
                        phoneNumber);

                    if (rowsAffected > 0)
                    {
                        _logger.LogInformation("✅ Synced Ticket {Ticket} to CRMLeads.dbo.WhatsAppInquiryTickets for {Phone}", ticketNumber, phoneNumber);
                    }
                    else
                    {
                        _logger.LogInformation("No existing CRM inquiry found to update for {Phone} — ticket {Ticket} active in WhatsAppDb.", phoneNumber, ticketNumber);
                    }
                }
                catch (Exception crmEx)
                {
                    _logger.LogWarning(crmEx, "Syncing ticket {Ticket} to CRMLeads failed", ticketNumber);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "DB save for ticket {Ticket} failed (in-memory copy active)", ticketNumber);
            }
        });

        _logger.LogInformation("🎫 Created Ticket {Ticket} | Dept: {Dept} | Phone: {Phone}", ticketNumber, department, phoneNumber);
        return ticket;
    }

    public Ticket? GetTicket(string ticketNumber)
    {
        if (_ticketCache.TryGetValue(ticketNumber, out var cached))
            return cached;

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var found = db.Tickets.FirstOrDefault(t => t.TicketNumber == ticketNumber);
            if (found != null)
            {
                _ticketCache[ticketNumber] = found;
                return found;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to query ticket {Ticket} from DB", ticketNumber);
        }

        return null;
    }

    public List<Ticket> GetTicketsForPhone(string phoneNumber)
    {
        return _ticketCache.Values
            .Where(t => t.PhoneNumber == phoneNumber)
            .OrderByDescending(t => t.CreatedAt)
            .ToList();
    }

    public void UpdateTicketStatus(string ticketNumber, string newStatus)
    {
        if (_ticketCache.TryGetValue(ticketNumber, out var ticket))
        {
            ticket.Status = newStatus;
            if (newStatus.Equals("Resolved", StringComparison.OrdinalIgnoreCase))
                ticket.ResolvedAt = DateTime.UtcNow;
        }

        Task.Run(async () =>
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var found = db.Tickets.FirstOrDefault(t => t.TicketNumber == ticketNumber);
                if (found != null)
                {
                    found.Status = newStatus;
                    if (newStatus.Equals("Resolved", StringComparison.OrdinalIgnoreCase))
                        found.ResolvedAt = DateTime.UtcNow;
                    await db.SaveChangesAsync();
                }

                // Also sync status to CRMLeads.dbo.WhatsAppInquiryTickets
                try
                {
                    await db.Database.ExecuteSqlRawAsync(
                        "UPDATE CRMLeads.dbo.WhatsAppInquiryTickets SET Status = @p0 WHERE TicketNumber = @p1",
                        newStatus, ticketNumber);
                }
                catch { }
            }
            catch { }
        });
    }
}
