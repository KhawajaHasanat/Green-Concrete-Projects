namespace WhatsAppWebhook.Services;

public interface IConversationStateService
{
    ConversationState GetState(string phoneNumber);
    void SetStep(string phoneNumber, string step);
    void SetLanguage(string phoneNumber, string lang);
    void SetDraftField(string phoneNumber, string key, string value);
    void SetDraftFields(string phoneNumber, Dictionary<string, string> fields);
    Dictionary<string, string> GetDraft(string phoneNumber);
    void ClearDraft(string phoneNumber);
    void SetActiveTicket(string phoneNumber, string ticketNumber);
    void SetHumanAgentActive(string phoneNumber, bool active);
    void SetVerifiedUsername(string phoneNumber, string username);
    void IncrementPasswordAttempts(string phoneNumber);
    void ResetState(string phoneNumber);
}

public class ConversationState
{
    /// <summary>
    /// Current flow step in master conversation state machine.
    /// Examples:
    ///   idle
    ///   main_menu
    ///   quote_choose_type
    ///   quote_intake
    ///   quote_step_by_step
    ///   quote_review
    ///   booking_intake
    ///   booking_step_by_step
    ///   booking_review
    ///   orders_menu
    ///   delivery_status_lookup
    ///   order_change_intake
    ///   order_change_review
    ///   order_cancel_intake
    ///   order_cancel_review
    ///   urgent_pour_intake
    ///   support_menu
    ///   qc_report_intake
    ///   qc_concern_intake
    ///   qc_tech_enquiry
    ///   invoice_doc_intake
    ///   complaint_intake
    ///   callback_intake
    ///   callback_review
    ///   live_agent_topic
    ///   csat_rating
    /// </summary>
    public string CurrentStep { get; set; } = "idle";

    /// <summary>"en" or "ar" — last language the user picked</summary>
    public string SelectedLanguage { get; set; } = "en";

    /// <summary>Holds draft information while customer is filling in forms/templates</summary>
    public Dictionary<string, string> DraftData { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Current step index for step-by-step assistance</summary>
    public int StepIndex { get; set; } = 0;

    /// <summary>The latest active ticket reference for this customer (e.g. GC-QT-001234)</summary>
    public string? ActiveTicketNumber { get; set; }

    /// <summary>True when human agent has joined or replied "On it"</summary>
    public bool IsHumanAgentActive { get; set; } = false;

    /// <summary>Stored after Verify Customer (username-only) succeeds</summary>
    public string? VerifiedUsername { get; set; }

    /// <summary>Number of failed password attempts in this session</summary>
    public int PasswordAttempts { get; set; } = 0;

    /// <summary>Timestamp of last interaction</summary>
    public DateTime LastActivity { get; set; } = DateTime.UtcNow;

    // Backward-compat for dynamic form
    public string? ActiveFormId { get; set; }
    public int CurrentFormStepIndex { get; set; } = 0;
    public Dictionary<string, string> CollectedFormData { get; set; } = new();
}
