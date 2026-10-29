using System.Collections.Concurrent;

namespace WhatsAppWebhook.Services;

/// <summary>
/// Thread-safe in-memory store for per-user conversation state.
/// Registered as Singleton so state persists across HTTP requests.
/// </summary>
public class ConversationStateService : IConversationStateService
{
    private readonly ConcurrentDictionary<string, ConversationState> _states = new();

    public ConversationState GetState(string phoneNumber)
    {
        return _states.GetOrAdd(phoneNumber, _ => new ConversationState());
    }

    public void SetStep(string phoneNumber, string step)
    {
        var state = _states.GetOrAdd(phoneNumber, _ => new ConversationState());
        state.CurrentStep = step;
        state.LastActivity = DateTime.UtcNow;
    }

    public void SetLanguage(string phoneNumber, string lang)
    {
        var state = _states.GetOrAdd(phoneNumber, _ => new ConversationState());
        state.SelectedLanguage = lang;
        state.LastActivity = DateTime.UtcNow;
    }

    public void SetDraftField(string phoneNumber, string key, string value)
    {
        var state = _states.GetOrAdd(phoneNumber, _ => new ConversationState());
        state.DraftData[key] = value;
        state.LastActivity = DateTime.UtcNow;
    }

    public void SetDraftFields(string phoneNumber, Dictionary<string, string> fields)
    {
        var state = _states.GetOrAdd(phoneNumber, _ => new ConversationState());
        foreach (var kvp in fields)
        {
            state.DraftData[kvp.Key] = kvp.Value;
        }
        state.LastActivity = DateTime.UtcNow;
    }

    public Dictionary<string, string> GetDraft(string phoneNumber)
    {
        var state = _states.GetOrAdd(phoneNumber, _ => new ConversationState());
        return new Dictionary<string, string>(state.DraftData, StringComparer.OrdinalIgnoreCase);
    }

    public void ClearDraft(string phoneNumber)
    {
        if (_states.TryGetValue(phoneNumber, out var state))
        {
            state.DraftData.Clear();
            state.StepIndex = 0;
        }
    }

    public void SetActiveTicket(string phoneNumber, string ticketNumber)
    {
        var state = _states.GetOrAdd(phoneNumber, _ => new ConversationState());
        state.ActiveTicketNumber = ticketNumber;
        state.LastActivity = DateTime.UtcNow;
    }

    public void SetHumanAgentActive(string phoneNumber, bool active)
    {
        var state = _states.GetOrAdd(phoneNumber, _ => new ConversationState());
        state.IsHumanAgentActive = active;
        state.LastActivity = DateTime.UtcNow;
    }

    public void SetVerifiedUsername(string phoneNumber, string username)
    {
        var state = _states.GetOrAdd(phoneNumber, _ => new ConversationState());
        state.VerifiedUsername = username;
        state.LastActivity = DateTime.UtcNow;
    }

    public void IncrementPasswordAttempts(string phoneNumber)
    {
        var state = _states.GetOrAdd(phoneNumber, _ => new ConversationState());
        state.PasswordAttempts++;
        state.LastActivity = DateTime.UtcNow;
    }

    public void ResetState(string phoneNumber)
    {
        if (_states.TryGetValue(phoneNumber, out var state))
        {
            state.CurrentStep          = "idle";
            state.VerifiedUsername     = null;
            state.PasswordAttempts     = 0;
            state.ActiveFormId         = null;
            state.CurrentFormStepIndex = 0;
            state.CollectedFormData.Clear();
            state.DraftData.Clear();
            state.StepIndex            = 0;
            state.IsHumanAgentActive   = false;
            state.LastActivity         = DateTime.UtcNow;
            // Note: Keep SelectedLanguage so customer doesn't need to re-choose language
            // Note: Keep ActiveTicketNumber so resume can cite previous ticket
        }
    }
}
