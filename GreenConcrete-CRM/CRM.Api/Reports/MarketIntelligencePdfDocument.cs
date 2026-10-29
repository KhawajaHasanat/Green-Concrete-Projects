using CRM.Shared.DTOs;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace CRM.Api.Reports;

public class MarketIntelligencePdfDocument : IDocument
{
    private readonly MarketIntelligenceReportDto _data;
    private readonly string? _logoPath;

    public MarketIntelligencePdfDocument(MarketIntelligenceReportDto data, string? logoPath = null)
    {
        _data = data;
        _logoPath = logoPath;
    }

    public DocumentMetadata GetMetadata() => new DocumentMetadata
    {
        Title = $"Market Intelligence Report - {_data.ReportYear}",
        Author = "Green Concrete Company",
        Subject = "MEED vs ERP Intelligence Comparison",
        Keywords = "Market Intelligence, MEED, ERP, Ready-Mix, Concrete, KSA, UAE, Egypt",
        Creator = "Green Concrete CRM & Intelligence Platform"
    };

    public void Compose(IDocumentContainer container)
    {
        // ── 1. COVER PAGE
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(36);
            page.PageColor(ReportColors.White);
            page.Content().Element(ComposeCoverPage);
        });

        // ── 2. REPORT CONTENT PAGES (Pages 2 to 7)
        container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginTop(26);
            page.MarginBottom(26);
            page.MarginLeft(32);
            page.MarginRight(32);
            page.PageColor(ReportColors.White);

            page.Header().Element(ComposeRunningHeader);
            page.Footer().Element(ComposeRunningFooter);
            page.Content().Element(ComposeReportBody);
        });
    }

    // ────────────────────────────────────────────────────────────────────────
    // RUNNING HEADER & FOOTER
    // ────────────────────────────────────────────────────────────────────────
    private void ComposeRunningHeader(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().AlignRight().Text(text =>
            {
                text.Span("GREEN CONCRETE COMPANY").FontFamily("Arial").FontSize(7.5f).Bold().FontColor(ReportColors.MutedText);
                text.Span("  |  ").FontFamily("Arial").FontSize(7.5f).FontColor(ReportColors.LightText);
                text.Span("MARKET INTELLIGENCE").FontFamily("Arial").FontSize(7.5f).Bold().FontColor(ReportColors.DarkText);
            });

            col.Item().PaddingTop(3).PaddingBottom(8).LineHorizontal(0.8f).LineColor(ReportColors.CorporateGreen);
        });
    }

    private void ComposeRunningFooter(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().PaddingBottom(4).LineHorizontal(0.5f).LineColor(ReportColors.LightBorder);
            col.Item().Row(row =>
            {
                row.RelativeItem().Text($"{_data.ReportYear} MEED vs ERP Comparison").Style(ReportStyles.RunningFooterText);
                row.RelativeItem().AlignRight().Text(text =>
                {
                    text.Span("Page ").Style(ReportStyles.RunningFooterText);
                    text.CurrentPageNumber().Style(ReportStyles.RunningFooterText);
                });
            });
        });
    }

    // ────────────────────────────────────────────────────────────────────────
    // PAGE 1: COVER PAGE
    // ────────────────────────────────────────────────────────────────────────
    private void ComposeCoverPage(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().Height(70);

            // Title block (Top)
            col.Item().AlignCenter().Text("MARKET INTELLIGENCE")
                .FontFamily("Arial")
                .FontSize(24)
                .ExtraBold()
                .FontColor(ReportColors.Navy);

            col.Item().PaddingTop(2).AlignCenter().Text("DASHBOARD REPORT")
                .FontFamily("Arial")
                .FontSize(22)
                .ExtraBold()
                .FontColor(ReportColors.CorporateGreen);

            col.Item().PaddingTop(10).AlignCenter().Text("MEED Project Intelligence vs ERP")
                .FontFamily("Arial")
                .FontSize(11.5f)
                .FontColor(ReportColors.MutedText);

            col.Item().Height(40);

            // Logo in Center
            if (!string.IsNullOrEmpty(_logoPath) && File.Exists(_logoPath))
            {
                col.Item().AlignCenter().Height(120).Image(_logoPath).FitArea();
            }
            else
            {
                col.Item().AlignCenter().Text("GREEN CONCRETE COMPANY")
                    .Style(ReportStyles.CoverTitle)
                    .FontColor(ReportColors.CorporateGreen);
            }

            col.Item().Height(45);

            // Country color pills
            col.Item().AlignCenter().Row(row =>
            {
                row.Spacing(12);

                row.AutoItem().Background(ReportColors.UaeBlue).PaddingVertical(6).PaddingHorizontal(14).Text("UNITED ARAB EMIRATES")
                    .FontFamily("Arial").FontSize(8.5f).Bold().FontColor(ReportColors.White);

                row.AutoItem().Background(ReportColors.CorporateGreen).PaddingVertical(6).PaddingHorizontal(14).Text("SAUDI ARABIA")
                    .FontFamily("Arial").FontSize(8.5f).Bold().FontColor(ReportColors.White);

                row.AutoItem().Background(ReportColors.EgyptOrange).PaddingVertical(6).PaddingHorizontal(14).Text("EGYPT")
                    .FontFamily("Arial").FontSize(8.5f).Bold().FontColor(ReportColors.White);
            });

            col.Item().Height(70);

            // Footer
            col.Item().AlignCenter().Text("Green Concrete Company")
                .FontFamily("Arial").FontSize(12).Bold().FontColor(ReportColors.Navy);
            col.Item().Height(10);
        });
    }

    // ────────────────────────────────────────────────────────────────────────
    // REPORT BODY (Pages 2 to 7)
    // ────────────────────────────────────────────────────────────────────────
    private void ComposeReportBody(IContainer container)
    {
        container.Column(col =>
        {
            // PAGE 2: EXECUTIVE DASHBOARD
            ComposeExecutiveDashboard(col);

            col.Item().PageBreak();

            // PAGE 3: SAUDI ARABIA
            ComposeSaudiArabiaPage(col);

            col.Item().PageBreak();

            // PAGE 4: UNITED ARAB EMIRATES
            ComposeUnitedArabEmiratesPage(col);

            col.Item().PageBreak();

            // PAGE 5: EGYPT
            ComposeEgyptPage(col);

            col.Item().PageBreak();

            // PAGES 6 & 7: TOP 25 COMBINED MATRIX
            ComposeTop25Section(col);
        });
    }

    // ────────────────────────────────────────────────────────────────────────
    // SECTION 1: EXECUTIVE DASHBOARD (Page 2)
    // ────────────────────────────────────────────────────────────────────────
    private void ComposeExecutiveDashboard(ColumnDescriptor col)
    {
        col.Item().Text($"1.  {_data.ReportYear} Executive Dashboard").Style(ReportStyles.SectionTitle);
        col.Item().PaddingTop(2).PaddingBottom(10)
            .Text($"Management view of {_data.ReportYear} project activity for UAE, Saudi Arabia and Egypt only.")
            .Style(ReportStyles.SectionSubtitle);

        // KPI Box 1 (Row 1)
        RenderUnifiedKpiBox(col, ReportColors.CorporateGreen,
            ("MEED CLIENTS", $"{_data.Executive.MeedClients:N0}", "deduplicated total", null),
            ("ERP CLIENTS", $"{_data.Executive.ErpClients:N0}", "3-country sum", null),
            ("MEED PROJECTS", $"{_data.Executive.MeedProjects:N0}", $"Active / updated in {_data.ReportYear}", null),
            ("ERP PROJECTS", $"{_data.Executive.ErpProjects:N0}", $"Created / ingested in {_data.ReportYear}", null)
        );

        col.Item().Height(8);

        // KPI Box 2 (Row 2)
        RenderUnifiedKpiBox(col, ReportColors.CorporateGreen,
            ("ERP IN-HAND", $"{_data.Executive.ErpInHand:N0}", $"{_data.Executive.ErpInHandPercentage:0.0}% of ERP projects", null),
            ("UNDER CONSTRUCTION", $"{_data.Executive.UnderConstruction:N0}", "MEED status count", null),
            ("AWARDED", $"{_data.Executive.Awarded:N0}", "MEED status count", null),
            ("ON HOLD / CANCELLED", $"{_data.Executive.OnHoldCancelledTotal:N0}", $"{_data.Executive.OnHold:N0} / {_data.Executive.Cancelled:N0}", null)
        );

        col.Item().Height(16);

        // Section 1.1 Country Comparison Table
        col.Item().Text($"1.1  Country Comparison — MEED vs ERP & {_data.ReportYear} Statuses").Style(ReportStyles.SectionTitle).FontSize(11);
        col.Item().Height(6);

        col.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(2.6f); // Country
                columns.RelativeColumn(1.1f); // MEED Clients
                columns.RelativeColumn(1.1f); // ERP Clients
                columns.RelativeColumn(1.1f); // MEED Proj
                columns.RelativeColumn(1.1f); // ERP Proj
                columns.RelativeColumn(1.5f); // In-Hand (ERP)
                columns.RelativeColumn(1.2f); // Under Constr
                columns.RelativeColumn(1.0f); // On Hold
                columns.RelativeColumn(1.0f); // Awarded
                columns.RelativeColumn(1.0f); // Cancelled
            });

            table.Header(header =>
            {
                RenderTableHeaderCell(header.Cell(), "Country", true);
                RenderTableHeaderCell(header.Cell(), "MEED\nClients");
                RenderTableHeaderCell(header.Cell(), "ERP\nClients");
                RenderTableHeaderCell(header.Cell(), "MEED\nProj");
                RenderTableHeaderCell(header.Cell(), "ERP\nProj");
                RenderTableHeaderCell(header.Cell(), "In-Hand\n(ERP)");
                RenderTableHeaderCell(header.Cell(), "Under\nConstr.");
                RenderTableHeaderCell(header.Cell(), "On\nHold");
                RenderTableHeaderCell(header.Cell(), "Awarded");
                RenderTableHeaderCell(header.Cell(), "Cancelled");
            });

            foreach (var row in _data.CountryComparisonRows)
            {
                string ctryColor = row.CountryCode switch
                {
                    "UAE" => ReportColors.UaeBlue,
                    "KSA" => ReportColors.CorporateGreen,
                    "EGY" => ReportColors.EgyptOrange,
                    _ => ReportColors.DarkText
                };

                string inHandText = $"{row.ErpInHand:N0}\n({row.ErpInHandPercentage:0.0}%)";

                RenderCell(table.Cell(), row.CountryName, false, false, false, ctryColor);
                RenderCell(table.Cell(), $"{row.MeedClients:N0}", false, false, true);
                RenderCell(table.Cell(), $"{row.ErpClients:N0}", false, false, true);
                RenderCell(table.Cell(), $"{row.MeedProjects:N0}", false, false, true);
                RenderCell(table.Cell(), $"{row.ErpProjects:N0}", false, false, true);
                RenderCell(table.Cell(), inHandText, false, false, true, ctryColor);
                RenderCell(table.Cell(), $"{row.UnderConstruction:N0}", false, false, true);
                RenderCell(table.Cell(), $"{row.OnHold:N0}", false, false, true);
                RenderCell(table.Cell(), $"{row.Awarded:N0}", false, false, true);
                RenderCell(table.Cell(), $"{row.Cancelled:N0}", false, false, true);
            }

            // Total Row
            var tot = _data.TotalComparisonRow;
            string totInHandText = $"{tot.ErpInHand:N0}\n({tot.ErpInHandPercentage:0.0}%)";

            RenderCell(table.Cell(), tot.CountryName, false, true, false, ReportColors.Navy, true);
            RenderCell(table.Cell(), $"{tot.MeedClients:N0}", false, true, true, null, true);
            RenderCell(table.Cell(), $"{tot.ErpClients:N0}", false, true, true, null, true);
            RenderCell(table.Cell(), $"{tot.MeedProjects:N0}", false, true, true, null, true);
            RenderCell(table.Cell(), $"{tot.ErpProjects:N0}", false, true, true, null, true);
            RenderCell(table.Cell(), totInHandText, false, true, true, ReportColors.Navy, true);
            RenderCell(table.Cell(), $"{tot.UnderConstruction:N0}", false, true, true, null, true);
            RenderCell(table.Cell(), $"{tot.OnHold:N0}", false, true, true, null, true);
            RenderCell(table.Cell(), $"{tot.Awarded:N0}", false, true, true, null, true);
            RenderCell(table.Cell(), $"{tot.Cancelled:N0}", false, true, true, null, true);
        });
    }

    // ────────────────────────────────────────────────────────────────────────
    // SECTION 2.1: SAUDI ARABIA (Page 3)
    // ────────────────────────────────────────────────────────────────────────
    private void ComposeSaudiArabiaPage(ColumnDescriptor col)
    {
        var d = _data.SaudiArabia;
        col.Item().Text("2.1  Saudi Arabia").Style(ReportStyles.SectionTitle);
        col.Item().PaddingTop(2).PaddingBottom(8).Text(d.Subtitle).Style(ReportStyles.SectionSubtitle);

        RenderCountryUnifiedKpis(col, d, ReportColors.CorporateGreen);
        RenderCountryStatusBarTable(col, d, ReportColors.CorporateGreen, "#EBF5F0");

        col.Item().Height(10);
        col.Item().Text("KSA Client Name Comparison — MEED vs ERP Provided Extract")
            .FontFamily("Arial").FontSize(10.5f).Bold().FontColor(ReportColors.CorporateGreen);
        col.Item().Height(4);

        col.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(36); // MEED #
                columns.RelativeColumn(3.5f); // MEED Client
                columns.RelativeColumn(1.2f); // MEED 2026
                columns.RelativeColumn(3.8f); // ERP Customer
                columns.RelativeColumn(1.0f); // ERP Proj
            });

            table.Header(header =>
            {
                RenderTableHeaderCell(header.Cell(), "MEED #");
                RenderTableHeaderCell(header.Cell(), "MEED Client", true);
                RenderTableHeaderCell(header.Cell(), $"MEED {_data.ReportYear}");
                RenderTableHeaderCell(header.Cell(), "ERP Customer (Provided Extract)", true);
                RenderTableHeaderCell(header.Cell(), "ERP Proj");
            });

            if (d.KsaComparisons != null)
            {
                int idx = 0;
                foreach (var item in d.KsaComparisons)
                {
                    bool isStripe = idx % 2 == 1;
                    RenderCell(table.Cell(), item.MeedRank.ToString(), isStripe, false, true);
                    RenderCell(table.Cell(), item.MeedClient, isStripe, false, false);
                    RenderCell(table.Cell(), $"{item.MeedProjects:N0}", isStripe, true, true);
                    RenderCell(table.Cell(), item.ErpCustomer, isStripe, false, false);
                    RenderCell(table.Cell(), $"{item.ErpProjects:N0}", isStripe, false, true);
                    idx++;
                }
            }
        });

        if (!string.IsNullOrEmpty(d.SourceNote))
        {
            col.Item().PaddingTop(8).Text(d.SourceNote).Style(ReportStyles.TableCellMuted).FontSize(6.8f);
        }
    }

    // ────────────────────────────────────────────────────────────────────────
    // SECTION 2.2: UNITED ARAB EMIRATES (Page 4)
    // ────────────────────────────────────────────────────────────────────────
    private void ComposeUnitedArabEmiratesPage(ColumnDescriptor col)
    {
        var d = _data.UnitedArabEmirates;
        col.Item().Text("2.2  United Arab Emirates").Style(ReportStyles.SectionTitle);
        col.Item().PaddingTop(2).PaddingBottom(8).Text(d.Subtitle).Style(ReportStyles.SectionSubtitle);

        RenderCountryUnifiedKpis(col, d, ReportColors.UaeBlue);
        RenderCountryStatusBarTable(col, d, ReportColors.UaeBlue, "#EAF2F8");

        col.Item().Height(10);
        col.Item().Text($"Top {_data.ReportYear} Clients from Combined Ranking")
            .FontFamily("Arial").FontSize(10.5f).Bold().FontColor(ReportColors.UaeBlue);
        col.Item().Height(4);

        RenderCountryTopClientsTable(col, d.TopClients, ReportColors.UaeBlue);

        if (!string.IsNullOrEmpty(d.SourceNote))
        {
            col.Item().PaddingTop(8).Text(d.SourceNote).Style(ReportStyles.TableCellMuted).FontSize(6.8f);
        }
    }

    // ────────────────────────────────────────────────────────────────────────
    // SECTION 2.3: EGYPT (Page 5)
    // ────────────────────────────────────────────────────────────────────────
    private void ComposeEgyptPage(ColumnDescriptor col)
    {
        var d = _data.Egypt;
        col.Item().Text("2.3  Egypt").Style(ReportStyles.SectionTitle);
        col.Item().PaddingTop(2).PaddingBottom(8).Text(d.Subtitle).Style(ReportStyles.SectionSubtitle);

        RenderCountryUnifiedKpis(col, d, ReportColors.EgyptOrange);
        RenderCountryStatusBarTable(col, d, ReportColors.EgyptOrange, "#FEF5EC");

        col.Item().Height(10);
        col.Item().Text($"Top {_data.ReportYear} Clients from Combined Ranking")
            .FontFamily("Arial").FontSize(10.5f).Bold().FontColor(ReportColors.EgyptOrange);
        col.Item().Height(4);

        RenderCountryTopClientsTable(col, d.TopClients, ReportColors.EgyptOrange);

        if (!string.IsNullOrEmpty(d.SourceNote))
        {
            col.Item().PaddingTop(8).Text(d.SourceNote).Style(ReportStyles.TableCellMuted).FontSize(6.8f);
        }
    }

    // ────────────────────────────────────────────────────────────────────────
    // SECTION 3: TOP 25 COMBINED (Pages 6 & 7)
    // ────────────────────────────────────────────────────────────────────────
    private void ComposeTop25Section(ColumnDescriptor col)
    {
        var page1Items = _data.Top25Combined.Take(13).ToList();
        var page2Items = _data.Top25Combined.Skip(13).ToList();

        // Page 6 Content
        col.Item().Text($"3.  Top 25 Clients — {_data.ReportYear} Combined").Style(ReportStyles.SectionTitle);
        col.Item().PaddingTop(2).PaddingBottom(6)
            .Text($"Ranked by supplied MEED {_data.ReportYear} project count. In-Hand (Listed) represents actively matched execution; Unlisted Opp = MEED {_data.ReportYear} Proj − In-Hand (Listed).")
            .Style(ReportStyles.SectionSubtitle);

        col.Item().Height(3.5f).Background(ReportColors.CorporateGreen);
        RenderTopClientsTable(col, page1Items);

        col.Item().PaddingTop(6).AlignRight().Text("Continued on next page →").Style(ReportStyles.TableCellMuted).FontSize(7.5f).Italic();

        col.Item().PageBreak();

        // Page 7 Content
        col.Item().Text($"3.  Top 25 Clients — {_data.ReportYear} Combined (continued)").Style(ReportStyles.SectionTitle);
        col.Item().Height(6);

        col.Item().Height(3.5f).Background(ReportColors.CorporateGreen);
        RenderTopClientsTable(col, page2Items);
    }

    private void RenderTopClientsTable(ColumnDescriptor col, List<ClientRankingItemDto> items)
    {
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(20); // #
                columns.RelativeColumn(3.6f); // Client Name
                columns.RelativeColumn(0.9f); // Ctry
                columns.RelativeColumn(1.2f); // MEED Proj
                columns.RelativeColumn(1.0f); // ERP Proj
                columns.RelativeColumn(1.2f); // In-Hand Listed
                columns.RelativeColumn(1.2f); // Unlisted Opp
                columns.RelativeColumn(1.1f); // Under Constr.
                columns.RelativeColumn(0.9f); // On Hold
                columns.RelativeColumn(1.1f); // Awarded
                columns.ConstantColumn(46);   // Cancelled (Constant prevents wrapping)
            });

            table.Header(header =>
            {
                RenderTableHeaderCell(header.Cell(), "#");
                RenderTableHeaderCell(header.Cell(), "Client Name", true);
                RenderTableHeaderCell(header.Cell(), "Ctry");
                RenderTableHeaderCell(header.Cell(), $"MEED {_data.ReportYear}\nProj");
                RenderTableHeaderCell(header.Cell(), "ERP\nProj");
                RenderTableHeaderCell(header.Cell(), "In-Hand\nListed");
                RenderTableHeaderCell(header.Cell(), "Unlisted\nOpp");
                RenderTableHeaderCell(header.Cell(), "Under\nConstr.");
                RenderTableHeaderCell(header.Cell(), "On\nHold");
                RenderTableHeaderCell(header.Cell(), "Awarded");
                RenderTableHeaderCell(header.Cell(), "Cancelled");
            });

            int idx = 0;
            foreach (var item in items)
            {
                bool isStripe = idx % 2 == 1;

                RenderCell(table.Cell(), item.Rank.ToString(), isStripe, false, true);
                RenderCell(table.Cell(), item.ClientName, isStripe, false, false);
                RenderCell(table.Cell(), item.CountryCode, isStripe, false, true, GetCountryColor(item.CountryCode));
                RenderCell(table.Cell(), $"{item.MeedProjects:N0}", isStripe, false, true);
                RenderCell(table.Cell(), $"{item.ErpProjects:N0}", isStripe, false, true);
                RenderCell(table.Cell(), $"{item.InHandListed:N0}", isStripe, item.InHandListed > 0, true, item.InHandListed > 0 ? ReportColors.CorporateGreen : ReportColors.DarkText);
                RenderCell(table.Cell(), $"{item.UnlistedOpportunity:N0}", isStripe, item.UnlistedOpportunity > 0, true, item.UnlistedOpportunity > 0 ? ReportColors.UaeBlue : ReportColors.DarkText);
                RenderCell(table.Cell(), $"{item.UnderConstruction:N0}", isStripe, false, true);
                RenderCell(table.Cell(), $"{item.OnHold:N0}", isStripe, false, true);
                RenderCell(table.Cell(), $"{item.Awarded:N0}", isStripe, false, true);
                RenderCell(table.Cell(), $"{item.Cancelled:N0}", isStripe, false, true);

                idx++;
            }
        });
    }

    private void RenderCountryTopClientsTable(ColumnDescriptor col, List<ClientRankingItemDto> items, string accentColor)
    {
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(24); // #
                columns.RelativeColumn(3.8f); // Client Name
                columns.RelativeColumn(1.3f); // MEED 2026
                columns.RelativeColumn(1.0f); // ERP
                columns.RelativeColumn(1.2f); // In-Hand
                columns.RelativeColumn(1.2f); // Unlisted
                columns.RelativeColumn(1.1f); // Under
                columns.RelativeColumn(0.9f); // Hold
                columns.RelativeColumn(1.1f); // Awarded
                columns.ConstantColumn(40);   // Canc.
            });

            table.Header(header =>
            {
                RenderTableHeaderCell(header.Cell(), "#");
                RenderTableHeaderCell(header.Cell(), "Client Name", true);
                RenderTableHeaderCell(header.Cell(), $"MEED {_data.ReportYear}");
                RenderTableHeaderCell(header.Cell(), "ERP");
                RenderTableHeaderCell(header.Cell(), "In-Hand");
                RenderTableHeaderCell(header.Cell(), "Unlisted");
                RenderTableHeaderCell(header.Cell(), "Under");
                RenderTableHeaderCell(header.Cell(), "Hold");
                RenderTableHeaderCell(header.Cell(), "Awarded");
                RenderTableHeaderCell(header.Cell(), "Canc.");
            });

            int idx = 0;
            foreach (var item in items)
            {
                bool isStripe = idx % 2 == 1;

                RenderCell(table.Cell(), item.Rank.ToString(), isStripe, false, true);
                RenderCell(table.Cell(), item.ClientName, isStripe, false, false);
                RenderCell(table.Cell(), $"{item.MeedProjects:N0}", isStripe, false, true);
                RenderCell(table.Cell(), $"{item.ErpProjects:N0}", isStripe, false, true);
                RenderCell(table.Cell(), $"{item.InHandListed:N0}", isStripe, item.InHandListed > 0, true, item.InHandListed > 0 ? accentColor : ReportColors.DarkText);
                RenderCell(table.Cell(), $"{item.UnlistedOpportunity:N0}", isStripe, item.UnlistedOpportunity > 0, true, item.UnlistedOpportunity > 0 ? accentColor : ReportColors.DarkText);
                RenderCell(table.Cell(), $"{item.UnderConstruction:N0}", isStripe, false, true);
                RenderCell(table.Cell(), $"{item.OnHold:N0}", isStripe, false, true);
                RenderCell(table.Cell(), $"{item.Awarded:N0}", isStripe, false, true);
                RenderCell(table.Cell(), $"{item.Cancelled:N0}", isStripe, false, true);

                idx++;
            }
        });
    }

    // ────────────────────────────────────────────────────────────────────────
    // UNIFIED KPI & STATUS BAR RENDERERS
    // ────────────────────────────────────────────────────────────────────────
    private static void RenderUnifiedKpiBox(
        ColumnDescriptor col,
        string accentColor,
        (string label, string val, string sub, string? valCol) c1,
        (string label, string val, string sub, string? valCol) c2,
        (string label, string val, string sub, string? valCol) c3,
        (string label, string val, string sub, string? valCol) c4)
    {
        col.Item().Border(0.8f).BorderColor(ReportColors.BorderGray).Column(box =>
        {
            box.Item().Height(3.5f).Background(accentColor);
            box.Item().Row(r =>
            {
                RenderUnifiedKpiCell(r.RelativeItem(), c1.label, c1.val, c1.sub, c1.valCol);
                r.AutoItem().Width(0.8f).Background(ReportColors.BorderGray);
                RenderUnifiedKpiCell(r.RelativeItem(), c2.label, c2.val, c2.sub, c2.valCol);
                r.AutoItem().Width(0.8f).Background(ReportColors.BorderGray);
                RenderUnifiedKpiCell(r.RelativeItem(), c3.label, c3.val, c3.sub, c3.valCol);
                r.AutoItem().Width(0.8f).Background(ReportColors.BorderGray);
                RenderUnifiedKpiCell(r.RelativeItem(), c4.label, c4.val, c4.sub, c4.valCol);
            });
        });
    }

    private static void RenderUnifiedKpiCell(IContainer container, string label, string value, string subtext, string? valColor = null)
    {
        container
            .Background(ReportColors.White)
            .PaddingVertical(6)
            .PaddingHorizontal(8)
            .Column(col =>
            {
                col.Item().AlignCenter().Text(label).Style(ReportStyles.KpiLabel);
                col.Item().PaddingTop(1).AlignCenter().Text(value)
                    .FontFamily("Arial").FontSize(15).Bold()
                    .FontColor(valColor ?? ReportColors.Navy);
                col.Item().AlignCenter().Text(subtext).Style(ReportStyles.KpiSubtext);
            });
    }

    private void RenderCountryUnifiedKpis(ColumnDescriptor col, CountryDetailDto d, string accentColor)
    {
        RenderUnifiedKpiBox(col, accentColor,
            ("MEED CLIENTS", $"{d.MeedClients:N0}", $"{_data.ReportYear} scope", null),
            ("ERP CLIENTS", $"{d.ErpClients:N0}", $"{_data.ReportYear} scope", null),
            ("MEED PROJECTS", $"{d.MeedProjects:N0}", $"{_data.ReportYear} scope", null),
            ("ERP PROJECTS", $"{d.ErpProjects:N0}", $"{_data.ReportYear} scope", null)
        );

        col.Item().Height(8);

        RenderUnifiedKpiBox(col, accentColor,
            ("ERP IN-HAND", $"{d.ErpInHand:N0}", $"{d.ErpInHandPercentage:0.0}% of ERP projects", null),
            ("UNDER CONSTRUCTION", $"{d.UnderConstruction:N0}", "MEED status", null),
            ("AWARDED", $"{d.Awarded:N0}", "MEED status", null),
            ("ON HOLD / CANCELLED", $"{d.OnHoldCancelledTotal:N0}", $"{d.OnHold:N0} / {d.Cancelled:N0}", null)
        );
    }

    private void RenderCountryStatusBarTable(ColumnDescriptor col, CountryDetailDto d, string accentColor, string tintBg)
    {
        col.Item().PaddingTop(10).Column(sb =>
        {
            sb.Item().Text("Project Status Breakdown")
                .FontFamily("Arial").FontSize(10.5f).Bold().FontColor(accentColor);
            sb.Item().Height(4);

            sb.Item().Table(table =>
            {
                table.ColumnsDefinition(cols =>
                {
                    cols.RelativeColumn();
                    cols.RelativeColumn();
                    cols.RelativeColumn();
                    cols.RelativeColumn();
                });

                table.Header(header =>
                {
                    RenderTableHeaderCell(header.Cell(), "Under Construction");
                    RenderTableHeaderCell(header.Cell(), "On Hold");
                    RenderTableHeaderCell(header.Cell(), "Awarded");
                    RenderTableHeaderCell(header.Cell(), "Cancelled");
                });

                // Status value row
                RenderStatusValueCell(table.Cell(), $"{d.UnderConstruction:N0}", accentColor, tintBg);
                RenderStatusValueCell(table.Cell(), $"{d.OnHold:N0}", accentColor, tintBg);
                RenderStatusValueCell(table.Cell(), $"{d.Awarded:N0}", accentColor, tintBg);
                RenderStatusValueCell(table.Cell(), $"{d.Cancelled:N0}", accentColor, tintBg);
            });
        });
    }

    private static void RenderStatusValueCell(IContainer container, string text, string accentColor, string tintBg)
    {
        container
            .Background(tintBg)
            .Border(0.5f)
            .BorderColor(ReportColors.LightBorder)
            .PaddingVertical(6)
            .AlignCenter()
            .Text(text)
            .FontFamily("Arial").FontSize(14).Bold().FontColor(accentColor);
    }

    private static void RenderTableHeaderCell(IContainer container, string text, bool alignLeft = false)
    {
        container
            .Background(ReportColors.Navy)
            .Border(0.5f)
            .BorderColor(ReportColors.DarkBlue)
            .PaddingVertical(4)
            .PaddingHorizontal(4)
            .Element(c =>
            {
                var aligned = alignLeft ? c.AlignLeft() : c.AlignCenter();
                aligned.Text(text).Style(ReportStyles.TableHeader);
            });
    }

    private static void RenderCell(
        IContainer container, 
        string text, 
        bool isStripe, 
        bool isBold = false, 
        bool isCenter = true, 
        string? textColor = null,
        bool isTotalRow = false)
    {
        var bg = isTotalRow ? "#F4F8F6" : (isStripe ? ReportColors.StripeRow : ReportColors.White);

        container
            .Background(bg)
            .Border(0.5f)
            .BorderColor(ReportColors.LightBorder)
            .PaddingVertical(3.5f)
            .PaddingHorizontal(4)
            .Element(c =>
            {
                var aligned = isCenter ? c.AlignCenter() : c.AlignLeft();
                var style = isBold || isTotalRow ? ReportStyles.TableCellBold : ReportStyles.TableCell;
                if (!string.IsNullOrEmpty(textColor))
                {
                    style = style.FontColor(textColor);
                }
                aligned.Text(text).Style(style);
            });
    }

    private static string GetCountryColor(string code) => code switch
    {
        "UAE" => ReportColors.UaeBlue,
        "KSA" => ReportColors.CorporateGreen,
        "EGY" => ReportColors.EgyptOrange,
        _ => ReportColors.Navy
    };
}
