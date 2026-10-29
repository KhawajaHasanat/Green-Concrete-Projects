using System.Text.RegularExpressions;
using CRM.Shared.DTOs;

namespace CRM.Shared.Utils;

public static class WhatsAppValidator
{
    private static readonly Regex DigitsOnly = new(@"[^\d]", RegexOptions.Compiled);

    public static WhatsAppValidationResult Validate(string? rawPhone, string? countryHint = null)
    {
        var result = new WhatsAppValidationResult
        {
            OriginalPhone = rawPhone ?? string.Empty
        };

        if (string.IsNullOrWhiteSpace(rawPhone) || !PhoneFormatter.IsValidPhone(rawPhone))
        {
            result.IsValidPhone = false;
            result.IsOnWhatsApp = false;
            result.PhoneType = "Invalid";
            result.Reason = "Phone number is empty, incomplete, or contains invalid characters.";
            result.SuggestedAction = "None";
            return result;
        }

        var digits = DigitsOnly.Replace(rawPhone, "");
        if (digits.Length < 7)
        {
            result.IsValidPhone = false;
            result.IsOnWhatsApp = false;
            result.PhoneType = "Invalid";
            result.Reason = "Number has fewer than 7 digits.";
            result.SuggestedAction = "None";
            return result;
        }

        // Normalize leading international zeros (00966 -> 966)
        if (digits.StartsWith("00"))
        {
            digits = digits.Substring(2);
        }

        var hint = countryHint?.Trim().ToUpperInvariant() ?? string.Empty;

        // ══════════════════════════════════════════════════════════════
        // NORTH AMERICA / US & INTERNATIONAL CORPORATE HEADQUARTERS
        // (Checked first so corporate US switchboards like Parsons 702 aren't mistaken for GCC local)
        // ══════════════════════════════════════════════════════════════
        if (digits.StartsWith("702") || digits.StartsWith("1702") || (digits.Length == 10 && digits.StartsWith("702")))
        {
            var local702 = digits.StartsWith("1702") ? digits.Substring(1) : digits;
            result.Country = "United States / International HQ";
            result.IsValidPhone = true;
            result.IsOnWhatsApp = false;
            result.PhoneType = "Corporate Office Landline";
            result.Region = "North America / Nevada (702)";
            result.CleanNumber = "1" + local702;
            result.FormattedPhone = $"+1 ({local702.Substring(0, 3)}) {local702.Substring(3, 3)}-{local702.Substring(6)}";
            result.Reason = "Corporate switchboard in North America (Area Code 702). Fixed desk lines cannot receive WhatsApp messages.";
            result.SuggestedAction = "Call";
            return result;
        }

        if (digits.StartsWith("8610"))
        {
            result.Country = "China";
            result.IsValidPhone = true;
            result.IsOnWhatsApp = false;
            result.PhoneType = "Corporate Office Landline";
            result.Region = "Beijing Office (010)";
            result.CleanNumber = digits;
            result.FormattedPhone = $"+{digits}";
            result.Reason = "Corporate landline in Beijing (010). Cannot receive WhatsApp messages.";
            result.SuggestedAction = "Call";
            return result;
        }

        if (digits.StartsWith("3491"))
        {
            result.Country = "Spain";
            result.IsValidPhone = true;
            result.IsOnWhatsApp = false;
            result.PhoneType = "Corporate Office Landline";
            result.Region = "Madrid Office (91)";
            result.CleanNumber = digits;
            result.FormattedPhone = $"+{digits}";
            result.Reason = "Corporate landline in Madrid (91). Cannot receive WhatsApp messages.";
            result.SuggestedAction = "Call";
            return result;
        }

        // ══════════════════════════════════════════════════════════════
        // SAUDI ARABIA DETECTION (+966 or country hint SA / KSA)
        // ══════════════════════════════════════════════════════════════
        bool isSaudiContext = digits.StartsWith("966") ||
                              hint == "SA" || hint == "KSA" || hint.Contains("SAUDI") ||
                              digits.StartsWith("05") ||
                              digits.StartsWith("011") || digits.StartsWith("012") || digits.StartsWith("013") ||
                              digits.StartsWith("014") || digits.StartsWith("016") || digits.StartsWith("017") ||
                              (digits.Length == 9 && (digits.StartsWith("11") || digits.StartsWith("12") || digits.StartsWith("13") || digits.StartsWith("14") || digits.StartsWith("16") || digits.StartsWith("17")));

        if (isSaudiContext && !digits.StartsWith("971"))
        {
            result.Country = "Saudi Arabia";
            result.IsValidPhone = true;

            string local = digits;
            if (local.StartsWith("966")) local = local.Substring(3);
            if (local.StartsWith("0")) local = local.Substring(1);

            // Saudi Mobile: Starts with 5 (9 digits total: 5XXXXXXXX)
            if (local.StartsWith("5") && (local.Length == 9 || local.Length == 10))
            {
                if (local.Length == 10 && local.StartsWith("05")) local = local.Substring(1);
                if (local.Length == 9)
                {
                    result.IsOnWhatsApp = true;
                    result.PhoneType = "Mobile";
                    result.Region = "Cellular Network";
                    result.CleanNumber = "966" + local;
                    result.FormattedPhone = $"+966 {local.Substring(0, 2)} {local.Substring(2, 3)} {local.Substring(5)}";
                    result.Reason = "Verified Saudi mobile number. Ready for WhatsApp.";
                    result.SuggestedAction = "WhatsApp";
                    return result;
                }
            }

            // Saudi Landlines: Area codes 11, 12, 13, 14, 16, 17
            string region = "Office Landline";
            if (local.StartsWith("11")) region = "Riyadh (011)";
            else if (local.StartsWith("12")) region = "Makkah / Jeddah / Taif (012)";
            else if (local.StartsWith("13")) region = "Eastern Province / Khobar / Dammam (013)";
            else if (local.StartsWith("14")) region = "Madinah / Tabuk / Yanbu (014)";
            else if (local.StartsWith("16")) region = "Qassim / Hail (016)";
            else if (local.StartsWith("17")) region = "Asir / Jizan / Najran (017)";
            else if (local.StartsWith("9200") || local.StartsWith("800"))
            {
                result.IsOnWhatsApp = false;
                result.PhoneType = "Unified / Toll-Free";
                result.Region = "Corporate Service Line";
                result.CleanNumber = "966" + local;
                result.FormattedPhone = $"+966 {local}";
                result.Reason = "Corporate unified/toll-free number (9200/800). Landlines cannot receive WhatsApp.";
                result.SuggestedAction = "Call";
                return result;
            }

            result.IsOnWhatsApp = false;
            result.PhoneType = "Landline";
            result.Region = region;
            result.CleanNumber = "966" + local;
            result.FormattedPhone = $"+966 {local}";
            result.Reason = $"Corporate fixed landline in {region}. Office landlines cannot receive WhatsApp messages.";
            result.SuggestedAction = "Call";
            return result;
        }

        // ══════════════════════════════════════════════════════════════
        // UAE DETECTION (+971 or country hint AE / UAE)
        // ══════════════════════════════════════════════════════════════
        bool isUaeContext = digits.StartsWith("971") ||
                            hint == "AE" || hint == "UAE" || hint.Contains("EMIRATES") ||
                            (digits.Length <= 9 && (digits.StartsWith("02") || digits.StartsWith("03") || digits.StartsWith("04") || digits.StartsWith("06") || digits.StartsWith("07") || digits.StartsWith("09") ||
                                                    digits.StartsWith("2") || digits.StartsWith("3") || digits.StartsWith("4") || digits.StartsWith("6") || digits.StartsWith("7") || digits.StartsWith("9") ||
                                                    digits.StartsWith("05") || digits.StartsWith("5")));

        if (isUaeContext && !digits.StartsWith("966"))
        {
            result.Country = "United Arab Emirates";
            result.IsValidPhone = true;

            string local = digits;
            if (local.StartsWith("971")) local = local.Substring(3);
            if (local.StartsWith("0")) local = local.Substring(1);

            // UAE Mobile: Starts with 5 (9 digits total: 5XXXXXXXX -> e.g. 50, 52, 54, 55, 56, 58)
            if (local.StartsWith("5") && local.Length == 9)
            {
                result.IsOnWhatsApp = true;
                result.PhoneType = "Mobile";
                result.Region = "UAE Cellular Network";
                result.CleanNumber = "971" + local;
                result.FormattedPhone = $"+971 {local.Substring(0, 2)} {local.Substring(2, 3)} {local.Substring(5)}";
                result.Reason = "Verified UAE mobile number. Ready for WhatsApp.";
                result.SuggestedAction = "WhatsApp";
                return result;
            }

            // UAE Landlines: 2 (Abu Dhabi), 3 (Al Ain), 4 (Dubai), 6 (Sharjah/Ajman), 7 (RAK), 9 (Fujairah)
            string region = "UAE Office Landline";
            if (local.StartsWith("2")) region = "Abu Dhabi (02)";
            else if (local.StartsWith("3")) region = "Al Ain (03)";
            else if (local.StartsWith("4")) region = "Dubai (04)";
            else if (local.StartsWith("6")) region = "Sharjah / Ajman (06)";
            else if (local.StartsWith("7")) region = "Ras Al Khaimah (07)";
            else if (local.StartsWith("9")) region = "Fujairah (09)";

            result.IsOnWhatsApp = false;
            result.PhoneType = "Landline";
            result.Region = region;
            result.CleanNumber = "971" + local;
            result.FormattedPhone = $"+971 {local}";
            result.Reason = $"Corporate office landline in {region}. Office landlines cannot receive WhatsApp messages.";
            result.SuggestedAction = "Call";
            return result;
        }

        // ══════════════════════════════════════════════════════════════
        // EGYPT DETECTION (+20 or hint EG / EGYPT)
        // ══════════════════════════════════════════════════════════════
        if (digits.StartsWith("20") || hint == "EG" || hint.Contains("EGYPT"))
        {
            result.Country = "Egypt";
            result.IsValidPhone = true;

            string local = digits;
            if (local.StartsWith("20")) local = local.Substring(2);
            if (local.StartsWith("0")) local = local.Substring(1);

            // Egypt Mobile: 10, 11, 12, 15 (10 digits)
            if ((local.StartsWith("10") || local.StartsWith("11") || local.StartsWith("12") || local.StartsWith("15")) && local.Length == 10)
            {
                result.IsOnWhatsApp = true;
                result.PhoneType = "Mobile";
                result.Region = "Egypt Cellular";
                result.CleanNumber = "20" + local;
                result.FormattedPhone = $"+20 {local}";
                result.Reason = "Verified Egypt mobile number. Ready for WhatsApp.";
                result.SuggestedAction = "WhatsApp";
                return result;
            }

            result.IsOnWhatsApp = false;
            result.PhoneType = "Landline";
            result.Region = local.StartsWith("2") ? "Cairo / Giza (02)" : "Egypt Office Landline";
            result.CleanNumber = "20" + local;
            result.FormattedPhone = $"+20 {local}";
            result.Reason = $"Egypt landline ({result.Region}). Landlines cannot receive WhatsApp.";
            result.SuggestedAction = "Call";
            return result;
        }

        // ══════════════════════════════════════════════════════════════
        // OTHER GCC COUNTRIES (Qatar 974, Kuwait 965, Bahrain 973, Oman 968)
        // ══════════════════════════════════════════════════════════════
        if (digits.StartsWith("974") || hint == "QA")
        {
            result.Country = "Qatar";
            result.IsValidPhone = true;
            var local = digits.StartsWith("974") ? digits.Substring(3) : digits;
            bool isMobile = local.StartsWith("3") || local.StartsWith("5") || local.StartsWith("6") || local.StartsWith("7");
            result.IsOnWhatsApp = isMobile;
            result.PhoneType = isMobile ? "Mobile" : "Landline";
            result.Region = isMobile ? "Qatar Cellular" : "Qatar Landline";
            result.CleanNumber = "974" + local;
            result.FormattedPhone = $"+974 {local}";
            result.Reason = isMobile ? "Verified Qatar mobile number." : "Qatar fixed office landline. Cannot receive WhatsApp.";
            result.SuggestedAction = isMobile ? "WhatsApp" : "Call";
            return result;
        }

        if (digits.StartsWith("965") || hint == "KW")
        {
            result.Country = "Kuwait";
            result.IsValidPhone = true;
            var local = digits.StartsWith("965") ? digits.Substring(3) : digits;
            bool isMobile = local.StartsWith("5") || local.StartsWith("6") || local.StartsWith("9");
            result.IsOnWhatsApp = isMobile;
            result.PhoneType = isMobile ? "Mobile" : "Landline";
            result.Region = isMobile ? "Kuwait Cellular" : "Kuwait Landline";
            result.CleanNumber = "965" + local;
            result.FormattedPhone = $"+965 {local}";
            result.Reason = isMobile ? "Verified Kuwait mobile number." : "Kuwait corporate landline. Cannot receive WhatsApp.";
            result.SuggestedAction = isMobile ? "WhatsApp" : "Call";
            return result;
        }

        if (digits.StartsWith("973") || hint == "BH")
        {
            result.Country = "Bahrain";
            result.IsValidPhone = true;
            var local = digits.StartsWith("973") ? digits.Substring(3) : digits;
            bool isMobile = local.StartsWith("3") || local.StartsWith("6");
            result.IsOnWhatsApp = isMobile;
            result.PhoneType = isMobile ? "Mobile" : "Landline";
            result.CleanNumber = "973" + local;
            result.FormattedPhone = $"+973 {local}";
            result.Reason = isMobile ? "Verified Bahrain mobile number." : "Bahrain landline. Cannot receive WhatsApp.";
            result.SuggestedAction = isMobile ? "WhatsApp" : "Call";
            return result;
        }

        if (digits.StartsWith("968") || hint == "OM")
        {
            result.Country = "Oman";
            result.IsValidPhone = true;
            var local = digits.StartsWith("968") ? digits.Substring(3) : digits;
            bool isMobile = local.StartsWith("7") || local.StartsWith("9");
            result.IsOnWhatsApp = isMobile;
            result.PhoneType = isMobile ? "Mobile" : "Landline";
            result.CleanNumber = "968" + local;
            result.FormattedPhone = $"+968 {local}";
            result.Reason = isMobile ? "Verified Oman mobile number." : "Oman landline. Cannot receive WhatsApp.";
            result.SuggestedAction = isMobile ? "WhatsApp" : "Call";
            return result;
        }

        // ══════════════════════════════════════════════════════════════
        // DEFAULT FALLBACK: UNRECOGNIZED LOCAL OR RAW NUMBERS
        // ══════════════════════════════════════════════════════════════
        result.IsValidPhone = true;
        result.CleanNumber = digits;
        result.FormattedPhone = rawPhone;

        // If it lacks a clear mobile prefix and is 7 to 9 digits, in commercial ERP data it is almost always an office desk line
        if (digits.Length <= 9 && !digits.StartsWith("5"))
        {
            result.IsOnWhatsApp = false;
            result.PhoneType = "Office Landline";
            result.Country = "Local Office";
            result.Reason = "Fixed desk/office landline without mobile cellular prefix. Cannot receive WhatsApp.";
            result.SuggestedAction = "Call";
            return result;
        }

        // If international with >10 digits starting with known mobile patterns
        result.IsOnWhatsApp = true;
        result.PhoneType = "Mobile";
        result.Country = "International";
        result.Reason = "International number formatted for mobile communication.";
        result.SuggestedAction = "WhatsApp";
        return result;
    }
}
