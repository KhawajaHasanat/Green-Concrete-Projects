using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Khadra.Dashboard.Models;

namespace Khadra.Dashboard.Services;

/// <summary>
/// Khadra Agentic AI Engine — Intelligent, domain-aware customer support & sales agent
/// for Green Concrete CJSC WhatsApp Operations Hub.
/// </summary>
public class KhadraAgenticService
{
    private static readonly Regex ArabicRegex = new(@"[\u0600-\u06FF]", RegexOptions.Compiled);

    public AgenticDraftResult GenerateAgenticReply(
        string customerName,
        string phoneNumber,
        string department,
        string? ticketNumber,
        string? ticketSummary,
        List<MessageItemDto>? history,
        bool signAsKhadraAi = true)
    {
        // 1. Gather all recent incoming text from customer
        var recentIncoming = history?
            .Where(m => m.Direction.Equals("incoming", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(m => m.Timestamp)
            .Take(4)
            .Select(m => m.Body)
            .ToList() ?? new List<string>();

        var contextText = string.Join(" ", recentIncoming) + " " + (ticketSummary ?? "");
        bool isArabic = IsArabicText(contextText);

        var intent = DetectIntent(contextText, department);
        var replySb = new StringBuilder();

        string greeting = isArabic
            ? (!string.IsNullOrWhiteSpace(customerName) && customerName != phoneNumber ? $"مرحباً بك أستاذ {customerName}،" : "أهلاً ومرحباً بك،")
            : (!string.IsNullOrWhiteSpace(customerName) && customerName != phoneNumber ? $"Dear {customerName}," : "Dear Valued Client,");

        switch (intent)
        {
            case "Quotation":
                if (isArabic)
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("يسعدنا في **شركة الخرسانة الخضراء (Green Concrete)** تزويدكم بأفضل عروض الأسعار التنافسية لخلطات الخرسانة الجاهزة المعتمدة (C20 إلى C50).");
                    replySb.AppendLine();
                    replySb.AppendLine("لتجهيز عرض السعر الدقيق والمواصفات الفنية فوراً، نرجو التكرم بتحديد الآتي:");
                    replySb.AppendLine("1. **رتبة الخرسانة المطلوبة** (مثال: C35 OPC أو C40 SRC المقاوم للأملاح).");
                    replySb.AppendLine("2. **الكمية التقديرية** (بالمتر المكعب m³).");
                    replySb.AppendLine("3. **موقع المشروع** والمدينة لتحديد أقرب محطة خلط مركزية وتوفير مضخات الصب.");
                    replySb.AppendLine();
                    replySb.AppendLine("مهندس المبيعات جاهز فوراً لإصدار العرض المالي والفني المعتمد.");
                }
                else
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("Thank you for reaching out to **Green Concrete Company CJSC** for ready-mix concrete solutions.");
                    replySb.AppendLine();
                    replySb.AppendLine("To provide you with an exact quotation and certified technical submittal, please confirm:");
                    replySb.AppendLine("1. **Required Mix Grade** (e.g., C30, C35 OPC, or C40 SRC Sulfate Resistant).");
                    replySb.AppendLine("2. **Estimated Pour Volume** (m³).");
                    replySb.AppendLine("3. **Project Site Location** to route dispatch from our nearest batching plant.");
                    replySb.AppendLine();
                    replySb.AppendLine("Our Commercial Sales Engineer is prepared to issue your official proposal immediately.");
                }
                break;

            case "UrgentPour":
                if (isArabic)
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("⚠️ **تم استلام بلاغ الصب العاجل وتمريره فوراً إلى غرفة التحكم والعمليات المركزية (24/7 Operations Command Center)**.");
                    if (!string.IsNullOrWhiteSpace(ticketNumber))
                    {
                        replySb.AppendLine($"رقم التذكرة المرجعية: **{ticketNumber}**");
                    }
                    replySb.AppendLine();
                    replySb.AppendLine("• يتم الآن التنسيق المباشر مع محطة الخلط ومسؤول حركة الخلاطات والمضخات لتفادي أي تأخير وضمان استمرارية الصب بالموقع.");
                    replySb.AppendLine("• في حال وجود استفسار طارئ جداً، يمكنكم التواصل المباشر مع مشرف العمليات على مدار الساعة عبر الهاتف: **+966 55 638 4484**.");
                }
                else
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("⚠️ **Your urgent pour inquiry has been escalated directly to our 24/7 Operations Command Center**.");
                    if (!string.IsNullOrWhiteSpace(ticketNumber))
                    {
                        replySb.AppendLine($"Ticket Reference: **{ticketNumber}**");
                    }
                    replySb.AppendLine();
                    replySb.AppendLine("• Our dispatch supervisor is coordinating transit mixers and pump allocations immediately to ensure uninterrupted pouring on site.");
                    replySb.AppendLine("• For critical real-time site updates, our Operations Hotline is reachable 24/7 at **+966 55 638 4484**.");
                }
                break;

