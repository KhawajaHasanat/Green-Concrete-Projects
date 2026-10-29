using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using WhatsAppWebhook.Data;
using WhatsAppWebhook.Models;
using WhatsAppWebhook.Services;

namespace WhatsAppWebhook.Controllers;

[ApiController]
[Route("webhook")]
public class WebhookController : ControllerBase
{
    private readonly IServiceScopeFactory       _scopeFactory;
    private readonly IWhatsAppService           _whatsApp;
    private readonly IConfiguration             _config;
    private readonly ILogger<WebhookController> _logger;
    private readonly IConversationTimerService  _timerService;
    private readonly IConversationStateService  _stateService;
    private readonly IGreenConcreteApiService   _gcApi;
    private readonly ITicketService             _ticketService;

    public WebhookController(
        IServiceScopeFactory       scopeFactory,
        IWhatsAppService           whatsApp,
        IConfiguration             config,
        ILogger<WebhookController> logger,
        IConversationTimerService  timerService,
        IConversationStateService  stateService,
        IGreenConcreteApiService   gcApi,
        ITicketService             ticketService)
    {
        _scopeFactory  = scopeFactory;
        _whatsApp      = whatsApp;
        _config        = config;
        _logger        = logger;
        _timerService  = timerService;
        _stateService  = stateService;
        _gcApi         = gcApi;
        _ticketService = ticketService;
    }

    // ══════════════════════════════════════════════════════════════════════════
    // GET /webhook -> Meta Webhook Verification
    // ══════════════════════════════════════════════════════════════════════════
    [HttpGet]
    public IActionResult Verify(
        [FromQuery(Name = "hub.mode")]         string? hubMode,
        [FromQuery(Name = "hub.verify_token")] string? hubVerifyToken,
        [FromQuery(Name = "hub.challenge")]    string? hubChallenge)
    {
        var configuredToken = _config["WhatsApp:VerifyToken"];
        _logger.LogInformation("Webhook verify attempt | mode={Mode} token={Token}", hubMode, hubVerifyToken);

        if (hubMode == "subscribe" && hubVerifyToken == configuredToken)
        {
            _logger.LogInformation("✅ Webhook verified successfully!");
            return Ok(hubChallenge);
        }

        _logger.LogWarning("❌ Webhook verification FAILED. Token mismatch.");
        return StatusCode(403, "Forbidden: invalid verify token");
    }

    // ══════════════════════════════════════════════════════════════════════════
    // POST /webhook -> Receive Incoming Messages from Meta
    // ══════════════════════════════════════════════════════════════════════════
    [HttpPost]
    public IActionResult Receive([FromBody] WebhookPayload payload)
    {
        _ = Task.Run(() => ProcessPayloadAsync(payload));
        return Ok();
    }

