using System.Collections.Concurrent;

namespace WhatsAppWebhook.Services;

// ─── Session State ────────────────────────────────────────────────────────────
public enum SessionState
{
    /// New user or session ended (feedback sent) — next message triggers welcome
    Ended,
    /// User is in an active conversation — timer is ticking
    Active
}

public class UserSession
{
    public SessionState           State      { get; set; } = SessionState.Ended;
    public CancellationTokenSource? TimeoutCts { get; set; }
}

// ─── Interface ────────────────────────────────────────────────────────────────
public interface IConversationTimerService
{
    /// <summary>True if the user is new or their session has ended (feedback was sent)</summary>
    bool IsNewOrEndedSession(string phoneNumber);

    /// <summary>
    /// Start a 5-minute inactivity timer for this user.
    /// If a timer was already running, it is cancelled and restarted from zero.
    /// When the timer fires, <paramref name="onTimeout"/> is called.
    /// </summary>
    void StartOrResetTimer(string phoneNumber, TimeSpan timeout, Func<Task> onTimeout);

    /// <summary>Mark the user's session as ended (feedback template was sent)</summary>
    void MarkSessionEnded(string phoneNumber);
}

// ─── Implementation ───────────────────────────────────────────────────────────
public class ConversationTimerService : IConversationTimerService, IDisposable
{
    private readonly ConcurrentDictionary<string, UserSession> _sessions = new();
    private readonly ILogger<ConversationTimerService>          _logger;

    public ConversationTimerService(ILogger<ConversationTimerService> logger)
    {
        _logger = logger;
    }

    // ── IsNewOrEndedSession ───────────────────────────────────────────────────
    public bool IsNewOrEndedSession(string phoneNumber)
    {
        // If we've never seen this number, it's new → needs welcome
        if (!_sessions.TryGetValue(phoneNumber, out var session))
            return true;

        // If their previous session ended (feedback was sent) → needs welcome again
        return session.State == SessionState.Ended;
    }

    // ── StartOrResetTimer ─────────────────────────────────────────────────────
    public void StartOrResetTimer(string phoneNumber, TimeSpan timeout, Func<Task> onTimeout)
    {
        // Cancel any existing timer for this user first
        CancelExistingTimer(phoneNumber);

        // Get or create session, mark as active
        var session = _sessions.GetOrAdd(phoneNumber, _ => new UserSession());
        session.State = SessionState.Active;

        // Start new countdown
        var cts = new CancellationTokenSource();
        session.TimeoutCts = cts;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(timeout, cts.Token);

                // Timer fired — user did not respond in time
                _logger.LogInformation(
                    "⏰ Inactivity timeout reached for {Phone} — sending exit template",
                    phoneNumber);

                await onTimeout();
            }
            catch (OperationCanceledException)
            {
                // Normal: timer was cancelled because user sent another message
                _logger.LogInformation(
                    "🔄 Timer reset for {Phone} — user sent a new message",
                    phoneNumber);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error in timeout callback for {Phone}", phoneNumber);
            }
        });
    }

    // ── MarkSessionEnded ──────────────────────────────────────────────────────
    public void MarkSessionEnded(string phoneNumber)
    {
        if (_sessions.TryGetValue(phoneNumber, out var session))
            session.State = SessionState.Ended;
    }

    // ── Internal: cancel existing timer ───────────────────────────────────────
    private void CancelExistingTimer(string phoneNumber)
    {
        if (_sessions.TryGetValue(phoneNumber, out var session) && session.TimeoutCts != null)
        {
            try { session.TimeoutCts.Cancel(); }  catch { /* ignore */ }
            try { session.TimeoutCts.Dispose(); } catch { /* ignore */ }
            session.TimeoutCts = null;
        }
    }

    // ── IDisposable ───────────────────────────────────────────────────────────
    public void Dispose()
    {
        foreach (var session in _sessions.Values)
        {
            try { session.TimeoutCts?.Cancel(); }  catch { /* ignore */ }
            try { session.TimeoutCts?.Dispose(); } catch { /* ignore */ }
        }
    }
}
