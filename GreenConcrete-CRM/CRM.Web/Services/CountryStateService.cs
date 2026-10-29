namespace CRM.Web.Services;

public class CountryStateService
{
    private string _selectedCountry = ""; // Default to "" (All Countries)

    public event Action? OnCountryChanged;

    /// <summary>
    /// Current selected country code: "" (All), "SA" (KSA), "AE" (UAE), "EG" (Egypt)
    /// </summary>
    public string SelectedCountry => _selectedCountry;

    /// <summary>
    /// Normalized 2-letter country code or empty for all
    /// </summary>
    public string NormalizedCountry => NormalizeCode(_selectedCountry);

    public string Normalize(string? code) => NormalizeCode(code);

    public void SetCountry(string? countryCode)
    {
        var normalized = NormalizeCode(countryCode);
        if (_selectedCountry != normalized)
        {
            _selectedCountry = normalized;
            OnCountryChanged?.Invoke();
        }
    }

    public static string NormalizeCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code) || code.Equals("ALL", StringComparison.OrdinalIgnoreCase))
            return "";
        
        var upper = code.Trim().ToUpper();
        if (upper == "KSA" || upper == "SA" || upper == "SAUDI" || upper == "SAUDI ARABIA")
            return "SA";
        if (upper == "UAE" || upper == "AE" || upper == "EMIRATES" || upper == "UNITED ARAB EMIRATES")
            return "AE";
        if (upper == "EG" || upper == "EGY" || upper == "EGYPT")
            return "EG";

        return upper;
    }
}
