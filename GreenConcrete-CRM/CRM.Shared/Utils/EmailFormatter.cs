using System.Text;
using System.Text.RegularExpressions;

namespace CRM.Shared.Utils;

public static class EmailFormatter
{
    /// <summary>
    /// Converts clean, human-readable plain text (with bullets •, paragraphs, and tokens)
    /// into a responsive, executive-grade branded HTML email without exposing any HTML to the user.
    /// </summary>
    public static string ToBrandedHtml(string plainText, string? subject = null, string? senderName = null)
    {
        if (string.IsNullOrWhiteSpace(plainText))
            return string.Empty;

        // If the text is already full HTML document, return as is
        if (plainText.TrimStart().StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) ||
            plainText.TrimStart().StartsWith("<html", StringComparison.OrdinalIgnoreCase))
        {
            return plainText;
        }

        var lines = plainText.Replace("\r\n", "\n").Split('\n');
        var bodyBuilder = new StringBuilder();
        var inBulletList = false;

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();

            // Detect bullet lines (starts with •, -, *, or numbered like 1.)
            if (line.StartsWith("•") || line.StartsWith("- ") || line.StartsWith("* "))
            {
                if (!inBulletList)
                {
                    bodyBuilder.Append("<ul style=\"margin:10px 0; padding-left:22px; color:#334155;\">");
                    inBulletList = true;
                }
                var bulletContent = line.TrimStart('•', '-', '*').Trim();
                bodyBuilder.Append($"<li style=\"margin-bottom:6px; font-size:14px; line-height:1.5;\">{EscapeAndStyle(bulletContent)}</li>");
                continue;
            }

            // If we were in bullet list and hit a non-bullet line, close the list
            if (inBulletList)
            {
                bodyBuilder.Append("</ul>");
                inBulletList = false;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                bodyBuilder.Append("<div style=\"height:12px;\"></div>");
            }
            else
            {
                bodyBuilder.Append($"<p style=\"margin:0 0 10px 0; font-size:14px; line-height:1.6; color:#334155;\">{EscapeAndStyle(line)}</p>");
            }
        }

        if (inBulletList)
        {
            bodyBuilder.Append("</ul>");
        }

        // Wrap inside an executive Green Concrete branded responsive email container
        return $@"<!DOCTYPE html>
<html lang=""en"">
<head>
    <meta charset=""utf-8"">
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
    <title>{System.Net.WebUtility.HtmlEncode(subject ?? "Green Concrete Communication")}</title>
</head>
<body style=""margin:0; padding:20px; background-color:#f1f5f9; font-family:'Segoe UI', -apple-system, BlinkMacSystemFont, Roboto, Helvetica, Arial, sans-serif; color:#334155; -webkit-font-smoothing:antialiased;"">
    <table role=""presentation"" border=""0"" cellpadding=""0"" cellspacing=""0"" width=""100%"" style=""max-width:640px; margin:0 auto; background:#ffffff; border-radius:12px; overflow:hidden; border:1px solid #e2e8f0; box-shadow:0 4px 14px rgba(0,0,0,0.04);"">
        <!-- Top Emerald Accent Bar -->
        <tr>
            <td style=""height:4px; background:linear-gradient(90deg, #10b981 0%, #3b82f6 50%, #059669 100%);""></td>
        </tr>
        
        <!-- Header with Brand Name -->
        <tr>
            <td style=""padding:24px 32px 16px; border-bottom:1px solid #f1f5f9; background:#ffffff;"">
                <table width=""100%"" border=""0"" cellpadding=""0"" cellspacing=""0"">
                    <tr>
                        <td align=""left"" valign=""middle"">
                            <div style=""display:inline-block;"">
                                <span style=""font-size:19px; font-weight:800; color:#0f172a; letter-spacing:-0.02em;"">GREEN CONCRETE</span>
                                <span style=""display:block; font-size:11px; font-weight:700; color:#10b981; letter-spacing:0.06em; text-transform:uppercase; margin-top:2px;"">Ready-Mix Solutions &bull; KSA &bull; UAE</span>
                            </div>
                        </td>
                        <td align=""right"" valign=""middle"">
                            <span style=""display:inline-block; padding:4px 10px; border-radius:6px; background:#f0fdf4; border:1px solid #bbf7d0; color:#16a34a; font-size:11px; font-weight:700;"">
                                Official Communication
                            </span>
                        </td>
                    </tr>
                </table>
            </td>
        </tr>

        <!-- Main Body Content -->
        <tr>
            <td style=""padding:28px 32px; background:#ffffff;"">
                {bodyBuilder}
            </td>
        </tr>

        <!-- Footer & Compliance -->
        <tr>
            <td style=""padding:20px 32px; background:#f8fafc; border-top:1px solid #e2e8f0; font-size:12px; color:#64748b; line-height:1.5;"">
                <table width=""100%"" border=""0"" cellpadding=""0"" cellspacing=""0"">
                    <tr>
                        <td>
                            <strong style=""color:#334155;"">Green Concrete Ready-Mix Co.</strong><br/>
                            Kingdom of Saudi Arabia &bull; United Arab Emirates<br/>
                            <a href=""https://greenconcrete.sa"" style=""color:#2563eb; text-decoration:none; font-weight:600;"">www.greenconcrete.sa</a> &bull; Commercial Registration &amp; SASO Certified
                        </td>
                    </tr>
                    <tr>
                        <td style=""padding-top:12px; font-size:11px; color:#94a3b8;"">
                            This email was sent via Green Concrete CRM. Confidentiality and PDPL privacy terms apply.
                        </td>
                    </tr>
                </table>
            </td>
        </tr>
    </table>
</body>
</html>";
    }

    private static string EscapeAndStyle(string text)
    {
        var escaped = System.Net.WebUtility.HtmlEncode(text);

        // Bold text between **word**
        escaped = Regex.Replace(escaped, @"\*\*(.+?)\*\*", "<strong style=\"color:#0f172a;\">$1</strong>");

        return escaped;
    }
}