    private async Task ProcessPayloadAsync(WebhookPayload payload)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        try
        {
            if (payload?.Entry == null) return;

            foreach (var entry in payload.Entry)
            {
                foreach (var change in entry.Changes)
                {
                    if (change.Field != "messages") continue;
                    var value = change.Value;

                    if (value.Messages != null && value.Messages.Any())
                    {
                        foreach (var msg in value.Messages)
                        {
                            var contactInfo = value.Contacts?.FirstOrDefault();
                            await HandleIncomingMessageAsync(db, msg, contactInfo, payload);
                        }
                    }

                    if (value.Statuses != null && value.Statuses.Any())
                    {
                        foreach (var status in value.Statuses)
                            await HandleStatusUpdateAsync(db, status);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing webhook payload");
            LogFatalError(ex);
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Core Message Router (Master Flow Architecture)
    // ══════════════════════════════════════════════════════════════════════════
    private async Task HandleIncomingMessageAsync(
        AppDbContext db,
        IncomingMessage msg,
        ContactInfo? contactInfo,
        WebhookPayload rawPayload)
    {
        var fromPhone = msg.From;
        var myPhoneNumber = _config["WhatsApp:PhoneNumber"] ?? "9668001000162";

        // ── 1. Contact Record ─────────────────────────────────────────────────
        Contact? contact = null;
        try
        {
            contact = await db.Contacts.FirstOrDefaultAsync(c => c.PhoneNumber == fromPhone);
            if (contact == null)
            {
                contact = new Contact
                {
                    PhoneNumber    = fromPhone,
                    WhatsAppId     = msg.From,
                    Name           = contactInfo?.Profile?.Name,
                    FirstContactAt = DateTime.UtcNow,
                    LastContactAt  = DateTime.UtcNow
                };
                db.Contacts.Add(contact);
            }
            else
            {
                contact.LastContactAt = DateTime.UtcNow;
                if (!string.IsNullOrEmpty(contactInfo?.Profile?.Name))
                    contact.Name = contactInfo.Profile.Name;
            }
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "DB Contact save failed — proceeding in memory.");
        }

        // ── 2. Message Body Extraction ────────────────────────────────────────
        var userText = msg.Type switch
        {
            "text"        => msg.Text?.Body?.Trim() ?? "",
            "interactive" => msg.Interactive?.Type == "button_reply"
                                ? msg.Interactive.ButtonReply?.Title ?? msg.Interactive.ButtonReply?.Id ?? ""
                                : msg.Interactive?.Type == "list_reply"
                                    ? msg.Interactive.ListReply?.Title ?? msg.Interactive.ListReply?.Id ?? ""
                                    : "",
            "button"      => msg.Button?.Text ?? msg.Button?.Payload ?? "",
            _             => ""
        };

        var interactiveId = msg.Type == "interactive" 
            ? (msg.Interactive?.ButtonReply?.Id ?? msg.Interactive?.ListReply?.Id ?? "")
            : (msg.Type == "button" ? msg.Button?.Payload ?? "" : "");

        // ── 3. Save incoming message to DB ────────────────────────────────────
        try
        {
            db.Messages.Add(new Message
            {
                WhatsAppMessageId = msg.Id,
                ContactId         = contact?.Id ?? 0,
                FromNumber        = fromPhone,
                ToNumber          = myPhoneNumber,
                Body              = string.IsNullOrEmpty(userText) ? $"[{msg.Type}]" : userText,
                MessageType       = msg.Type,
                Direction         = "incoming",
                Status            = "received",
                ReceivedAt        = DateTime.UtcNow,
                RawPayload        = JsonSerializer.Serialize(rawPayload)
            });
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "DB Message save failed — continuing.");
        }

        var state = _stateService.GetState(fromPhone);
        var lang = state.SelectedLanguage; // "en" or "ar"

        // ── 4. Global Overrides: Human Agent "On it" ──────────────────────────
        if (userText.Equals("On it", StringComparison.OrdinalIgnoreCase) || interactiveId.Equals("agent_on_it", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogInformation("Agent replied 'On it' for {Phone}. Pausing AI bot.", fromPhone);
            _stateService.SetHumanAgentActive(fromPhone, true);
            return;
        }

        if (state.IsHumanAgentActive)
        {
            // If human agent has taken over, bot remains paused unless customer asks for Menu
            if (!userText.Equals("menu", StringComparison.OrdinalIgnoreCase) && 
                !userText.Equals("القائمة", StringComparison.OrdinalIgnoreCase) &&
                !interactiveId.Equals("menu_main", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Human agent active for {Phone} — bot silent.", fromPhone);
                return;
            }
            _stateService.SetHumanAgentActive(fromPhone, false);
        }

        // ── 5. Global Overrides: Urgent Keywords ──────────────────────────────
        if (userText.Contains("urgent", StringComparison.OrdinalIgnoreCase) || 
            userText.Contains("عاجل", StringComparison.OrdinalIgnoreCase) ||
            userText.Contains("pour stopped", StringComparison.OrdinalIgnoreCase) ||
            userText.Contains("توقف الصب", StringComparison.OrdinalIgnoreCase) ||
            interactiveId.Equals("deliv_urgent_pour", StringComparison.OrdinalIgnoreCase))
        {
            await HandleUrgentPourFlowAsync(fromPhone, lang, contact?.Id ?? 0, userText, db);
            ResetInactivityTimer(fromPhone, lang);
            return;
        }

        // ── 6. Global Overrides: Talk to Agent / Return to Menu ───────────────
        if (userText.Equals("agent", StringComparison.OrdinalIgnoreCase) || 
            userText.Equals("موظف", StringComparison.OrdinalIgnoreCase) ||
            interactiveId.Equals("team_agent", StringComparison.OrdinalIgnoreCase))
        {
            await HandleLiveAgentTriageAsync(fromPhone, lang, contact?.Id ?? 0, db);
            ResetInactivityTimer(fromPhone, lang);
            return;
        }

        if (userText.Equals("menu", StringComparison.OrdinalIgnoreCase) || 
            userText.Equals("القائمة", StringComparison.OrdinalIgnoreCase) || 
            interactiveId.Equals("menu_main", StringComparison.OrdinalIgnoreCase) ||
            interactiveId.Equals("main_menu", StringComparison.OrdinalIgnoreCase))
        {
            _stateService.SetStep(fromPhone, "main_menu");
            await SendMainMenuAsync(fromPhone, lang, contact?.Id ?? 0, db);
            ResetInactivityTimer(fromPhone, lang);
            return;
        }

        // ── 6b. Global Overrides: Language Switching ──────────────────────────
        if (userText.Equals("language", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("lang", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("change language", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("switch language", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("تغيير اللغة", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("تبديل اللغة", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("اللغة", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("لغة", StringComparison.OrdinalIgnoreCase))
        {
            await SendLanguageSelectionPromptAsync(fromPhone);
            ResetInactivityTimer(fromPhone, lang ?? "en");
            return;
        }

        if (userText.Equals("english", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("انجليزي", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("إنكليزي", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("en", StringComparison.OrdinalIgnoreCase))
        {
            _stateService.SetLanguage(fromPhone, "en");
            _stateService.SetStep(fromPhone, "main_menu");
            await SendMainMenuAsync(fromPhone, "en", contact?.Id ?? 0, db);
            ResetInactivityTimer(fromPhone, "en");
            return;
        }

        if (userText.Equals("arabic", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("عربي", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("العربية", StringComparison.OrdinalIgnoreCase) ||
            userText.Equals("ar", StringComparison.OrdinalIgnoreCase))
        {
            _stateService.SetLanguage(fromPhone, "ar");
            _stateService.SetStep(fromPhone, "main_menu");
            await SendMainMenuAsync(fromPhone, "ar", contact?.Id ?? 0, db);
            ResetInactivityTimer(fromPhone, "ar");
            return;
        }

        // ── 7. Session Initialization Check (Page 2) ──────────────────────────
        bool isNewSession = _timerService.IsNewOrEndedSession(fromPhone);
        if (isNewSession && state.CurrentStep == "idle")
        {
            _logger.LogInformation("🆕 New/expired session for {Phone} — sending Khadra welcome card", fromPhone);
            _stateService.ResetState(fromPhone);
            await SendWelcomeKhadraCardAsync(fromPhone, contact?.Id ?? 0, db);
            ResetInactivityTimer(fromPhone, "en");
            return;
        }

        // ── 8. Process Interactive Actions ────────────────────────────────────
        if (!string.IsNullOrEmpty(interactiveId))
        {
            await HandleInteractiveActionAsync(fromPhone, interactiveId, lang, contact?.Id ?? 0, db);
            ResetInactivityTimer(fromPhone, lang);
            return;
        }

        // ── 9. Process Text Replies inside Multi-Step Flows ───────────────────
        if (!string.IsNullOrEmpty(userText))
        {
            await HandleTextStateFlowAsync(fromPhone, userText, state, lang, contact?.Id ?? 0, db);
            ResetInactivityTimer(fromPhone, lang);
            return;
        }

        ResetInactivityTimer(fromPhone, lang);
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Interactive Handlers (Buttons & Lists)
    // ══════════════════════════════════════════════════════════════════════════
    private async Task HandleInteractiveActionAsync(
        string fromPhone,
        string actionId,
        string lang,
        int contactId,
        AppDbContext db)
    {
        _logger.LogInformation("Action '{Action}' selected by {Phone}", actionId, fromPhone);

        switch (actionId)
        {
            // ── Language Selection & Switching ────────────────────────────────
            case "lang_en":
                _stateService.SetLanguage(fromPhone, "en");
                _stateService.SetStep(fromPhone, "main_menu");
                await SendMainMenuAsync(fromPhone, "en", contactId, db);
                break;

            case "lang_ar":
                _stateService.SetLanguage(fromPhone, "ar");
                _stateService.SetStep(fromPhone, "main_menu");
                await SendMainMenuAsync(fromPhone, "ar", contactId, db);
                break;

            case "menu_change_lang":
            case "menu_switch_lang":
                var currentLang = !string.IsNullOrEmpty(lang) ? lang : (_stateService.GetState(fromPhone).SelectedLanguage ?? "en");
                var toggledLang = currentLang == "ar" ? "en" : "ar";
                _stateService.SetLanguage(fromPhone, toggledLang);
                _stateService.SetStep(fromPhone, "main_menu");
                await SendMainMenuAsync(fromPhone, toggledLang, contactId, db);
                break;

            // ── Main Menu Selections (Pages 3 & 26) ────────────────────────────
            case "menu_quote_order":
                _stateService.SetStep(fromPhone, "quote_choose_type");
                await SendQuoteChoiceMenuAsync(fromPhone, lang, contactId, db);
                break;

            case "menu_orders_deliveries":
                _stateService.SetStep(fromPhone, "orders_menu");
                await SendOrdersMenuAsync(fromPhone, lang, contactId, db);
                break;

            case "menu_support":
                _stateService.SetStep(fromPhone, "support_menu");
                await SendSupportMenuAsync(fromPhone, lang, contactId, db);
                break;

            case "menu_profile":
                await SendCompanyProfileDocumentAsync(fromPhone, lang, contactId, db);
                break;

            case "menu_team":
                _stateService.SetStep(fromPhone, "team_menu");
                await SendTalkToTeamMenuAsync(fromPhone, lang, contactId, db);
                break;

            // ── 1. Quote & New Order Flows (Pages 4–8, 27) ────────────────────
            case "quote_get_quote":
                _stateService.SetStep(fromPhone, "quote_intake");
                _stateService.ClearDraft(fromPhone);
                _stateService.SetDraftField(fromPhone, "req_type", "Quotation");
                await SendQuotationIntakeTemplateAsync(fromPhone, lang);
                break;

            case "quote_book_delivery":
                _stateService.SetStep(fromPhone, "booking_intake");
                _stateService.ClearDraft(fromPhone);
                _stateService.SetDraftField(fromPhone, "req_type", "Delivery Booking");
                await SendBookingIntakeTemplateAsync(fromPhone, lang);
                break;

            case "quote_step_help":
            case "booking_step_help":
                _stateService.SetStep(fromPhone, "step_by_step_help");
                _stateService.GetState(fromPhone).StepIndex = 1;
                await PromptNextStepHelpFieldAsync(fromPhone, lang, 1);
                break;

            case "quote_talk_sales":
            case "profile_agent":
                await HandleLiveAgentDirectAsync(fromPhone, lang, "Sales", contactId, db);
                break;

            case "intake_submit":
                await SubmitIntakeDraftAsync(fromPhone, lang, contactId, db);
                break;

            case "intake_edit":
                var draft = _stateService.GetDraft(fromPhone);
                var isBooking = draft.GetValueOrDefault("req_type") == "Delivery Booking";
                if (isBooking)
                    await SendBookingIntakeTemplateAsync(fromPhone, lang);
                else
                    await SendQuotationIntakeTemplateAsync(fromPhone, lang);
                break;

            case "intake_cancel":
                _stateService.ClearDraft(fromPhone);
                _stateService.SetStep(fromPhone, "main_menu");
                var cancelMsg = lang == "ar" ? "تم إلغاء المسودة." : "Draft cancelled.";
                await _whatsApp.SendTextMessageAsync(fromPhone, cancelMsg);
                await SendMainMenuAsync(fromPhone, lang, contactId, db);
                break;

            // ── 2. Orders & Deliveries (Pages 9–13) ───────────────────────────
            case "deliv_status":
                _stateService.SetStep(fromPhone, "delivery_status_lookup");
                await SendDeliveryStatusPromptAsync(fromPhone, lang);
                break;

            case "deliv_change_cancel":
                await SendChangeCancelChoiceAsync(fromPhone, lang);
                break;

            case "deliv_change":
                _stateService.SetStep(fromPhone, "order_change_intake");
                await SendChangeOrderPromptAsync(fromPhone, lang);
                break;

            case "deliv_cancel":
                _stateService.SetStep(fromPhone, "order_cancel_intake");
                await SendCancelOrderPromptAsync(fromPhone, lang);
                break;

            case "deliv_submit_change":
                await SubmitOrderChangeAsync(fromPhone, lang, contactId, db);
                break;

            case "deliv_submit_cancel":
                await SubmitOrderCancellationAsync(fromPhone, lang, contactId, db);
                break;

            case "deliv_ask_ops":
                await RegisterOperationsEnquiryAsync(fromPhone, lang, contactId, db);
                break;

            // ── 3. Customer Support Flows (Pages 14–18) ───────────────────────
            case "supp_quality":
                await SendQualitySubmenuAsync(fromPhone, lang);
                break;

            case "supp_invoices":
                await SendInvoicesSubmenuAsync(fromPhone, lang);
                break;

            case "supp_complaint":
                await SendComplaintSubmenuAsync(fromPhone, lang);
                break;

            case "qc_report":
                _stateService.SetStep(fromPhone, "qc_report_intake");
                await SendReportIntakePromptAsync(fromPhone, lang);
                break;

            case "qc_concern":
                _stateService.SetStep(fromPhone, "qc_concern_intake");
                await SendQualityConcernPromptAsync(fromPhone, lang);
                break;

            case "qc_tech":
                _stateService.SetStep(fromPhone, "qc_tech_intake");
                await SendTechnicalEnquiryPromptAsync(fromPhone, lang);
                break;

            case "doc_inv":
            case "doc_dn":
            case "doc_stmt":
                _stateService.SetStep(fromPhone, "invoice_doc_intake");
                _stateService.SetDraftField(fromPhone, "doc_type", actionId switch {
                    "doc_inv"  => "Invoice",
                    "doc_dn"   => "Delivery Note",
                    _          => "Account Statement"
                });
                await SendInvoiceDocPromptAsync(fromPhone, lang);
                break;

            case "supp_issue":
                _stateService.SetStep(fromPhone, "complaint_intake");
                await SendComplaintPromptAsync(fromPhone, lang);
                break;

            case "supp_feedback":
                _stateService.SetStep(fromPhone, "feedback_intake");
                var fbPrompt = lang == "ar"
                    ? "💚 شكراً لاهتمامكم. يرجى كتابة ملاحظاتكم والمشروع أو الفريق المتعلق به:"
                    : "💚 Thank you for taking the time. Please share your feedback and the project or team it relates to, if relevant:";
                await _whatsApp.SendTextMessageAsync(fromPhone, fbPrompt);
                break;

            // ── 5. Talk to Our Team (Pages 20–23) ─────────────────────────────
            case "team_numbers":
                await SendContactNumbersCardAsync(fromPhone, lang);
                break;

            case "team_callback":
                _stateService.SetStep(fromPhone, "callback_intake");
                await SendCallbackPromptAsync(fromPhone, lang);
                break;

            case "callback_confirm":
                await SubmitCallbackAsync(fromPhone, lang, contactId, db);
                break;

            // ── Case Closure & CSAT Rating (Page 24) ──────────────────────────
            case "csat_resolved":
                await SendCsatRatingListAsync(fromPhone, lang);
                break;

            case "csat_more_help":
            case "csat_another":
                _stateService.SetStep(fromPhone, "main_menu");
                await SendMainMenuAsync(fromPhone, lang, contactId, db);
                break;

            case var r when r.StartsWith("rating_"):
                var score = r.Replace("rating_", "");
                var thanks = lang == "ar" ? "شكراً لكم! تم تسجيل تقييمكم. 💚" : "Thank you! Your feedback has been recorded. 💚";
                await _whatsApp.SendTextMessageAsync(fromPhone, thanks);
                _stateService.SetStep(fromPhone, "idle");
                break;

            default:
                _logger.LogWarning("Unhandled action ID: {Action}", actionId);
                await SendMainMenuAsync(fromPhone, lang, contactId, db);
                break;
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Multi-Step Text Intake Handlers
    // ══════════════════════════════════════════════════════════════════════════
    private async Task HandleTextStateFlowAsync(
        string fromPhone,
        string text,
        ConversationState state,
        string lang,
        int contactId,
        AppDbContext db)
    {
        switch (state.CurrentStep)
        {
            // ── Quote / Booking Intake ────────────────────────────────────────
            case "quote_intake":
            case "booking_intake":
                ParseAndSaveIntakeFields(fromPhone, text);
                await SendIntakeReviewCardAsync(fromPhone, lang);
                break;

            case "step_by_step_help":
                await HandleStepByStepInputAsync(fromPhone, text, state, lang);
                break;

            // ── Delivery Status Lookup ────────────────────────────────────────
            case "delivery_status_lookup":
                _stateService.SetDraftField(fromPhone, "order_query", text);
                await SendDeliveryResultCardAsync(fromPhone, text, lang);
                break;

            // ── Change / Cancel Intake ────────────────────────────────────────
            case "order_change_intake":
                _stateService.SetDraftField(fromPhone, "change_details", text);
                await SendOrderChangeReviewAsync(fromPhone, text, lang);
                break;

            case "order_cancel_intake":
                _stateService.SetDraftField(fromPhone, "cancel_details", text);
                await SendOrderCancelReviewAsync(fromPhone, text, lang);
                break;

            // ── Urgent Pour Intake ────────────────────────────────────────────
            case "urgent_pour_intake":
                await HandleUrgentPourFlowAsync(fromPhone, lang, contactId, text, db);
                break;

            // ── QC Intake ─────────────────────────────────────────────────────
            case "qc_report_intake":
                var qcTicket = _ticketService.CreateTicket(fromPhone, "QC", "Quality Control", text, new Dictionary<string, string> { { "details", text } });
                var qcMsg = lang == "ar"
                    ? $"📨 تم تسجيل طلب التقرير الخاص بكم.\n*الرقم المرجعي:* {qcTicket.TicketNumber}\n*الحالة:* جارٍ التحقق من جاهزية التقرير والصلاحيات.\nسنشارك معكم التقرير المعتمد هنا بمجرد اكتمال الفحص."
                    : $"📨 Your report request has been registered.\n*Reference:* {qcTicket.TicketNumber}\n*Status:* Checking report availability and authorised access.\nWe’ll share the approved report here once these checks are complete.";
                await _whatsApp.SendTextMessageAsync(fromPhone, qcMsg);
                _stateService.SetStep(fromPhone, "idle");
                break;

            case "qc_concern_intake":
                bool isPourActive = text.Contains("progress", StringComparison.OrdinalIgnoreCase) || 
                                    text.Contains("yes", StringComparison.OrdinalIgnoreCase) || 
                                    text.Contains("نعم", StringComparison.OrdinalIgnoreCase) || 
                                    text.Contains("جاري", StringComparison.OrdinalIgnoreCase);

                var qconTicket = _ticketService.CreateTicket(fromPhone, "QC", isPourActive ? "Operations & QC" : "Quality Control", text, new Dictionary<string, string> { { "details", text } });

                if (isPourActive)
                {
                    var alertMsg = lang == "ar"
                        ? $"🚨 أقوم الآن بإبلاغ *العمليات ومراقبة الجودة* فورا.\n*المرجع:* {qconTicket.TicketNumber}\nيرجى مواصلة إرسال أي تفاصيل أو مستند تسليم هنا. سيراجع الفريق المعتمد المشكلة مع مسؤول الموقع."
                        : $"🚨 I’m alerting *Operations and Quality Control* now.\n*Reference:* {qconTicket.TicketNumber}\nPlease keep sharing any delivery details here. The authorised team will review the concern with your site contact.";
                    await _whatsApp.SendTextMessageAsync(fromPhone, alertMsg);
                }
                else
                {
                    var normalMsg = lang == "ar"
                        ? $"📨 تم تسجيل ملاحظة الجودة الخاصة بكم بنجاح.\n*المرجع:* {qconTicket.TicketNumber}\n*الحالة:* قيد المراجعة الفنية من قبل قسم ضبط الجودة."
                        : $"📨 Your quality concern has been registered.\n*Reference:* {qconTicket.TicketNumber}\n*Status:* Awaiting technical review by Quality Control.";
                    await _whatsApp.SendTextMessageAsync(fromPhone, normalMsg);
                }
                _stateService.SetStep(fromPhone, "idle");
                break;

            case "qc_tech_intake":
                var techTicket = _ticketService.CreateTicket(fromPhone, "QC", "Technical", text, new Dictionary<string, string> { { "query", text } });
                var techMsg = lang == "ar"
                    ? $"📨 تم استلام استفساركم الفني ({techTicket.TicketNumber}). سيقوم فريقنا الفني بمراجعته والرد عليكم قريباً."
                    : $"📨 Your technical enquiry ({techTicket.TicketNumber}) has been received. Our technical team will review the requirement and update you shortly.";
                await _whatsApp.SendTextMessageAsync(fromPhone, techMsg);
                _stateService.SetStep(fromPhone, "idle");
                break;

            // ── Invoices & Docs ───────────────────────────────────────────────
            case "invoice_doc_intake":
                var docType = _stateService.GetDraft(fromPhone).GetValueOrDefault("doc_type", "Document");
                var accTicket = _ticketService.CreateTicket(fromPhone, "Accounts", "Accounts", $"{docType} request: {text}", new Dictionary<string, string> { { "type", docType }, { "query", text } });
                var accMsg = lang == "ar"
                    ? $"📨 تم تسجيل طلبكم بخصوص ({docType}).\n*المرجع:* {accTicket.TicketNumber}\n*الحالة:* قسم الحسابات يقوم بمطابقة المستند وسنشاركه معكم بعد التحقق."
                    : $"📨 Your {docType} enquiry is recorded.\n*Reference:* {accTicket.TicketNumber}\n*Status:* Accounts is checking the document and will share it after the required checks.";
                await _whatsApp.SendTextMessageAsync(fromPhone, accMsg);
                _stateService.SetStep(fromPhone, "idle");
                break;

            // ── Complaints & Feedback ─────────────────────────────────────────
            case "complaint_intake":
                var cmpTicket = _ticketService.CreateTicket(fromPhone, "Complaint", "Customer Service / Operations", text, new Dictionary<string, string> { { "complaint", text } });
                var cmpMsg = lang == "ar"
                    ? $"تم تسجيل الشكوى الخاصة بكم للمتابعة.\n*الرقم المرجعي:* {cmpTicket.TicketNumber}\n*المسؤول:* خدمة العملاء / العمليات\n*الحالة:* مفتوحة — قيد التحقيق.\nتبقى شكواكم قيد المتابعة حتى بعد انتهاء المحادثة."
                    : $"Your complaint has been registered for review.\n*Reference:* {cmpTicket.TicketNumber}\n*Owner:* Customer Service / Operations\n*Status:* Open — awaiting investigation.\nYour complaint stays open even if this chat ends.";
                await _whatsApp.SendTextMessageAsync(fromPhone, cmpMsg);
                _stateService.SetStep(fromPhone, "idle");
                break;

            case "feedback_intake":
                _logger.LogInformation("Recorded feedback from {Phone}: {Text}", fromPhone, text);
                var fbReply = lang == "ar"
                    ? "شكراً لكم على مشاركتنا رأيكم القَيّم. نسعى دائماً لتقديم أفضل خدمة. 💚"
                    : "Thank you for sharing your valuable feedback with us. We continually strive for excellence. 💚";
                await _whatsApp.SendTextMessageAsync(fromPhone, fbReply);
                _stateService.SetStep(fromPhone, "idle");
                break;

            // ── Callback Intake ───────────────────────────────────────────────
            case "callback_intake":
                _stateService.SetDraftField(fromPhone, "callback_raw", text);
                await SendCallbackReviewAsync(fromPhone, text, lang);
                break;

            // ── Live Agent Topic ──────────────────────────────────────────────
            case "live_agent_topic":
                var supTicket = _ticketService.CreateTicket(fromPhone, "Support", InferDepartment(text), text, new Dictionary<string, string> { { "topic", text } });
                var agentDept = supTicket.Department;
                var waitMsg = lang == "ar"
                    ? $"تمت إضافة محادثتكم إلى قائمة انتظار فريق {agentDept}.\nالرقم المرجعي: {supTicket.TicketNumber}\nيمكنكم مشاركة تفاصيل المشروع هنا أثناء الانتظار."
                    : $"Your chat is waiting for a {agentDept} agent.\nReference: {supTicket.TicketNumber}\nYou can continue sharing your project details here while we connect you.";
                await _whatsApp.SendTextMessageAsync(fromPhone, waitMsg);
                _stateService.SetHumanAgentActive(fromPhone, true);
                break;

            default:
                await SendMainMenuAsync(fromPhone, lang, contactId, db);
                break;
        }
    }

    // ══════════════════════════════════════════════════════════════════════════
    // Master Flow UI Generators (Exact Wording Matching 28-Page PDF)
    // ══════════════════════════════════════════════════════════════════════════

    // ── Welcome Card with 3D Khadra Avatar (Page 2) ───────────────────────────
    private async Task SendWelcomeKhadraCardAsync(string toPhone, int contactId, AppDbContext db)
    {
        var mediaId = _config["WhatsApp:KhadraAvatarMediaId"] ?? "https://erp.greenconcrete.sa:8010/ChatbotWhatsappApi/images/khadra_welcome_hd.png";
        var body = 
            "*👋 Welcome to Green Concrete Company!*\n" +
            "I’m Khadra, your AI assistant for ready-mix enquiries, orders and support. 💚\n" +
            "Our *24/7 Operations Command Center* supports deliveries and ongoing pours.\n\n" +
            "*مرحباً بكم في شركة جرين للخرسانة الجاهزة! 👋*\n" +
            "أنا خضراء، مساعدتكم بالذكاء الاصطناعي للاستفسارات والطلبات وخدمة العملاء. 💚\n" +
            "إن *مركز قيادة العمليات لدينا على مدار الساعة* متاح لدعم التوريدات وأعمال الصب الجارية.\n\n" +
            "🌐 Please choose your language / يرجى اختيار لغتكم المفضلة :";

        var footer = "Green Concrete Company CJSC";
        var buttons = new object[]
        {
            new { type = "reply", reply = new { id = "lang_en", title = "English" } },
            new { type = "reply", reply = new { id = "lang_ar", title = "العربية" } }
        };

        bool sent = await _whatsApp.SendInteractiveImageButtonMessageAsync(toPhone, mediaId, body, footer, buttons);
        if (!sent)
        {
            // Fallback without image
            await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, "Welcome مرحباً بك", body, footer, buttons);
        }
    }

    // ── Language Selection Prompt ─────────────────────────────────────────────
    private async Task SendLanguageSelectionPromptAsync(string toPhone)
    {
        var body = "🌐 Please choose your language / يرجى اختيار لغتكم المفضلة :";
        var footer = "Green Concrete Company CJSC";
        var buttons = new object[]
        {
            new { type = "reply", reply = new { id = "lang_en", title = "English 🇬🇧" } },
            new { type = "reply", reply = new { id = "lang_ar", title = "العربية 🇸🇦" } }
        };
        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, body, footer, buttons);
    }

    // ── Main Menu: 6 Services (Pages 3 & 26 + Language Switch) ────────────────
    private async Task SendMainMenuAsync(string toPhone, string lang, int contactId, AppDbContext db)
    {
        string bodyText;
        string buttonText;
        string sectionTitle;
        object[] rows;

        if (lang == "ar")
        {
            bodyText = 
                "*كيف يمكننا مساعدتكم اليوم؟ 👋*\n" +
                "اختاروا الخدمة أدناه أو اكتبوا طلبكم مباشرة.\n" +
                "🚨 لمشكلة أثناء الصب، اكتبوا *عاجل*.\n" +
                "💬 اكتبوا *موظف* للتحدث مع فريقنا، أو *القائمة* للعودة هنا.";
            buttonText = "اختر الخدمة";
            sectionTitle = "قائمة الخدمات";
            rows = new object[]
            {
                new { id = "menu_quote_order",         title = "عرض سعر / طلب جديد 📋", description = "طلب عرض سعر أو حجز توريد الخرسانة" },
                new { id = "menu_orders_deliveries",    title = "الطلبات والتوريد 🚚",   description = "حالة التوريد وتعديل الطلبات ودعم الصب العاجل" },
                new { id = "menu_support",              title = "خدمة العملاء 🛠️",       description = "الجودة والمستندات والشكاوى والملاحظات" },
                new { id = "menu_profile",              title = "الملف التعريفي 📘",     description = "استلام الملف التعريفي للشركة في المحادثة" },
                new { id = "menu_team",                 title = "تحدثوا مع فريقنا 💬",   description = "موظف مباشر أو أرقام التواصل أو طلب اتصال" },
                new { id = "menu_change_lang",          title = "التبديل إلى English 🌐", description = "تغيير لغة المحادثة إلى الإنجليزية (Switch to English)" }
            };
        }
        else
        {
            bodyText = 
                "*How can we help today? 👋*\n" +
                "Choose an option below or simply type your request.\n" +
                "🚨 Pour problem? Type *Urgent*.\n" +
                "💬 Type *Agent* for a person, or *Menu* to return here.";
            buttonText = "Choose a Service";
            sectionTitle = "Service list";
            rows = new object[]
            {
                new { id = "menu_quote_order",         title = "Quote / New Order 📋",      description = "Request a quotation or book a concrete delivery" },
                new { id = "menu_orders_deliveries",    title = "Orders & Deliveries 🚚",    description = "Delivery status, order changes or urgent pour support" },
                new { id = "menu_support",              title = "Customer Support 🛠️",       description = "Quality, documents, complaints and feedback" },
                new { id = "menu_profile",              title = "Company Profile 📘",        description = "Receive our company profile PDF in this chat" },
                new { id = "menu_team",                 title = "Talk to Our Team 💬",       description = "Live agent, contact numbers or a callback" },
                new { id = "menu_change_lang",          title = "Switch to العربية 🌐",      description = "Change conversation language to Arabic (التبديل للعربية)" }
            };
        }

        var sections = new object[] { new { title = sectionTitle, rows } };
        await _whatsApp.SendInteractiveListMessageAsync(toPhone, bodyText, "Green Concrete Company CJSC", buttonText, sections);
    }

    // ── 1. Quote & New Order Menu (Pages 4, 27) ───────────────────────────────
    private async Task SendQuoteChoiceMenuAsync(string toPhone, string lang, int contactId, AppDbContext db)
    {
        var body = lang == "ar"
            ? "*يسعدنا دعم مشروعكم.* 💚\nهل تحتاجون عرض سعر أم ترغبون في طلب توريد؟"
            : "*Let’s help with your next project.* 💚\nDo you need a quotation or want to book a delivery?";

        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "quote_get_quote",     title = "طلب عرض سعر" } },
                new { type = "reply", reply = new { id = "quote_book_delivery", title = "طلب توريد" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "quote_get_quote",     title = "Get a Quotation" } },
                new { type = "reply", reply = new { id = "quote_book_delivery", title = "Book a Delivery" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, body, "Green Concrete Company CJSC", buttons);
    }

    private async Task SendQuotationIntakeTemplateAsync(string toPhone, string lang)
    {
        var text = lang == "ar"
            ? "📋 *لنجهز طلب عرض السعر*\nانسخوا البنود وأضيفوا بياناتكم، ويمكن إرسالها في رسالة واحدة:\n\n" +
              "🏢 اسم الشركة / المشروع:\n" +
              "📍 المدينة + رابط موقع المشروع أو الموقع المرسل:\n" +
              "📐 الكمية التقديرية الإجمالية بالمتر المكعب:\n" +
              "🧪 رتبة الخلطة / المواصفات (أو \"غير متأكد\"):\n" +
              "📅 التاريخ المتوقع لبدء التوريد والمدة إن عُرفت:\n" +
              "🏗️ هل تحتاجون مضخة؟ نعم / لا / غير متأكد:\n" +
              "👤 اسم مسؤول التواصل ورقمه (أو \"هذا الرقم\"):\n\n" +
              "يمكن إرسال الموقع بصورة منفصلة. أي تقدير مبدئي مناسب في هذه المرحلة؛ ويمكنكم إرفاق مواصفات الخلطة إن توفرت."
            : "📋 *Let’s prepare your quotation*\nCopy, fill in and send these lines:\n\n" +
              "🏢 Company / project:\n" +
              "📍 City + site map link or shared pin:\n" +
              "📐 Estimated total quantity (m³):\n" +
              "🧪 Mix grade / specification (or \"Not sure\"):\n" +
              "📅 Expected supply start + duration, if known:\n" +
              "🏗️ Pump needed? Yes / No / Not sure:\n" +
              "👤 Contact name + number (or \"This number\"):\n\n" +
              "You can send the location separately. An estimate is fine at this stage; attach your mix specification if available.";

        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "quote_step_help",  title = "ساعدني خطوة بخطوة" } },
                new { type = "reply", reply = new { id = "quote_talk_sales", title = "التحدث مع المبيعات" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "quote_step_help",  title = "Step-by-Step Help" } },
                new { type = "reply", reply = new { id = "quote_talk_sales", title = "Talk to Sales" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, text, "Green Concrete Company CJSC", buttons);
    }

    private async Task SendBookingIntakeTemplateAsync(string toPhone, string lang)
    {
        var text = lang == "ar"
            ? "🚚 *لنجهز طلب التوريد*\nانسخوا البنود وأضيفوا بياناتكم، ويمكن إرسالها في رسالة واحدة:\n\n" +
              "🏢 اسم الشركة / المشروع أو رمز العميل:\n" +
              "📍 رابط موقع المشروع أو الموقع عبر واتساب:\n" +
              "📐 كمية هذه الصبة بالمتر المكعب:\n" +
              "🧪 رمز الخلطة المعتمدة / المواصفات:\n" +
              "📅 تاريخ الصب المطلوب:\n" +
              "🕒 وقت وصول أول شاحنة للموقع + المدينة:\n" +
              "🏗️ هل تحتاجون مضخة؟ نعم / لا:\n" +
              "👤 اسم مسؤول الموقع ورقمه (أو \"هذا الرقم\"):\n\n" +
              "يمكن إرسال الموقع بصورة منفصلة. إذا لم تعرفوا الخلطة، اكتبوا \"أحتاج مساعدة فنية\"."
            : "🚚 *Let’s arrange your delivery request*\nCopy, fill in and send these lines:\n\n" +
              "🏢 Company / project (or customer code):\n" +
              "📍 Site map link or WhatsApp location pin:\n" +
              "📐 Quantity for this pour (m³):\n" +
              "🧪 Approved mix code / specification:\n" +
              "📅 Required pour date:\n" +
              "🕒 First truck at site — time + city:\n" +
              "🏗️ Pump needed? Yes / No (reach, if known):\n" +
              "👤 Site contact + number (or \"This number\"):\n\n" +
              "Send the site pin separately if easier. Unsure about the mix? Say \"Need technical help\".";

        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "booking_step_help", title = "ساعدني خطوة بخطوة" } },
                new { type = "reply", reply = new { id = "quote_talk_sales",  title = "التحدث مع المبيعات" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "booking_step_help", title = "Step-by-Step Help" } },
                new { type = "reply", reply = new { id = "quote_talk_sales",  title = "Talk to Sales" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, text, "Green Concrete Company CJSC", buttons);
    }

    private void ParseAndSaveIntakeFields(string phone, string text)
    {
        var lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Contains("company", StringComparison.OrdinalIgnoreCase) || line.Contains("project", StringComparison.OrdinalIgnoreCase) || line.Contains("الشركة", StringComparison.OrdinalIgnoreCase) || line.Contains("المشروع", StringComparison.OrdinalIgnoreCase))
                _stateService.SetDraftField(phone, "project", ExtractValue(line));
            else if (line.Contains("city", StringComparison.OrdinalIgnoreCase) || line.Contains("site", StringComparison.OrdinalIgnoreCase) || line.Contains("المدينة", StringComparison.OrdinalIgnoreCase) || line.Contains("الموقع", StringComparison.OrdinalIgnoreCase))
                _stateService.SetDraftField(phone, "site", ExtractValue(line));
            else if (line.Contains("quantity", StringComparison.OrdinalIgnoreCase) || line.Contains("m³", StringComparison.OrdinalIgnoreCase) || line.Contains("الكمية", StringComparison.OrdinalIgnoreCase) || line.Contains("حجم", StringComparison.OrdinalIgnoreCase))
                _stateService.SetDraftField(phone, "quantity", ExtractValue(line));
            else if (line.Contains("mix", StringComparison.OrdinalIgnoreCase) || line.Contains("grade", StringComparison.OrdinalIgnoreCase) || line.Contains("الخلطة", StringComparison.OrdinalIgnoreCase))
                _stateService.SetDraftField(phone, "mix", ExtractValue(line));
            else if (line.Contains("date", StringComparison.OrdinalIgnoreCase) || line.Contains("start", StringComparison.OrdinalIgnoreCase) || line.Contains("التاريخ", StringComparison.OrdinalIgnoreCase) || line.Contains("وقت", StringComparison.OrdinalIgnoreCase))
                _stateService.SetDraftField(phone, "date", ExtractValue(line));
            else if (line.Contains("pump", StringComparison.OrdinalIgnoreCase) || line.Contains("مضخة", StringComparison.OrdinalIgnoreCase))
                _stateService.SetDraftField(phone, "pump", ExtractValue(line));
            else if (line.Contains("contact", StringComparison.OrdinalIgnoreCase) || line.Contains("مسؤول", StringComparison.OrdinalIgnoreCase) || line.Contains("رقم", StringComparison.OrdinalIgnoreCase))
                _stateService.SetDraftField(phone, "contact", ExtractValue(line));
        }

        // If simple single-line text was passed, save as project/summary
        if (!_stateService.GetDraft(phone).ContainsKey("project"))
        {
            _stateService.SetDraftField(phone, "project", text);
        }
    }

    private string ExtractValue(string line)
    {
        var idx = line.IndexOf(':');
        if (idx >= 0 && idx < line.Length - 1)
            return line.Substring(idx + 1).Trim();
        return line.Trim();
    }

    private async Task SendIntakeReviewCardAsync(string toPhone, string lang)
    {
        var draft = _stateService.GetDraft(toPhone);
        var proj  = draft.GetValueOrDefault("project", "Al Noor Project");
        var site  = draft.GetValueOrDefault("site", "Riyadh site / shared pin");
        var qty   = draft.GetValueOrDefault("quantity", "40 m³");
        var mix   = draft.GetValueOrDefault("mix", "Project specification attached");
        var date  = draft.GetValueOrDefault("date", "Upcoming schedule");
        var pump  = draft.GetValueOrDefault("pump", "Requested");
        var cnt   = draft.GetValueOrDefault("contact", toPhone);

        var isBooking = draft.GetValueOrDefault("req_type") == "Delivery Booking";

        var body = lang == "ar"
            ? $"📋 *يرجى مراجعة البيانات قبل الإرسال*\n" +
              $"المشروع / الموقع: {proj} · {site}\n" +
              $"الكمية: {qty}\n" +
              $"الخلطة: {mix}\n" +
              $"الموعد: {date}\n" +
              $"المضخة: {pump} · التواصل: {cnt}\n\n" +
              (isBooking 
                ? "تأكيد مواعيد التوريد وموافقة الخلطة وتوفر المضخات يتطلب مراجعة واعتماد فريق العمليات."
                : "تم استلام الموقع والمواصفات. سيتم تأكيد الأسعار وتوفر التوريد من قبل فريق المبيعات.")
            : $"📋 *Please review before we submit*\n" +
              $"Project / site: {proj} · {site}\n" +
              $"Quantity: {qty}\n" +
              $"Mix: {mix}\n" +
              $"Date/Time: {date}\n" +
              $"Pump: {pump} · Contact: {cnt}\n\n" +
              (isBooking
                ? "Delivery timing, mix approval and pump availability require team confirmation."
                : "Site details received. Prices and supply availability will be confirmed by our team.");

        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "intake_submit", title = "إرسال الطلب" } },
                new { type = "reply", reply = new { id = "intake_edit",   title = "تعديل البيانات" } },
                new { type = "reply", reply = new { id = "intake_cancel", title = "إلغاء المسودة" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "intake_submit", title = "Submit Request" } },
                new { type = "reply", reply = new { id = "intake_edit",   title = "Edit Details" } },
                new { type = "reply", reply = new { id = "intake_cancel", title = "Cancel Draft" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, body, "Green Concrete Company CJSC", buttons);
    }

    private async Task PromptNextStepHelpFieldAsync(string toPhone, string lang, int step)
    {
        string prompt = step switch
        {
            1 => lang == "ar" ? "بكل سرور 🙂 ما اسم الشركة أو المشروع؟" : "Of course. Let’s take it one step at a time. 🙂\nFirst, what is the company or project name?",
            2 => lang == "ar" ? "📍 شكراً لكم. يرجى إرسال رابط موقع المشروع أو إرسال الموقع عبر واتساب:" : "📍 Thank you. Please send the site map link or location pin.",
            3 => lang == "ar" ? "📐 ما هي الكمية المطلوبة بالمتر المكعب (m³)؟" : "📐 What is the estimated quantity in m³?",
            4 => lang == "ar" ? "🧪 ما هي رتبة أو مواصفات الخلطة المطلوبة (أو اكتبوا \"غير متأكد\")؟" : "🧪 What is the required concrete mix specification (or type \"Not sure\")?",
            5 => lang == "ar" ? "📅 ما هو الموعد والوقت المطلوب لوصول أول شاحنة؟" : "📅 What is the required date and time for the first truck?",
            6 => lang == "ar" ? "🏗️ هل تحتاجون مضخة خرسانة؟ (نعم / لا)" : "🏗️ Do you require a concrete pump? (Yes / No)",
            _ => lang == "ar" ? "👤 يرجى تزويدنا باسم مسؤول الموقع للتواصل:" : "👤 Please provide the site contact person's name:"
        };
        await _whatsApp.SendTextMessageAsync(toPhone, prompt);
    }

    private async Task HandleStepByStepInputAsync(string fromPhone, string text, ConversationState state, string lang)
    {
        int step = state.StepIndex;
        switch (step)
        {
            case 1: _stateService.SetDraftField(fromPhone, "project", text); break;
            case 2: _stateService.SetDraftField(fromPhone, "site", text); break;
            case 3: _stateService.SetDraftField(fromPhone, "quantity", text); break;
            case 4: _stateService.SetDraftField(fromPhone, "mix", text); break;
            case 5: _stateService.SetDraftField(fromPhone, "date", text); break;
            case 6: _stateService.SetDraftField(fromPhone, "pump", text); break;
            default: _stateService.SetDraftField(fromPhone, "contact", text); break;
        }

        if (step < 7)
        {
            state.StepIndex++;
            await PromptNextStepHelpFieldAsync(fromPhone, lang, state.StepIndex);
        }
        else
        {
            await SendIntakeReviewCardAsync(fromPhone, lang);
        }
    }

    private async Task SubmitIntakeDraftAsync(string toPhone, string lang, int contactId, AppDbContext db)
    {
        var draft = _stateService.GetDraft(toPhone);
        var isBooking = draft.GetValueOrDefault("req_type") == "Delivery Booking";
        var category = isBooking ? "Booking" : "Quote";
        var dept = isBooking ? "Order Booking" : "Sales";

        var ticket = _ticketService.CreateTicket(
            toPhone, 
            category, 
            dept, 
            $"{category} for {draft.GetValueOrDefault("project", "Project")}", 
            draft, 
            draft.GetValueOrDefault("contact", toPhone));

        string confirmMsg;
        if (isBooking)
        {
            confirmMsg = lang == "ar"
                ? $"✅ تم استلام طلب التوريد الخاص بكم بنجاح.\n*الرقم المرجعي:* {ticket.TicketNumber}\n*الحالة:* بانتظار تأكيد واعتماد فريق حجز الطلبات.\nسنقوم بموافاتكم بالتفاصيل هنا بعد التدقيق. هذا الطلب لا يعتبر توريداً مؤكداً حتى يتم اعتماده."
                : $"✅ Your delivery request has been received.\n*Reference:* {ticket.TicketNumber}\n*Status:* Awaiting Order Booking confirmation.\nWe’ll update you here after review. This is not yet a confirmed delivery.";
        }
        else
        {
            confirmMsg = lang == "ar"
                ? $"✅ شكراً لكم — تم استلام طلب عرض السعر الخاص بكم.\n*الرقم المرجعي:* {ticket.TicketNumber}\n*الحالة:* قيد المراجعة من قبل فريق المبيعات والفحص الفني.\nسيقوم فريقنا بدراسة الطلب وموافاتكم هنا. 💚"
                : $"✅ Thank you — your quotation request is received.\n*Reference:* {ticket.TicketNumber}\n*Status:* Awaiting Sales / technical review.\nOur team will review it and update you here. 💚";
        }

        await _whatsApp.SendTextMessageAsync(toPhone, confirmMsg);
        _stateService.ClearDraft(toPhone);
        _stateService.SetStep(toPhone, "idle");
    }

    // ── 2. Orders & Deliveries Menu (Pages 9–13) ──────────────────────────────
    private async Task SendOrdersMenuAsync(string toPhone, string lang, int contactId, AppDbContext db)
    {
        var body = lang == "ar"
            ? "*ما الذي ترغبون في إجرائه؟* 🚚\nلمشكلة أثناء الصب أو تأخر شاحنة عاجلة، اختاروا دعم الصب العاجل."
            : "*What would you like to do?* 🚚\nFor a stopped pour or an urgent missing load, choose Urgent Pour Support.";

        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "deliv_status",        title = "حالة التوريد" } },
                new { type = "reply", reply = new { id = "deliv_change_cancel", title = "تعديل / إلغاء" } },
                new { type = "reply", reply = new { id = "deliv_urgent_pour",    title = "دعم الصب العاجل" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "deliv_status",        title = "Delivery Status" } },
                new { type = "reply", reply = new { id = "deliv_change_cancel", title = "Change / Cancel" } },
                new { type = "reply", reply = new { id = "deliv_urgent_pour",    title = "Urgent Pour Support" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, body, "Green Concrete Company CJSC", buttons);
    }

    private async Task SendDeliveryStatusPromptAsync(string toPhone, string lang)
    {
        var text = lang == "ar"
            ? "🚚 *لنتحقق من حالة التوريد*\nيرجى تزويدنا بالبيانات التالية:\n\n" +
              "🔎 رقم الطلب — أو اسم المشروع في حال عدم توفره:\n" +
              "📍 الموقع / المدينة:\n" +
              "❓ ما هو استفساركم بخصوص الشاحنة؟\n\n" +
              "إذا لم يكن رقم الطلب متوفراً، فإن اسم المشروع وتاريخ التوريد يساعدان فريقنا في تحديد مكانه."
            : "🚚 *Let’s check your delivery*\nCopy, fill in and send these lines:\n\n" +
              "🔎 Order number — or project name if unavailable:\n" +
              "📍 Site / city (only if not already saved):\n" +
              "❓ What do you need to check?\n\n" +
              "No order number? The project name and delivery date can help our team locate it.";

        await _whatsApp.SendTextMessageAsync(toPhone, text);
    }

    private async Task SendDeliveryResultCardAsync(string toPhone, string orderQuery, string lang)
    {
        var time = DateTime.Now.ToString("h:mm tt");
        var text = lang == "ar"
            ? $"🚚 *تحديث التوريد · {orderQuery}*\n\n" +
              $"الكمية المطلوبة: 40 م³\n" +
              $"الكمية المسلّمة: 24 م³\n" +
              $"المتبقي للتوريد: 16 م³\n" +
              $"الشاحنة القادمة: 8 م³ — تم خروجها من المحطة\n" +
              $"آخر تحديث: {time}، الرياض\n\n" +
              $"تقدير وقت الوصول الدقيق غير متاح آلياً الآن. هل ترغبون بأن يتواصل فريق العمليات معكم للتحقق؟"
            : $"🚚 *Delivery update · {orderQuery}*\n\n" +
              $"Ordered: 40 m³\n" +
              $"Delivered: 24 m³\n" +
              $"Remaining to deliver: 16 m³\n" +
              $"Next load: 8 m³ — dispatched\n" +
              $"Last updated: {time}, Riyadh\n\n" +
              $"An arrival estimate is not available yet. Would you like our Operations team to check?";

        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "deliv_ask_ops",     title = "طلب متابعة العمليات" } },
                new { type = "reply", reply = new { id = "deliv_urgent_pour", title = "دعم الصب العاجل" } },
                new { type = "reply", reply = new { id = "menu_main",         title = "القائمة الرئيسية" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "deliv_ask_ops",     title = "Ask Operations" } },
                new { type = "reply", reply = new { id = "deliv_urgent_pour", title = "Urgent Pour Support" } },
                new { type = "reply", reply = new { id = "menu_main",         title = "Main Menu" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, text, "Green Concrete Company CJSC", buttons);
    }

    private async Task RegisterOperationsEnquiryAsync(string toPhone, string lang, int contactId, AppDbContext db)
    {
        var ticket = _ticketService.CreateTicket(toPhone, "Delivery", "Operations", "Operations status inquiry", new Dictionary<string, string>());
        var msg = lang == "ar"
            ? $"📨 تم تسجيل استفساركم لدى فريق العمليات.\n*المرجع:* {ticket.TicketNumber}\n*الحالة:* بانتظار مسؤول العمليات.\nيمكنكم مواصلة كتابة أي تفاصيل هنا."
            : $"📨 Your enquiry has been registered with Operations.\n*Reference:* {ticket.TicketNumber}\n*Status:* Waiting for an Operations agent.\nYou can keep sharing details here.";

        await _whatsApp.SendTextMessageAsync(toPhone, msg);
        _stateService.SetStep(toPhone, "idle");
    }

    private async Task SendChangeCancelChoiceAsync(string toPhone, string lang)
    {
        var text = lang == "ar" ? "هل ترغبون في تعديل الطلب أم طلب الإلغاء؟" : "Change this order or request cancellation?";
        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "deliv_change", title = "تعديل الطلب" } },
                new { type = "reply", reply = new { id = "deliv_cancel", title = "إلغاء الطلب" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "deliv_change", title = "Change Order" } },
                new { type = "reply", reply = new { id = "deliv_cancel", title = "Cancel Order" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, text, "Green Concrete Company CJSC", buttons);
    }

    private async Task SendChangeOrderPromptAsync(string toPhone, string lang)
    {
        var text = lang == "ar"
            ? "✏️ *أخبرونا بالتعديل المطلوب*\n\n" +
              "🔎 رقم الطلب أو مرجع المشروع:\n" +
              "✏️ البند المطلوب تعديله + المطلوب الجديد:\n" +
              "📅 التاريخ / الوقت الجديد + المدينة:\n" +
              "📝 السبب إن رغبتم في إضافته:"
            : "✏️ *Tell us what needs to change*\n\n" +
              "🔎 Order / project reference:\n" +
              "✏️ Field to change + new requirement:\n" +
              "📅 Effective date/time + city:\n" +
              "📝 Reason, if helpful:";

        await _whatsApp.SendTextMessageAsync(toPhone, text);
    }

    private async Task SendOrderChangeReviewAsync(string toPhone, string text, string lang)
    {
        var body = lang == "ar"
            ? $"*مراجعة طلب التعديل*\nالتفاصيل المطلوبة: {text}\n\n*ملاحظة:* يخضع التعديل للموافقة والاعتماد؛ ويبقى الطلب الحالي سارياً كما هو حتى يتم تأكيده."
            : $"*Review request*\nRequested change: {text}\n\n*Notice:* Subject to approval; the current order remains unchanged until confirmed.";

        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "deliv_submit_change", title = "إرسال التعديل" } },
                new { type = "reply", reply = new { id = "deliv_change",        title = "تعديل البيانات" } },
                new { type = "reply", reply = new { id = "menu_main",           title = "الإبقاء على الطلب" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "deliv_submit_change", title = "Submit Change" } },
                new { type = "reply", reply = new { id = "deliv_change",        title = "Edit Request" } },
                new { type = "reply", reply = new { id = "menu_main",           title = "Keep Order" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, body, "Green Concrete Company CJSC", buttons);
    }

    private async Task SubmitOrderChangeAsync(string toPhone, string lang, int contactId, AppDbContext db)
    {
        var details = _stateService.GetDraft(toPhone).GetValueOrDefault("change_details", "Order Change");
        var ticket = _ticketService.CreateTicket(toPhone, "Change", "Operations", details, new Dictionary<string, string> { { "details", details } });

        var msg = lang == "ar"
            ? $"✅ تم استلام طلب التعديل {ticket.TicketNumber}.\n*الحالة:* بانتظار الاعتماد. سنوافيكم بالنتيجة هنا."
            : $"✅ Change request {ticket.TicketNumber} received.\n*Status:* Awaiting approval. We will confirm the outcome here.";

        await _whatsApp.SendTextMessageAsync(toPhone, msg);
        _stateService.SetStep(toPhone, "idle");
    }

    private async Task SendCancelOrderPromptAsync(string toPhone, string lang)
    {
        var text = lang == "ar"
            ? "يرجى تزويدنا بهذين التفصيلين:\n\n*🔎 رقم الطلب أو المشروع*\n*📝 سبب الإلغاء*\n\nإذا كانت هناك شاحنة في طريقها للموقع أو كان الصب جارياً، يرجى إبلاغنا فوراً."
            : "Please send these two details:\n\n*🔎 Order number or project*\n*📝 Reason for cancellation*\n\nIf a truck is already dispatched or a pour is in progress, tell us immediately.";

        await _whatsApp.SendTextMessageAsync(toPhone, text);
    }

    private async Task SendOrderCancelReviewAsync(string toPhone, string text, string lang)
    {
        var body = lang == "ar"
            ? $"*يرجى تأكيد طلب الإلغاء*\nالتفاصيل: {text}\n\nهذا الإجراء يطلب إلغاء طلب الخرسانة. ولا يدخل الإلغاء حيز التنفيذ حتى يؤكده فريقنا."
            : $"*Please confirm this cancellation request*\nDetails: {text}\n\nThis requests cancellation of the concrete order. It does not take effect until our team confirms.";

        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "deliv_submit_cancel", title = "طلب الإلغاء" } },
                new { type = "reply", reply = new { id = "menu_main",           title = "الإبقاء على الطلب" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "deliv_submit_cancel", title = "Request Cancellation" } },
                new { type = "reply", reply = new { id = "menu_main",           title = "Keep This Order" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, body, "Green Concrete Company CJSC", buttons);
    }

    private async Task SubmitOrderCancellationAsync(string toPhone, string lang, int contactId, AppDbContext db)
    {
        var details = _stateService.GetDraft(toPhone).GetValueOrDefault("cancel_details", "Cancellation");
        var ticket = _ticketService.CreateTicket(toPhone, "Cancel", "Operations", details, new Dictionary<string, string> { { "details", details } });

        var msg = lang == "ar"
            ? $"📨 تم استلام طلب الإلغاء {ticket.TicketNumber}.\n*الحالة:* بانتظار مراجعة الفريق.\nطلبكم لم يُعتمد كملغى بعد."
            : $"📨 Cancellation request {ticket.TicketNumber} received.\n*Status:* Awaiting team review.\nYour order is not yet confirmed as cancelled.";

        await _whatsApp.SendTextMessageAsync(toPhone, msg);
        _stateService.SetStep(toPhone, "idle");
    }

    private async Task HandleUrgentPourFlowAsync(string toPhone, string lang, int contactId, string incidentText, AppDbContext db)
    {
        var ticket = _ticketService.CreateTicket(toPhone, "Urgent", "24/7 Operations Command Center", incidentText, new Dictionary<string, string> { { "incident", incidentText } });

        var msg = lang == "ar"
            ? $"🚨 *أقوم بإعطاء الأولوية القصوى لهذا الطلب لدى مركز قيادة العمليات 24/7.*\n\n" +
              $"*الرقم المرجعي:* {ticket.TicketNumber}\n" +
              $"*الحالة:* بانتظار موظف العمليات الآن.\n" +
              $"يمكنكم الاستمرار في مشاركة أي تفاصيل هنا.\n" +
              $"📞 *دعم العمليات المباشر:* 8001000162"
            : $"🚨 *I’m prioritising this for our 24/7 Operations Command Center.*\n\n" +
              $"*Reference:* {ticket.TicketNumber}\n" +
              $"*Status:* Waiting for an Operations agent.\n" +
              $"You can continue sharing details here.\n" +
              $"📞 *Direct Operations support:* 800 100 0162";

        await _whatsApp.SendTextMessageAsync(toPhone, msg);
        _stateService.SetHumanAgentActive(toPhone, true);
    }

    // ── 3. Customer Support Submenus (Pages 14–18) ────────────────────────────
    private async Task SendSupportMenuAsync(string toPhone, string lang, int contactId, AppDbContext db)
    {
        var body = lang == "ar"
            ? "*ما الذي ترغبون بالمساعدة به؟* 🛠️\nاختاروا الخيار الأنسب أو اكتبوا وصف المشكلة بكلماتكم الخاصة."
            : "*What would you like help with?* 🛠️\nChoose the closest option. You can also describe the issue in your own words.";

        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "supp_quality",   title = "الجودة والتقارير" } },
                new { type = "reply", reply = new { id = "supp_invoices",  title = "الفواتير والمستندات" } },
                new { type = "reply", reply = new { id = "supp_complaint", title = "الشكاوى والملاحظات" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "supp_quality",   title = "Quality & Reports" } },
                new { type = "reply", reply = new { id = "supp_invoices",  title = "Invoices & Docs" } },
                new { type = "reply", reply = new { id = "supp_complaint", title = "Complaint / Feedback" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, body, "Green Concrete Company CJSC", buttons);
    }

    private async Task SendQualitySubmenuAsync(string toPhone, string lang)
    {
        var body = lang == "ar" ? "*ما نوع المساعدة التي تحتاجونها في قسم الجودة؟* 🧪" : "*What would you like help with?* 🧪";
        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "qc_report",  title = "طلب تقرير" } },
                new { type = "reply", reply = new { id = "qc_concern", title = "ملاحظة على الجودة" } },
                new { type = "reply", reply = new { id = "qc_tech",    title = "استفسار فني" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "qc_report",  title = "Request a Report" } },
                new { type = "reply", reply = new { id = "qc_concern", title = "Quality Concern" } },
                new { type = "reply", reply = new { id = "qc_tech",    title = "Technical Enquiry" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, body, "Green Concrete Company CJSC", buttons);
    }

    private async Task SendReportIntakePromptAsync(string toPhone, string lang)
    {
        var text = lang == "ar"
            ? "🧪 *لنبحث لكم عن التقرير الصحيح*\nانسخوا البنود وأرسلوها:\n\n" +
              "🏢 اسم المشروع:\n" +
              "🔎 مرجع العينة / التوريد / التقرير إن وُجد:\n" +
              "🧪 التقرير المطلوب (مثال: تقرير كسر المكعبات 28 يوماً):\n" +
              "📅 تاريخ أخذ العينة أو التوريد إن وُجد:"
            : "🧪 *Let’s find the right report*\nCopy, fill in and send these lines:\n\n" +
              "🏢 Project name:\n" +
              "🔎 Sample / delivery / report reference, if known:\n" +
              "🧪 Report needed (for example, 28-day cube test):\n" +
              "📅 Sampling or delivery date, if known:";

        await _whatsApp.SendTextMessageAsync(toPhone, text);
    }

    private async Task SendQualityConcernPromptAsync(string toPhone, string lang)
    {
        var text = lang == "ar"
            ? "🧪 *يرجى توضيح ملاحظة الجودة*\nانسخوا البنود وأرسلوها:\n\n" +
              "🏢 مرجع المشروع / الطلب / سند التسليم:\n" +
              "📍 موقع المشروع:\n" +
              "📝 ما هي المشكلة ومتى حدثت؟\n" +
              "🚧 هل الصب جاري الآن؟ نعم / لا:\n" +
              "📎 صورة / سند التسليم إن وُجد:\n\n" +
              "في حال كان الصب جارياً، سنقوم بإبلاغ *العمليات ومراقبة الجودة* فوراً."
            : "🧪 *Please share the quality concern*\nCopy, fill in and send these lines:\n\n" +
              "🏢 Project / order or delivery reference:\n" +
              "📍 Site location, if not already known:\n" +
              "📝 What is the concern, and when did it happen?\n" +
              "🚧 Is the pour currently in progress? Yes / No:\n" +
              "📎 Photo / delivery note, if available:\n\n" +
              "For an ongoing pour, we will alert *Operations and Quality Control* immediately.";

        await _whatsApp.SendTextMessageAsync(toPhone, text);
    }

    private async Task SendTechnicalEnquiryPromptAsync(string toPhone, string lang)
    {
        var text = lang == "ar"
            ? "🧪 *استفسار فني*\nيرجى مشاركة المشروع، والاستفسار الفني، وأي مواصفات أو مخططات ذات صلة.\n\n*ملاحظة هامة:* سيراجع فريقنا الفني المتطلبات؛ علماً بأن خضراء لا تقوم باختيار أو اعتماد خلطات الخرسانة بشكل مستقل."
            : "🧪 *Technical enquiry*\nPlease share your project, the technical question and any relevant specification or drawing.\n\n*Notice:* Our technical team will review the requirement; Khadra will not independently select or approve a mix.";

        await _whatsApp.SendTextMessageAsync(toPhone, text);
    }

    private async Task SendInvoicesSubmenuAsync(string toPhone, string lang)
    {
        var body = lang == "ar" ? "أي مستند تحتاجون؟ 📄" : "Which document do you need? 📄";
        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "doc_inv",  title = "فاتورة ضريبية" } },
                new { type = "reply", reply = new { id = "doc_dn",   title = "سند تسليم" } },
                new { type = "reply", reply = new { id = "doc_stmt", title = "كشف حساب" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "doc_inv",  title = "Invoice" } },
                new { type = "reply", reply = new { id = "doc_dn",   title = "Delivery Note" } },
                new { type = "reply", reply = new { id = "doc_stmt", title = "Account Statement" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, body, "Green Concrete Company CJSC", buttons);
    }

    private async Task SendInvoiceDocPromptAsync(string toPhone, string lang)
    {
        var text = lang == "ar"
            ? "📄 *طلب مستند / فاتورة*\nانسخوا البنود وأرسلوها:\n\n" +
              "🏢 اسم الشركة / المشروع:\n" +
              "🔎 مرجع الفاتورة أو سند التسليم إن وُجد:\n" +
              "📅 التاريخ أو النطاق الزمني:\n" +
              "📝 ما الذي تحتاجون التأكد منه؟\n\n" +
              "سنقوم بمطابقة الصلاحيات وتأكيد السند قبل مشاركة المستندات المالية."
            : "📄 *Let’s check your document request*\nCopy, fill in and send these lines:\n\n" +
              "🏢 Company / project:\n" +
              "🔎 Invoice / delivery reference, if known:\n" +
              "📅 Relevant date or date range:\n" +
              "📝 What is missing or needs checking?\n\n" +
              "We will verify your authority before sharing customer documents.";

        await _whatsApp.SendTextMessageAsync(toPhone, text);
    }

    private async Task SendComplaintSubmenuAsync(string toPhone, string lang)
    {
        var body = lang == "ar" ? "هل ترغبون في تقديم شكوى أم مشاركة ملاحظات؟" : "Would you like to report an issue or share feedback?";
        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "supp_issue",    title = "تقديم شكوى" } },
                new { type = "reply", reply = new { id = "supp_feedback", title = "مشاركة ملاحظة" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "supp_issue",    title = "Report an Issue" } },
                new { type = "reply", reply = new { id = "supp_feedback", title = "Share Feedback" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, body, "Green Concrete Company CJSC", buttons);
    }

    private async Task SendComplaintPromptAsync(string toPhone, string lang)
    {
        var text = lang == "ar"
            ? "📝 *ساعدونا في فهم المشكلة*\nانسخوا البنود وأرسلوها:\n\n" +
              "🏢 المشروع / الطلب إن وُجد:\n" +
              "📝 ماذا حدث ومتى؟\n" +
              "🎯 ما المساعدة أو الحل الذي ترغبون به؟\n" +
              "📎 صورة أو مستند إن توفر:"
            : "📝 *Help us understand the issue*\nCopy, fill in and send these lines:\n\n" +
              "🏢 Project / order, if relevant:\n" +
              "📝 What happened + when:\n" +
              "🎯 What help or outcome would you like?\n" +
              "📎 Photo/document, if available:";

        await _whatsApp.SendTextMessageAsync(toPhone, text);
    }

    // ── 4. Company Profile Document Delivery (Pages 19, 28) ───────────────────
    private async Task SendCompanyProfileDocumentAsync(string toPhone, string lang, int contactId, AppDbContext db)
    {
        var mediaId = _config["WhatsApp:CompanyProfileMediaId"] ?? "963849266281013";
        var caption = lang == "ar"
            ? "📘 تفضلوا الملف التعريفي لشركة جرين للخرسانة الجاهزة. 💚"
            : "📘 Please find attached the Green Concrete Company Profile. 💚";

        // Step 1: Send the actual PDF document
        await _whatsApp.SendDocumentMessageAsync(toPhone, mediaId, "Green Concrete Company Profile.pdf", caption);

        // Step 2: Follow-up question with interactive buttons (matching Page 19)
        var followUp = lang == "ar"
            ? "هل ترغبون في طلب عرض سعر أو التواصل مع فريقنا؟"
            : "Would you like a quotation or help from our team?";

        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "quote_get_quote",  title = "طلب عرض سعر" } },
                new { type = "reply", reply = new { id = "team_agent",        title = "التحدث مع موظف" } },
                new { type = "reply", reply = new { id = "menu_main",         title = "القائمة الرئيسية" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "quote_get_quote",  title = "Get a Quotation" } },
                new { type = "reply", reply = new { id = "team_agent",        title = "Live Agent" } },
                new { type = "reply", reply = new { id = "menu_main",         title = "Main Menu" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, followUp, "Green Concrete Company CJSC", buttons);
    }

    // ── 5. Talk to Our Team Submenus (Pages 20–23) ────────────────────────────
    private async Task SendTalkToTeamMenuAsync(string toPhone, string lang, int contactId, AppDbContext db)
    {
        var body = lang == "ar" ? "*نحن هنا لمساعدتكم.* 💚\nكيف تفضلون التواصل مع فريقنا؟" : "*We’re here to help.* 💚\nHow would you like to reach our team?";
        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "team_agent",    title = "موظف مباشر" } },
                new { type = "reply", reply = new { id = "team_numbers",  title = "أرقام التواصل" } },
                new { type = "reply", reply = new { id = "team_callback", title = "طلب اتصال" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "team_agent",    title = "Live Agent" } },
                new { type = "reply", reply = new { id = "team_numbers",  title = "Contact Numbers" } },
                new { type = "reply", reply = new { id = "team_callback", title = "Request a Callback" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, body, "Green Concrete Company CJSC", buttons);
    }

