using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace CRM.Shared.Utils;

public static class PhoneFormatter
{
    private static readonly Regex MultipleSpacesRegex = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex DigitsOnlyRegex = new(@"[^\d]", RegexOptions.Compiled);
    private static readonly Regex ValidEmailRegex = new(
        @"^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Validates whether a phone string contains a legitimate telephone number.
    /// Rejects strings with newlines, negative sequences (e.g. 10\n-10\n-5),
    /// dates (2026, 2027), or fewer than 7 digits.
    /// </summary>
    public static bool IsValidPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
            return false;

        var trimmed = phone.Trim();

        // Reject newlines or carriage returns (frequently scraped from multiline tables)
        if (trimmed.Contains('\n') || trimmed.Contains('\r') || trimmed.Contains('\t'))
            return false;

        // Reject negative signs or math ranges (e.g. -10, -5)
        if (trimmed.Contains("- ") || trimmed.StartsWith("-") || trimmed.Contains("--"))
            return false;

        // Extract raw digits
        var digits = DigitsOnlyRegex.Replace(trimmed, "");

        // Valid international and local phones must have between 7 and 16 digits
        if (digits.Length < 7 || digits.Length > 16)
            return false;

        // Reject all identical digits (e.g. 0000000, 1111111)
        if (digits.Distinct().Count() <= 1)
            return false;

        // Reject known non-phone single numbers/dates
        if (digits == "2026" || digits == "2027" || digits == "2025")
            return false;

        return true;
    }

    /// <summary>
    /// Validates whether an email string is structurally valid and not a system placeholder.
    /// </summary>
    public static bool IsValidEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
            return false;

        var trimmed = email.Trim().ToLowerInvariant();

        if (trimmed.Contains('\n') || trimmed.Contains('\r') || trimmed.Contains('\t') || trimmed.Contains(' '))
            return false;

        if (!ValidEmailRegex.IsMatch(trimmed))
            return false;

        // Filter out system or placeholder emails
        if (trimmed.EndsWith("@greenconcrete.sa") ||
            trimmed.EndsWith("@meed.com") ||
            trimmed.EndsWith("@example.com") ||
            trimmed.EndsWith("@test.com") ||
            trimmed.EndsWith("@domain.com") ||
            trimmed.StartsWith("noreply@") ||
            trimmed.StartsWith("no-reply@"))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Cleans and formats phone numbers, returning empty string if invalid.
    /// </summary>
    public static string Format(string? phone)
    {
        if (!IsValidPhone(phone))
            return string.Empty;

        var cleaned = phone!
            .Replace("(", " ")
            .Replace(")", " ")
            .Replace("[", " ")
            .Replace("]", " ")
            .Trim();

        cleaned = MultipleSpacesRegex.Replace(cleaned, " ");

        return cleaned;
    }
}
