using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace CRM.Api.Reports;

public static class ReportStyles
{
    public static TextStyle CoverTitle => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(24)
        .Bold()
        .FontColor(ReportColors.Navy);

    public static TextStyle CoverSubtitle => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(18)
        .Bold()
        .FontColor(ReportColors.DarkBlue);

    public static TextStyle CoverTagline => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(11)
        .FontColor(ReportColors.MutedText);

    public static TextStyle RunningHeaderTitle => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(8)
        .Bold()
        .FontColor(ReportColors.Navy);

    public static TextStyle RunningHeaderCompany => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(8)
        .FontColor(ReportColors.CorporateGreen);

    public static TextStyle RunningFooterText => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(8)
        .FontColor(ReportColors.MutedText);

    public static TextStyle SectionTitle => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(13)
        .Bold()
        .FontColor(ReportColors.Navy);

    public static TextStyle SectionSubtitle => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(8.5f)
        .FontColor(ReportColors.MutedText);

    public static TextStyle TableHeader => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(8)
        .Bold()
        .FontColor(ReportColors.White);

    public static TextStyle TableCell => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(7.5f)
        .FontColor(ReportColors.DarkText);

    public static TextStyle TableCellBold => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(7.5f)
        .Bold()
        .FontColor(ReportColors.DarkText);

    public static TextStyle TableCellMuted => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(7f)
        .FontColor(ReportColors.MutedText);

    public static TextStyle KpiLabel => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(7f)
        .Bold()
        .FontColor(ReportColors.Navy);

    public static TextStyle KpiValue => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(14)
        .Bold()
        .FontColor(ReportColors.DarkText);

    public static TextStyle KpiSubtext => TextStyle.Default
        .FontFamily("Arial")
        .FontSize(6.5f)
        .FontColor(ReportColors.MutedText);
}