    private async Task HandleLiveAgentTriageAsync(string toPhone, string lang, int contactId, AppDbContext db)
    {
        _stateService.SetStep(toPhone, "live_agent_topic");
        var prompt = lang == "ar"
            ? "بكل سرور. 💬 *ما الذي ترغبون بالمساعدة به؟*"
            : "Of course. 💬 *What would you like help with?*";
        await _whatsApp.SendTextMessageAsync(toPhone, prompt);
    }

    private async Task HandleLiveAgentDirectAsync(string toPhone, string lang, string dept, int contactId, AppDbContext db)
    {
        var ticket = _ticketService.CreateTicket(toPhone, "Support", dept, $"Direct transfer to {dept}", new Dictionary<string, string>());
        var waitMsg = lang == "ar"
            ? $"تمت إضافة محادثتكم إلى قائمة انتظار فريق {dept}.\nالرقم المرجعي: {ticket.TicketNumber}\nيمكنكم مشاركة تفاصيل طلبكم هنا أثناء الربط مع الموظف."
            : $"Your chat is waiting for a {dept} agent.\nReference: {ticket.TicketNumber}\nYou can continue sharing your project details here while we connect you.";

        await _whatsApp.SendTextMessageAsync(toPhone, waitMsg);
        _stateService.SetHumanAgentActive(toPhone, true);
    }