            case "QualitySpec":
                if (isArabic)
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("بخصوص استفساركم الفني عن **جودة الخرسانة واعتمادات الخلطات (QC & Mix Designs)**:");
                    replySb.AppendLine("• جميع خلطات الخرسانة الخضراء مطابقة للمواصفات السعودية (SASO) والكود الأمريكي (ASTM/ACI).");
                    replySb.AppendLine("• نوفر خلطات عالية التحمل (High-Strength Concrete) وإضافات السيليكا فوم والمايكرو فايبر لتقليل الانكماش، مع تقارير كسر المكعبات وهبوط الخرسانة (Slump Test).");
                    replySb.AppendLine("يسر مهندس الجودة وتأكيد الجودة (QC Team) مشاركة بطاقة اعتماد الخلطة الفنية لمشروعكم.");
                }
                else
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("Regarding your technical enquiry on **Concrete Quality & Certified Mix Designs**:");
                    replySb.AppendLine("• All Green Concrete mixes comply strictly with SASO and ASTM/ACI standards.");
                    replySb.AppendLine("• We supply high-performance concrete with silica fume, fly ash, and micro-synthetic fibers for durability, backed by certified 7 & 28-day compressive strength test reports.");
                    replySb.AppendLine("Our Quality Control engineering department is reviewing your specifications to provide the verified submittal sheet.");
                }
                break;

            case "Invoices":
                if (isArabic)
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("تم استلام استفساركم بخصوص **الفواتير والمطالبات المالية وسندات التسليم (Delivery Notes)**.");
                    replySb.AppendLine("• فريق الحسابات والمطالبات يقوم الآن بمطابقة سندات التوريد والتحقق من حسابكم المسجل لدينا في نظام AION ERP.");
                    replySb.AppendLine("سيتم إرسال كشف الحساب والفواتير الضريبية المعتمدة بصيغة PDF فوراً.");
                }
                else
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("We have received your enquiry regarding **Billing, Tax Invoices, and Delivery Notes (DNs)**.");
                    replySb.AppendLine("• Our Finance & Accounts department is cross-referencing your site delivery vouchers in AION ERP.");
                    replySb.AppendLine("The requested tax invoice and statement of account will be shared with you shortly in PDF format.");
                }
                break;

            case "CompanyProfile":
                if (isArabic)
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("يسعدنا إطلاعكم على **الملف التعريفي الرسمي لشركة الخرسانة الخضراء (Company Profile)**.");
                    replySb.AppendLine("يتضمن الملف: القدرات الإنتاجية لمحطات الخلط، أسطول شاحنات الخلاطات والمضخات المتطورة، سابقة الأعمال بالمشاريع الكبرى في المملكة، واعتمادات الجودة والأيزو.");
                    replySb.AppendLine("الملف متاح للمعاينة والتحميل الفوري، ويسرنا تلبية جميع متطلبات مشاريعكم.");
                }
                else
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("It is our pleasure to share the official **Green Concrete Company Profile** with you.");
                    replySb.AppendLine("The profile highlights our batching plant capacities, modern fleet of transit mixers and high-reach mobile pumps, flagship GCC infrastructure project deliveries, and ISO certifications.");
                    replySb.AppendLine("We look forward to serving your upcoming concrete requirements.");
                }
                break;

            case "Callback":
                if (isArabic)
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("تم تسجيل طلب **معاودة الاتصال والاستشارة الفنية** بنجاح.");
                    replySb.AppendLine("يقوم أحد مهندسينا المختصين بمراجعة استفساركم وسيتواصل معكم هاتفياً في أقرب وقت عبر هذا الرقم.");
                    replySb.AppendLine("نشكر لكم ثقتكم الدائمة في الخرسانة الخضراء.");
                }
                else
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("Your **request for a callback & technical consultation** has been recorded successfully.");
                    replySb.AppendLine("Our dedicated engineering consultant will contact you by phone shortly on this number.");
                    replySb.AppendLine("Thank you for your partnership with Green Concrete Company.");
                }
                break;

            default:
                if (isArabic)
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("أهلاً بكم في **شركة الخرسانة الخضراء (Green Concrete)**. نحن سعداء بتواصلكم ومستعدون لخدمتكم.");
                    replySb.AppendLine("كيف يمكننا مساعدتكم اليوم بخصوص طلبات الخرسانة، حجوزات الصب، أو الاستفسارات الفنية لمشاريعكم؟");
                }
                else
                {
                    replySb.AppendLine(greeting);
                    replySb.AppendLine("Welcome to **Green Concrete Company CJSC**. We are delighted to assist you.");
                    replySb.AppendLine("How can we assist you today with your ready-mix supply, pour bookings, or technical project inquiries?");
                }
                break;
        }

        if (signAsKhadraAi)
        {
            replySb.AppendLine();
            replySb.Append(isArabic
                ? "— 🤖 **المساعد الذكي خضرة** | شركة الخرسانة الخضراء"
                : "— 🤖 **Khadra AI Agent** | Green Concrete Company CJSC");
        }

        return new AgenticDraftResult
        {
            SuggestedText = replySb.ToString(),
            DetectedIntent = intent,
            Language = isArabic ? "ar" : "en",
            RecommendedAction = GetRecommendedAction(intent, isArabic),
            Department = department
        };
    }

    private static string DetectIntent(string text, string department)
    {
        var t = text.ToLowerInvariant();

        if (t.Contains("urgent") || t.Contains("عاجل") || t.Contains("pour") || t.Contains("pump") ||
            t.Contains("مضخة") || t.Contains("صب") || t.Contains("توقف") || t.Contains("تأخر") ||
            department.Equals("OperationSupport", StringComparison.OrdinalIgnoreCase))
        {
            if (t.Contains("urgent") || t.Contains("عاجل") || t.Contains("توقف") || t.Contains("مضخة"))
                return "UrgentPour";
        }

        if (t.Contains("quote") || t.Contains("price") || t.Contains("cost") || t.Contains("سعر") ||
            t.Contains("عرض") || t.Contains("كم سعر") || t.Contains("تكلفة") || t.Contains("order") ||
            t.Contains("حجز") || t.Contains("طلب") || department.Equals("OrderBooking", StringComparison.OrdinalIgnoreCase))
        {
            return "Quotation";
        }

        if (t.Contains("quality") || t.Contains("spec") || t.Contains("slump") || t.Contains("c35") ||
            t.Contains("c40") || t.Contains("c50") || t.Contains("خلطة") || t.Contains("جودة") ||
            t.Contains("هبوط") || t.Contains("كسر") || t.Contains("مواصفات"))
        {
            return "QualitySpec";
        }

        if (t.Contains("invoice") || t.Contains("bill") || t.Contains("vat") || t.Contains("فاتورة") ||
            t.Contains("حساب") || t.Contains("ضريبة") || t.Contains("مطالبة") || t.Contains("dn-"))
        {
            return "Invoices";
        }

        if (t.Contains("profile") || t.Contains("catalog") || t.Contains("بروفايل") || t.Contains("ملف"))
        {
            return "CompanyProfile";
        }

        if (t.Contains("call") || t.Contains("اتصال") || t.Contains("تواصل") || t.Contains("مهندس") ||
            t.Contains("هاتف") || t.Contains("كلمني") || department.Equals("Helpdesk", StringComparison.OrdinalIgnoreCase))
        {
            return "Callback";
        }

        return "General";
    }

    private static string GetRecommendedAction(string intent, bool isArabic)
    {
        return intent switch
        {
            "Quotation"      => isArabic ? "إصدار عرض سعر خرسانة جاهزة" : "Draft Quotation & Mix Submittal",
            "UrgentPour"     => isArabic ? "تصعيد فوري لغرفة العمليات المركزية" : "Urgent Operations Escalation",
            "QualitySpec"    => isArabic ? "مشاركة بطاقة اعتماد الخلطة الفنية" : "Share Quality Mix Design Sheet",
            "Invoices"       => isArabic ? "إرسال الفاتورة وسندات التسليم" : "Send Tax Invoice & Delivery Vouchers",
            "CompanyProfile" => isArabic ? "إرسال الملف التعريفي للشركة PDF" : "Dispatch Company Profile PDF",
            "Callback"       => isArabic ? "تأكيد معاودة الاتصال بالعميل" : "Confirm Technical Callback",
            _                => isArabic ? "رد ترحيبي واستكشاف الاحتياج" : "General Customer Engagement"
        };
    }

    public static bool IsArabicText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        return ArabicRegex.IsMatch(text);
    }
}