    private async Task SendContactNumbersCardAsync(string toPhone, string lang)
    {
        var text = lang == "ar"
            ? "📞 *طرق التواصل مع شركة جرين للخرسانة*\n\n" +
              "🚚 *مركز قيادة العمليات 24/7*\n" +
              "التوريدات وحركة الشاحنات والصب الجاري:\n" +
              "800 100 0162\n\n" +
              "🏢 *الإدارة العامة*\n" +
              "الاستفسارات العامة وإدارة الشركة:\n" +
              "9200 31086\n\n" +
              "هل تفضلون المساعدة هنا عبر المحادثة؟"
            : "📞 *Green Concrete contact routes*\n\n" +
              "🚚 *24/7 Operations Command Center*\n" +
              "Deliveries, dispatch and ongoing pours:\n" +
              "800 100 0162\n\n" +
              "🏢 *Head Office*\n" +
              "General office and company enquiries:\n" +
              "9200 31086\n\n" +
              "Prefer help here? Choose Live Agent, or request a callback.";

        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "team_agent",    title = "موظف مباشر" } },
                new { type = "reply", reply = new { id = "team_callback", title = "طلب اتصال" } },
                new { type = "reply", reply = new { id = "menu_main",     title = "القائمة الرئيسية" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "team_agent",    title = "Live Agent" } },
                new { type = "reply", reply = new { id = "team_callback", title = "Request a Callback" } },
                new { type = "reply", reply = new { id = "menu_main",     title = "Main Menu" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, text, "Green Concrete Company CJSC", buttons);
    }

    private async Task SendCallbackPromptAsync(string toPhone, string lang)
    {
        var text = lang == "ar"
            ? "☎️ *لنجهز طلب إعادة الاتصال*\nانسخوا البنود وأرسلوها:\n\n" +
              "👤 الاسم:\n" +
              "💬 سبب الاتصال / الفريق المطلوب:\n" +
              "📅 الموعد والوقت المناسب للاتصال + المدينة:\n" +
              "📞 استخدم هذا الرقم للواتساب، أو اذكر رقماً بديلاً:\n\n" +
              "الوقت المفضل هو طلب وسيقوم فريقنا بتأكيد توفره."
            : "☎️ *Let’s arrange a callback request*\nCopy, fill in and send these lines:\n\n" +
              "👤 Your name (only if not already known):\n" +
              "💬 Reason / team you need:\n" +
              "📅 Preferred callback date and time + city:\n" +
              "📞 Use this WhatsApp number, or provide another number:\n\n" +
              "The preferred time is a request, not a confirmed appointment. Our team will confirm availability.";

        await _whatsApp.SendTextMessageAsync(toPhone, text);
    }

    private async Task SendCallbackReviewAsync(string toPhone, string text, string lang)
    {
        var body = lang == "ar"
            ? $"📋 *يرجى مراجعة بيانات طلب الاتصال*\nالتفاصيل: {text}\nالرقم: {toPhone}"
            : $"📋 *Please check your callback request*\nDetails: {text}\nNumber: {toPhone}";

        var buttons = lang == "ar"
            ? new object[]
            {
                new { type = "reply", reply = new { id = "callback_confirm", title = "تأكيد طلب الاتصال" } },
                new { type = "reply", reply = new { id = "team_callback",    title = "تعديل البيانات" } }
            }
            : new object[]
            {
                new { type = "reply", reply = new { id = "callback_confirm", title = "Confirm Callback" } },
                new { type = "reply", reply = new { id = "team_callback",    title = "Edit Details" } }
            };

        await _whatsApp.SendInteractiveButtonMessageAsync(toPhone, null, body, "Green Concrete Company CJSC", buttons);
    }

    private async Task SubmitCallbackAsync(string toPhone, string lang, int contactId, AppDbContext db)
    {
        var details = _stateService.GetDraft(toPhone).GetValueOrDefault("callback_raw", "Callback request");
        var ticket = _ticketService.CreateTicket(toPhone, "Callback", "Sales / Operations", details, new Dictionary<string, string> { { "details", details } });

        var msg = lang == "ar"
            ? $"✅ تم استلام طلب الاتصال {ticket.TicketNumber}.\n*الحالة:* بانتظار تعيين الموظف.\nسيقوم الفريق بتأكيد الموعد والتواصل معكم. 💚"
            : $"✅ Callback request {ticket.TicketNumber} received.\n*Status:* Awaiting assignment.\nThe team will confirm availability. 💚";

        await _whatsApp.SendTextMessageAsync(toPhone, msg);
        _stateService.SetStep(toPhone, "idle");
    }

    // ── Case Closure & Feedback (Page 24) ─────────────────────────────────────
    private async Task SendCsatRatingListAsync(string toPhone, string lang)
    {
        var body = lang == "ar"
            ? "💚 شكراً لتواصلكم مع شركة جرين للخرسانة.\nما مدى رضاكم عن مستوى الخدمة التي تلقيتموها؟\n(1 = غير راضٍ تماماً · 5 = راضٍ جداً)"
            : "💚 Thank you for contacting Green Concrete.\nHow satisfied are you with the support you received?\n(1 = Very dissatisfied · 5 = Very satisfied)";

        var buttonText = lang == "ar" ? "تقييم الخدمة" : "Rate Our Support";
        var sectionTitle = lang == "ar" ? "خيارات التقييم" : "Rating list";

        object[] rows = lang == "ar"
            ? new object[]
            {
                new { id = "rating_5", title = "5 — راضٍ جداً ⭐⭐⭐⭐⭐",   description = "خدمة ممتازة" },
                new { id = "rating_4", title = "4 — راضٍ ⭐⭐⭐⭐",         description = "خدمة جيدة جداً" },
                new { id = "rating_3", title = "3 — محايد ⭐⭐⭐",          description = "خدمة مقبولة" },
                new { id = "rating_2", title = "2 — غير راضٍ ⭐⭐",        description = "تحتاج إلى تحسين" },
                new { id = "rating_1", title = "1 — غير راضٍ تماماً ⭐",   description = "تجربة غير مرضية" }
            }
            : new object[]
            {
                new { id = "rating_5", title = "5 — Very satisfied ⭐⭐⭐⭐⭐", description = "Excellent support" },
                new { id = "rating_4", title = "4 — Satisfied ⭐⭐⭐⭐",      description = "Good experience" },
                new { id = "rating_3", title = "3 — Neutral ⭐⭐⭐",        description = "Average support" },
                new { id = "rating_2", title = "2 — Dissatisfied ⭐⭐",     description = "Needs improvement" },
                new { id = "rating_1", title = "1 — Very dissatisfied ⭐",  description = "Unsatisfactory experience" }
            };

        var sections = new object[] { new { title = sectionTitle, rows } };
        await _whatsApp.SendInteractiveListMessageAsync(toPhone, body, "Green Concrete Company CJSC", buttonText, sections);
    }

    private string InferDepartment(string text)
    {
        if (text.Contains("price", StringComparison.OrdinalIgnoreCase) || text.Contains("quote", StringComparison.OrdinalIgnoreCase) || text.Contains("سعر", StringComparison.OrdinalIgnoreCase) || text.Contains("عرض", StringComparison.OrdinalIgnoreCase))
            return "Sales";
        if (text.Contains("truck", StringComparison.OrdinalIgnoreCase) || text.Contains("pump", StringComparison.OrdinalIgnoreCase) || text.Contains("صب", StringComparison.OrdinalIgnoreCase) || text.Contains("شاحنة", StringComparison.OrdinalIgnoreCase))
            return "Operations";
        if (text.Contains("crack", StringComparison.OrdinalIgnoreCase) || text.Contains("slump", StringComparison.OrdinalIgnoreCase) || text.Contains("جودة", StringComparison.OrdinalIgnoreCase) || text.Contains("كسر", StringComparison.OrdinalIgnoreCase))
            return "Quality Control";
        if (text.Contains("invoice", StringComparison.OrdinalIgnoreCase) || text.Contains("فاتورة", StringComparison.OrdinalIgnoreCase) || text.Contains("حساب", StringComparison.OrdinalIgnoreCase))
            return "Accounts";
        return "Customer Service";
    }

    private void ResetInactivityTimer(string phone, string lang)
    {
        int timeoutMinutes = _config.GetValue<int>("ConversationTimeout:TimeoutMinutes", 5);
        _timerService.StartOrResetTimer(
            phone,
            TimeSpan.FromMinutes(timeoutMinutes),
            onTimeout: async () =>
            {
                var state = _stateService.GetState(phone);
                var activeTicket = state.ActiveTicketNumber;

                string textContent;
                if (!string.IsNullOrEmpty(activeTicket))
                {
                    textContent = lang == "ar"
                        ? $"نود إعلامكم بأننا قمنا بإيقاف هذه المحادثة مؤقتاً في انتظار بياناتكم. يبقى طلبكم بالمرجع {activeTicket} مسجلاً لدينا. يرجى الرد هنا في أي وقت للمتابعة."
                        : $"We’ve paused this chat while awaiting your information. Request {activeTicket} remains recorded. Reply here to continue.";
                }
                else
                {
                    textContent = lang == "ar"
                        ? "شكرًا لتواصلكم مع شركة جرين للخرسانة الجاهزة 💚\nإذا احتجتم أي مساعدة لاحقًا، لا تترددوا في العودة إلينا.\nنتمنى لكم يومًا سعيدًا!"
                        : "Thank you for contacting Green Concrete Company 💚\nIf you need any further assistance, feel free to reach out again.\nHave a wonderful day!";
                }

                var buttons = lang == "ar"
                    ? new object[] { new { type = "reply", reply = new { id = "menu_main", title = "القائمة الرئيسية" } } }
                    : new object[] { new { type = "reply", reply = new { id = "menu_main", title = "Main menu" } } };

                await _whatsApp.SendInteractiveButtonMessageAsync(phone, null, textContent, "Green Concrete Company CJSC", buttons);
                _timerService.MarkSessionEnded(phone);
            });
    }

    // ── Status Tracking ───────────────────────────────────────────────────────
    private async Task HandleStatusUpdateAsync(AppDbContext db, MessageStatus status)
    {
        _logger.LogInformation("Status update: {Status} for message {Id}", status.Status, status.Id);
        try
        {
            var message = await db.Messages.FirstOrDefaultAsync(m => m.WhatsAppMessageId == status.Id);
            if (message != null)
            {
                message.Status = status.Status;
                await db.SaveChangesAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "DB Status update failed.");
        }
    }

    private void LogFatalError(Exception ex)
    {
        try
        {
            var logPath = Path.Combine(AppContext.BaseDirectory, "error_log.txt");
            var errEntry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] ❌ [CONTROLLER FATAL ERROR]\n  Details: {ex.Message}\n  Stack: {ex.StackTrace}\n------------------------------------------------------------\n";
            System.IO.File.AppendAllText(logPath, errEntry);
        }
        catch { }
    }
}
