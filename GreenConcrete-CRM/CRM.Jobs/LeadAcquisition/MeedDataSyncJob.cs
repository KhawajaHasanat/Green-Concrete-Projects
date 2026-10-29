using System.Data;
using System.Globalization;
using CRM.Data;
using CRM.Data.Entities;
using CRM.Jobs.Models.Meed;
using CRM.Shared.Enums;
using CRM.Shared.Utils;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CRM.Jobs.LeadAcquisition;

public class MeedDataSyncJob
{
    private readonly IConfiguration _configuration;
    private readonly CrmDbContext _crmDb;
    private readonly ILogger<MeedDataSyncJob> _logger;

    public MeedDataSyncJob(IConfiguration configuration, CrmDbContext crmDb, ILogger<MeedDataSyncJob> logger)
    {
        _configuration = configuration;
        _crmDb = crmDb;
        _logger = logger;
    }

    public async Task ExecuteAsync() => await ExecuteAsync(null, null);

    public async Task ExecuteAsync(string? customRunnerConnStr, string? customCrmConnStr)
    {
        var runnerConnStr = customRunnerConnStr
            ?? _configuration.GetConnectionString("MeedRunnerDb")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=MeedRunner;Trusted_Connection=True;";
        var crmConnStr = customCrmConnStr
            ?? _configuration.GetConnectionString("CrmDb")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=CRMLeads;Trusted_Connection=True;TrustServerCertificate=True;";

        _logger.LogInformation("==================================================================");
        _logger.LogInformation("Starting Bulk MEED Ingestion for Target Countries...");
        _logger.LogInformation("Source (MeedRunner): {Meed}", new SqlConnectionStringBuilder(runnerConnStr).DataSource);
        _logger.LogInformation("Target (CRMLeads)  : {Crm}", new SqlConnectionStringBuilder(crmConnStr).DataSource);
        _logger.LogInformation("==================================================================");

        CrmDbContext? localContext = null;
        CrmDbContext activeCrmDb = _crmDb;
        if (!string.IsNullOrWhiteSpace(customCrmConnStr))
        {
            var opts = new DbContextOptionsBuilder<CrmDbContext>()
                .UseSqlServer(crmConnStr)
                .Options;
            localContext = new CrmDbContext(opts);
            activeCrmDb = localContext;
        }

        try
        {
            using var runnerConn = new SqlConnection(runnerConnStr);
            await runnerConn.OpenAsync();

            // ── 1. Load All Target Projects from MeedRunner (Saudi Arabia, UAE, Egypt)
            _logger.LogInformation("Querying projects from MeedRunner database for UAE, KSA, and Egypt...");
            var runnerProjects = (await runnerConn.QueryAsync<MeedRunnerProjectRow>(@"
            SELECT 
                Id, MeedProjectId, ProjectName, Country, CityTown, LocationData,
                Industry, Sector, SubSector, Stage, Status,
                EstimatedBudgetValue, ProjectValue, NetValue,
                Description, ScopeOfWork, LastUpdatedOn, FirstDiscoveredAt, LastScrapedAt
            FROM Meed_Projects
            WHERE (Country IN ('Saudi Arabia', 'UAE', 'Egypt', 'Jordan', 'Iraq', 'Lebanon', 'Syria', 'KSA', 'EG', 'SA', 'AE', 'JO', 'IQ', 'LB', 'SY', 'United Arab Emirates')
               OR Country LIKE '%Saudi%' OR Country LIKE '%Emirates%' OR Country LIKE '%Egypt%'
               OR Country LIKE '%Jordan%' OR Country LIKE '%Iraq%' OR Country LIKE '%Lebanon%' OR Country LIKE '%Syria%'
               OR LocationData LIKE '%Saudi%' OR LocationData LIKE '%Emirates%' OR LocationData LIKE '%UAE%'
               OR LocationData LIKE '%Egypt%' OR LocationData LIKE '%Jordan%' OR LocationData LIKE '%Iraq%')
              AND ProjectName IS NOT NULL AND LEN(LTRIM(RTRIM(ProjectName))) > 0
        ")).ToList();

        _logger.LogInformation("Loaded {Count} target projects for KSA, UAE, Egypt, Jordan, Iraq, Lebanon, and Syria from MeedRunner.", runnerProjects.Count);

        // ── 2. Load All Stakeholders from MeedRunner
        _logger.LogInformation("Querying stakeholders from MeedRunner database...");
        var runnerStakeholders = (await runnerConn.QueryAsync<MeedRunnerStakeholderRow>(@"
            SELECT 
                Id, ProjectId, RoleCategory, CompanyName, ContactPerson,
                Designation, Phone, Email, Website, Location
            FROM Meed_Stakeholders
        ")).ToList();

        _logger.LogInformation("Loaded {Count} stakeholders from MeedRunner.", runnerStakeholders.Count);

        var stakeholdersByProjectId = runnerStakeholders
            .GroupBy(s => s.ProjectId)
            .ToDictionary(g => g.Key, g => g.ToList());

        // ── 3. Extract & Bulk Upsert Companies into CrmDb ────────────────────
        _logger.LogInformation("Processing contractor & client companies into CrmDb...");
        var existingCompaniesList = await activeCrmDb.Companies
            .AsNoTracking()
            .Select(c => new { c.Id, Name = c.Name.ToLower() })
            .ToListAsync();
        var existingCompanies = existingCompaniesList
            .GroupBy(c => c.Name)
            .ToDictionary(g => g.Key, g => g.First().Id);

        var companiesToInsert = new Dictionary<string, (string Name, string Country, string? City, string? Phone, string? Website, string? Industry)>();

        var projectLookup = runnerProjects
            .GroupBy(p => p.Id)
            .ToDictionary(g => g.Key, g => g.First());

        foreach (var s in runnerStakeholders)
        {
            if (!IsValidCompanyName(s.CompanyName)) continue;
            var key = s.CompanyName!.Trim().ToLower();

            if (!existingCompanies.ContainsKey(key) && !companiesToInsert.ContainsKey(key))
            {
                var projectCountry = projectLookup.TryGetValue(s.ProjectId, out var prj) ? prj.Country : null;
                var country = NormalizeCountry(s.Location) ?? NormalizeCountry(projectCountry) ?? "SA";
                companiesToInsert[key] = (
                    Name: s.CompanyName.Trim(),
                    Country: country,
                    City: s.Location,
                    Phone: PhoneFormatter.Format(s.Phone),
                    Website: s.Website,
                    Industry: s.RoleCategory ?? "Construction"
                );
            }
        }

        foreach (var rp in runnerProjects)
        {
            if (!string.IsNullOrWhiteSpace(rp.ProjectName) && rp.ProjectName.Contains(" - "))
            {
                var prefix = rp.ProjectName.Split(" - ")[0].Trim();
                if (prefix.Length >= 2 && prefix.Length <= 120 && IsValidCompanyName(prefix))
                {
                    var key = prefix.ToLower();
                    if (!existingCompanies.ContainsKey(key) && !companiesToInsert.ContainsKey(key))
                    {
                        var country = NormalizeCountry(rp.Country) ?? "SA";
                        companiesToInsert[key] = (
                            Name: prefix,
                            Country: country,
                            City: rp.CityTown ?? rp.LocationData,
                            Phone: null,
                            Website: null,
                            Industry: rp.Sector ?? rp.Industry ?? "Real Estate / Development"
                        );
                    }
                }
            }
        }

        if (companiesToInsert.Count > 0)
        {
            _logger.LogInformation("Bulk inserting {Count} new companies into CrmDb...", companiesToInsert.Count);
            var compTable = new DataTable();
            compTable.Columns.Add("Name", typeof(string));
            compTable.Columns.Add("Country", typeof(string));
            compTable.Columns.Add("City", typeof(string));
            compTable.Columns.Add("Phone", typeof(string));
            compTable.Columns.Add("Website", typeof(string));
            compTable.Columns.Add("Industry", typeof(string));
            compTable.Columns.Add("Size", typeof(int));
            compTable.Columns.Add("IsExistingCustomer", typeof(bool));
            compTable.Columns.Add("CreatedAt", typeof(DateTime));
            compTable.Columns.Add("UpdatedAt", typeof(DateTime));

            var now = DateTime.UtcNow;
            foreach (var c in companiesToInsert.Values)
            {
                var countryCode = (c.Country != null && c.Country.Length >= 2 ? c.Country[..2] : "SA").ToUpper();
                compTable.Rows.Add(
                    c.Name.Length > 500 ? c.Name[..500] : c.Name,
                    countryCode,
                    c.City != null && c.City.Length > 200 ? c.City[..200] : c.City,
                    c.Phone != null && c.Phone.Length > 50 ? c.Phone[..50] : c.Phone,
                    c.Website != null && c.Website.Length > 500 ? c.Website[..500] : c.Website,
                    c.Industry != null && c.Industry.Length > 200 ? c.Industry[..200] : c.Industry,
                    1, false, now, now
                );
            }

            using var bulk = new SqlBulkCopy(crmConnStr);
            bulk.BatchSize = 1000;
            bulk.BulkCopyTimeout = 300;
            bulk.DestinationTableName = "Companies";
            bulk.ColumnMappings.Add("Name", "Name");
            bulk.ColumnMappings.Add("Country", "Country");
            bulk.ColumnMappings.Add("City", "City");
            bulk.ColumnMappings.Add("Phone", "Phone");
            bulk.ColumnMappings.Add("Website", "Website");
            bulk.ColumnMappings.Add("Industry", "Industry");
            bulk.ColumnMappings.Add("Size", "Size");
            bulk.ColumnMappings.Add("IsExistingCustomer", "IsExistingCustomer");
            bulk.ColumnMappings.Add("CreatedAt", "CreatedAt");
            bulk.ColumnMappings.Add("UpdatedAt", "UpdatedAt");
            await bulk.WriteToServerAsync(compTable);
        }

        // Reload refreshed companies map
        var refreshedCompanies = await activeCrmDb.Companies
            .AsNoTracking()
            .Select(c => new { c.Id, Name = c.Name.ToLower() })
            .ToListAsync();
        var companyMap = refreshedCompanies
            .GroupBy(c => c.Name)
            .ToDictionary(g => g.Key, g => g.First().Id);

        int defaultCompanyId = companyMap.TryGetValue("private developer", out var pdId)
            ? pdId
            : (companyMap.TryGetValue("unknown developer", out var unkId) ? unkId : companyMap.Values.FirstOrDefault());

        // ── 4. Extract & Bulk Upsert Contacts into CrmDb ─────────────────────
        _logger.LogInformation("Processing decision makers and stakeholder contacts...");
        var existingContactsList = await activeCrmDb.Contacts
            .AsNoTracking()
            .Select(c => new { c.Id, c.CompanyId, Name = c.Name.ToLower(), c.TenderNumber, c.Phone, c.Email, c.Title })
            .ToListAsync();

        var existingContactMap = existingContactsList
            .GroupBy(c => (c.Name, c.CompanyId, Tender: c.TenderNumber ?? ""))
            .ToDictionary(g => g.Key, g => g.First());

        var contactsToInsert = new List<(string Name, int CompanyId, string? Title, string? Phone, string? Email, int Role, string? TenderNumber)>();
        var contactsToUpdate = new Dictionary<int, (string? Phone, string? Email, string? TenderNumber, string? Title)>();

        foreach (var s in runnerStakeholders)
        {
            if (!IsValidCompanyName(s.CompanyName) && string.IsNullOrWhiteSpace(s.ContactPerson)) continue;
            var companyKey = (s.CompanyName ?? "").Trim().ToLower();
            var compId = companyMap.TryGetValue(companyKey, out var cid) ? cid : defaultCompanyId;

            var contactName = !string.IsNullOrWhiteSpace(s.ContactPerson)
                ? s.ContactPerson.Trim()
                : (!string.IsNullOrWhiteSpace(s.CompanyName) && !string.IsNullOrWhiteSpace(s.Phone) ? $"{s.CompanyName} Office"
                   : (!string.IsNullOrWhiteSpace(s.CompanyName) && !string.IsNullOrWhiteSpace(s.Email) ? $"{s.CompanyName} Representative" : null));

            if (string.IsNullOrWhiteSpace(contactName)) continue;
            var tenderRef = projectLookup.TryGetValue(s.ProjectId, out var prj) ? $"MEED-{prj.MeedProjectId}" : null;
            var key = (contactName.ToLower(), compId, Tender: tenderRef ?? "");

            var formattedPhone = PhoneFormatter.Format(s.Phone);
            var validatedEmail = PhoneFormatter.IsValidEmail(s.Email) ? s.Email!.Trim() : null;
            var validatedPhone = !string.IsNullOrWhiteSpace(formattedPhone) ? formattedPhone : null;

            // Reject contacts that have neither a valid phone nor a valid email and no specific person name
            if (validatedPhone == null && validatedEmail == null && string.IsNullOrWhiteSpace(s.ContactPerson)) continue;

            if (!existingContactMap.TryGetValue(key, out var existing))
            {
                var role = 8; // Other
                var titleLower = (s.Designation ?? s.RoleCategory ?? "").ToLower();
                if (titleLower.Contains("procurement") || titleLower.Contains("purchase")) role = 4;
                else if (titleLower.Contains("manager") || titleLower.Contains("director") || titleLower.Contains("client") || titleLower.Contains("owner")) role = 5;
                else if (titleLower.Contains("engineer") || titleLower.Contains("architect") || titleLower.Contains("consultant")) role = 6;
                else if (titleLower.Contains("contractor")) role = 2;

                contactsToInsert.Add((
                    Name: contactName,
                    CompanyId: compId,
                    Title: s.Designation ?? s.RoleCategory,
                    Phone: validatedPhone,
                    Email: validatedEmail,
                    Role: role,
                    TenderNumber: tenderRef
                ));
                existingContactMap[key] = new { Id = 0, CompanyId = compId, Name = key.Item1, TenderNumber = tenderRef, Phone = validatedPhone, Email = validatedEmail, Title = s.Designation ?? s.RoleCategory };
            }
            else
            {
                bool needsUpdate = false;
                string? updatePhone = null;
                string? updateEmail = null;
                string? updateTender = null;
                string? updateTitle = null;

                if (string.IsNullOrWhiteSpace(existing.TenderNumber) && !string.IsNullOrWhiteSpace(tenderRef))
                {
                    updateTender = tenderRef;
                    needsUpdate = true;
                }
                if (string.IsNullOrWhiteSpace(existing.Phone) && !string.IsNullOrWhiteSpace(formattedPhone))
                {
                    updatePhone = formattedPhone;
                    needsUpdate = true;
                }
                if (string.IsNullOrWhiteSpace(existing.Email) && !string.IsNullOrWhiteSpace(s.Email))
                {
                    updateEmail = s.Email;
                    needsUpdate = true;
                }
                if (string.IsNullOrWhiteSpace(existing.Title) && !string.IsNullOrWhiteSpace(s.Designation))
                {
                    updateTitle = s.Designation;
                    needsUpdate = true;
                }

                if (needsUpdate && existing.Id > 0)
                {
                    if (!contactsToUpdate.TryGetValue(existing.Id, out var cur))
                    {
                        contactsToUpdate[existing.Id] = (updatePhone, updateEmail, updateTender, updateTitle);
                    }
                    else
                    {
                        contactsToUpdate[existing.Id] = (
                            cur.Phone ?? updatePhone,
                            cur.Email ?? updateEmail,
                            cur.TenderNumber ?? updateTender,
                            cur.Title ?? updateTitle
                        );
                    }
                }
            }
        }

        if (contactsToInsert.Count > 0)
        {
            _logger.LogInformation("Bulk inserting {Count} new contacts into CrmDb...", contactsToInsert.Count);
            var ctTable = new DataTable();
            ctTable.Columns.Add("CompanyId", typeof(int));
            ctTable.Columns.Add("Name", typeof(string));
            ctTable.Columns.Add("Role", typeof(int));
            ctTable.Columns.Add("Phone", typeof(string));
            ctTable.Columns.Add("Email", typeof(string));
            ctTable.Columns.Add("Title", typeof(string));
            ctTable.Columns.Add("TenderNumber", typeof(string));
            ctTable.Columns.Add("IsPrimary", typeof(bool));
            ctTable.Columns.Add("ConsentGiven", typeof(bool));
            ctTable.Columns.Add("CreatedAt", typeof(DateTime));
            ctTable.Columns.Add("UpdatedAt", typeof(DateTime));

            var now = DateTime.UtcNow;
            foreach (var c in contactsToInsert)
            {
                ctTable.Rows.Add(
                    c.CompanyId,
                    c.Name.Length > 200 ? c.Name[..200] : c.Name,
                    c.Role,
                    c.Phone != null && c.Phone.Length > 50 ? c.Phone[..50] : c.Phone,
                    c.Email != null && c.Email.Length > 256 ? c.Email[..256] : c.Email,
                    c.Title != null && c.Title.Length > 200 ? c.Title[..200] : c.Title,
                    c.TenderNumber != null && c.TenderNumber.Length > 100 ? c.TenderNumber[..100] : c.TenderNumber,
                    true, false, now, now
                );
            }

            using var bulk = new SqlBulkCopy(crmConnStr);
            bulk.BatchSize = 1000;
            bulk.BulkCopyTimeout = 300;
            bulk.DestinationTableName = "Contacts";
            bulk.ColumnMappings.Add("CompanyId", "CompanyId");
            bulk.ColumnMappings.Add("Name", "Name");
            bulk.ColumnMappings.Add("Role", "Role");
            bulk.ColumnMappings.Add("Phone", "Phone");
            bulk.ColumnMappings.Add("Email", "Email");
            bulk.ColumnMappings.Add("Title", "Title");
            bulk.ColumnMappings.Add("TenderNumber", "TenderNumber");
            bulk.ColumnMappings.Add("IsPrimary", "IsPrimary");
            bulk.ColumnMappings.Add("ConsentGiven", "ConsentGiven");
            bulk.ColumnMappings.Add("CreatedAt", "CreatedAt");
            bulk.ColumnMappings.Add("UpdatedAt", "UpdatedAt");
            await bulk.WriteToServerAsync(ctTable);
        }

        if (contactsToUpdate.Count > 0)
        {
            _logger.LogInformation("Enriching {Count} existing contacts with new Phone, Email, or TenderNumber...", contactsToUpdate.Count);
            using var updateConn = new SqlConnection(crmConnStr);
            await updateConn.OpenAsync();
            
            await updateConn.ExecuteAsync(@"
                IF OBJECT_ID('tempdb..#TempContactsToUpdate') IS NOT NULL DROP TABLE #TempContactsToUpdate;
                CREATE TABLE #TempContactsToUpdate (
                    Id INT NOT NULL PRIMARY KEY,
                    Phone NVARCHAR(50) NULL,
                    Email NVARCHAR(256) NULL,
                    TenderNumber NVARCHAR(100) NULL,
                    Title NVARCHAR(200) NULL
                );");

            var updateDt = new DataTable();
            updateDt.Columns.Add("Id", typeof(int));
            updateDt.Columns.Add("Phone", typeof(string));
            updateDt.Columns.Add("Email", typeof(string));
            updateDt.Columns.Add("TenderNumber", typeof(string));
            updateDt.Columns.Add("Title", typeof(string));

            foreach (var kvp in contactsToUpdate)
            {
                var c = kvp.Value;
                updateDt.Rows.Add(
                    kvp.Key,
                    c.Phone != null && c.Phone.Length > 50 ? c.Phone[..50] : c.Phone,
                    c.Email != null && c.Email.Length > 256 ? c.Email[..256] : c.Email,
                    c.TenderNumber != null && c.TenderNumber.Length > 100 ? c.TenderNumber[..100] : c.TenderNumber,
                    c.Title != null && c.Title.Length > 200 ? c.Title[..200] : c.Title
                );
            }

            using (var bulkUpdate = new SqlBulkCopy(updateConn))
            {
                bulkUpdate.DestinationTableName = "#TempContactsToUpdate";
                bulkUpdate.BulkCopyTimeout = 300;
                bulkUpdate.ColumnMappings.Add("Id", "Id");
                bulkUpdate.ColumnMappings.Add("Phone", "Phone");
                bulkUpdate.ColumnMappings.Add("Email", "Email");
                bulkUpdate.ColumnMappings.Add("TenderNumber", "TenderNumber");
                bulkUpdate.ColumnMappings.Add("Title", "Title");
                await bulkUpdate.WriteToServerAsync(updateDt);
            }

            var rowsAffected = await updateConn.ExecuteAsync(@"
                UPDATE c
                SET c.Phone = CASE WHEN (c.Phone IS NULL OR c.Phone = '') AND (t.Phone IS NOT NULL AND t.Phone <> '') THEN t.Phone ELSE c.Phone END,
                    c.Email = CASE WHEN (c.Email IS NULL OR c.Email = '') AND (t.Email IS NOT NULL AND t.Email <> '') THEN t.Email ELSE c.Email END,
                    c.TenderNumber = CASE WHEN (c.TenderNumber IS NULL OR c.TenderNumber = '') AND (t.TenderNumber IS NOT NULL AND t.TenderNumber <> '') THEN t.TenderNumber ELSE c.TenderNumber END,
                    c.Title = CASE WHEN (c.Title IS NULL OR c.Title = '') AND (t.Title IS NOT NULL AND t.Title <> '') THEN t.Title ELSE c.Title END,
                    c.UpdatedAt = GETUTCDATE()
                FROM Contacts c
                JOIN #TempContactsToUpdate t ON c.Id = t.Id;
                
                DROP TABLE #TempContactsToUpdate;");

            _logger.LogInformation("Successfully enriched {Rows} existing contacts with updated details!", rowsAffected);
        }

        // Reload contact mapping strictly by TenderNumber (eliminates cross-project contact leakage)
        var refreshedContacts = await activeCrmDb.Contacts
            .AsNoTracking()
            .Where(c => !string.IsNullOrEmpty(c.TenderNumber))
            .Select(c => new { c.Id, c.TenderNumber, c.Phone, c.Email })
            .ToListAsync();
        var contactLookupByTender = refreshedContacts
            .GroupBy(c => c.TenderNumber!)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(c => (!string.IsNullOrEmpty(c.Phone) && !string.IsNullOrEmpty(c.Email)) ? 3 :
                                              !string.IsNullOrEmpty(c.Email) ? 2 :
                                              !string.IsNullOrEmpty(c.Phone) ? 1 : 0)
                      .First().Id);

        // ── 5. Bulk Insert / Upsert Projects into CrmDb ───────────────────────
        _logger.LogInformation("Processing {Count} target projects into CrmDb.Projects...", runnerProjects.Count);
        var existingProjects = await activeCrmDb.Projects
            .AsNoTracking()
            .Select(p => new { p.Id, Name = p.Name.ToLower(), p.TenderNumber })
            .ToListAsync();

        var existingProjectByName = existingProjects
            .GroupBy(p => p.Name)
            .ToDictionary(g => g.Key, g => g.First().Id);
        var existingProjectByTender = existingProjects
            .Where(p => !string.IsNullOrEmpty(p.TenderNumber))
            .GroupBy(p => p.TenderNumber!)
            .ToDictionary(g => g.Key, g => g.First().Id);

        var projectsToInsert = new List<(
            string Name, int CompanyId, int Stage, decimal? EstimatedValue,
            decimal? EstimatedVolume, string? Country, string? SiteRegion, string? SiteAddress,
            string? Description, string TenderNumber, DateTime CreatedAt)>();

        foreach (var rp in runnerProjects)
        {
            var key = rp.ProjectName.Trim().ToLower();
            var tenderRef = $"MEED-{rp.MeedProjectId}";

            if (existingProjectByName.ContainsKey(key) || existingProjectByTender.ContainsKey(tenderRef))
                continue;

            int compId = defaultCompanyId;
            if (stakeholdersByProjectId.TryGetValue(rp.Id, out var pStakeholders))
            {
                var preferred = pStakeholders.FirstOrDefault(s => (s.RoleCategory ?? "").Contains("Contractor") && IsValidCompanyName(s.CompanyName))
                             ?? pStakeholders.FirstOrDefault(s => IsValidCompanyName(s.CompanyName));
                if (preferred != null && companyMap.TryGetValue(preferred.CompanyName!.Trim().ToLower(), out var cid))
                {
                    compId = cid;
                }
            }

            // If no preferred contractor/stakeholder company found, resolve by project title prefix (e.g. Retal, RCU, etc.)
            if (compId == defaultCompanyId && !string.IsNullOrWhiteSpace(rp.ProjectName) && rp.ProjectName.Contains(" - "))
            {
                var prefix = rp.ProjectName.Split(" - ")[0].Trim().ToLower();
                if (companyMap.TryGetValue(prefix, out var devCompId))
                {
                    compId = devCompId;
                }
            }

            var stage = 0; // Planning
            var stageLower = (rp.Stage ?? rp.Status ?? "").ToLower();
            if (stageLower.Contains("construction") || stageLower.Contains("execution") || stageLower.Contains("awarded")) stage = 1; // Construction
            else if (stageLower.Contains("tender") || stageLower.Contains("bidding")) stage = 2; // Tender
            else if (stageLower.Contains("completed")) stage = 3; // Completed

            var val = rp.ProjectValue ?? rp.EstimatedBudgetValue ?? rp.NetValue;
            decimal? estVol = val.HasValue && val.Value > 0 ? Math.Round(val.Value / 320m, 0) : null;
            var countryCode = NormalizeCountry(rp.Country) ?? "SA";

            DateTime projectDate = rp.FirstDiscoveredAt ?? DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(rp.LastUpdatedOn) &&
                DateTime.TryParseExact(rp.LastUpdatedOn.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedMeedDate))
            {
                projectDate = parsedMeedDate;
            }

            projectsToInsert.Add((
                Name: rp.ProjectName.Trim(),
                CompanyId: compId,
                Stage: stage,
                EstimatedValue: val,
                EstimatedVolume: estVol,
                Country: countryCode,
                SiteRegion: rp.CityTown ?? rp.Country,
                SiteAddress: string.IsNullOrWhiteSpace(rp.LocationData) ? $"{rp.CityTown}, {countryCode}" : rp.LocationData,
                Description: rp.Sector ?? rp.Industry ?? rp.ScopeOfWork,
                TenderNumber: tenderRef,
                CreatedAt: projectDate
            ));
        }

        if (projectsToInsert.Count > 0)
        {
            _logger.LogInformation("Bulk inserting {Count} new projects into CrmDb...", projectsToInsert.Count);
            var projTable = new DataTable();
            projTable.Columns.Add("CompanyId", typeof(int));
            projTable.Columns.Add("Name", typeof(string));
            projTable.Columns.Add("Type", typeof(int));
            projTable.Columns.Add("Stage", typeof(int));
            projTable.Columns.Add("EstimatedValue", typeof(decimal));
            projTable.Columns.Add("EstimatedVolume", typeof(decimal));
            projTable.Columns.Add("Country", typeof(string));
            projTable.Columns.Add("SiteRegion", typeof(string));
            projTable.Columns.Add("SiteAddress", typeof(string));
            projTable.Columns.Add("Description", typeof(string));
            projTable.Columns.Add("TenderNumber", typeof(string));
            projTable.Columns.Add("CreatedAt", typeof(DateTime));
            projTable.Columns.Add("UpdatedAt", typeof(DateTime));

            foreach (var p in projectsToInsert)
            {
                projTable.Rows.Add(
                    p.CompanyId,
                    p.Name.Length > 500 ? p.Name[..500] : p.Name,
                    0, // Commercial
                    p.Stage,
                    p.EstimatedValue.HasValue ? (object)p.EstimatedValue.Value : DBNull.Value,
                    p.EstimatedVolume.HasValue ? (object)p.EstimatedVolume.Value : DBNull.Value,
                    p.Country,
                    p.SiteRegion != null && p.SiteRegion.Length > 200 ? p.SiteRegion[..200] : p.SiteRegion,
                    p.SiteAddress != null && p.SiteAddress.Length > 500 ? p.SiteAddress[..500] : p.SiteAddress,
                    p.Description != null && p.Description.Length > 1000 ? p.Description[..1000] : p.Description,
                    p.TenderNumber,
                    p.CreatedAt,
                    p.CreatedAt
                );
            }

            using var bulk = new SqlBulkCopy(crmConnStr);
            bulk.BatchSize = 1000;
            bulk.BulkCopyTimeout = 300;
            bulk.DestinationTableName = "Projects";
            bulk.ColumnMappings.Add("CompanyId", "CompanyId");
            bulk.ColumnMappings.Add("Name", "Name");
            bulk.ColumnMappings.Add("Type", "Type");
            bulk.ColumnMappings.Add("Stage", "Stage");
            bulk.ColumnMappings.Add("EstimatedValue", "EstimatedValue");
            bulk.ColumnMappings.Add("EstimatedVolume", "EstimatedVolume");
            bulk.ColumnMappings.Add("Country", "Country");
            bulk.ColumnMappings.Add("SiteRegion", "SiteRegion");
            bulk.ColumnMappings.Add("SiteAddress", "SiteAddress");
            bulk.ColumnMappings.Add("Description", "Description");
            bulk.ColumnMappings.Add("TenderNumber", "TenderNumber");
            bulk.ColumnMappings.Add("CreatedAt", "CreatedAt");
            bulk.ColumnMappings.Add("UpdatedAt", "UpdatedAt");
            await bulk.WriteToServerAsync(projTable);
        }

        // ── 6. Bulk Insert Leads into CrmDb ──────────────────────────────────
        _logger.LogInformation("Generating and linking CRM leads for all projects...");
        var allCrmProjects = await activeCrmDb.Projects
            .AsNoTracking()
            .Select(p => new { p.Id, p.CompanyId, p.EstimatedValue, p.Stage, p.SiteRegion, p.TenderNumber, p.Name, p.Description, p.Country, p.CreatedAt, p.UpdatedAt })
            .ToListAsync();

        var existingLeadProjectIds = (await activeCrmDb.Leads
            .AsNoTracking()
            .Where(l => l.ProjectId.HasValue)
            .Select(l => l.ProjectId!.Value)
            .ToListAsync()).ToHashSet();

        var leadsToInsert = new List<(
            int CompanyId, int? ContactId, int ProjectId, int Source,
            string SourceDetail, int Stage, int Score, string Notes, DateTime CreatedAt)>();

        foreach (var cp in allCrmProjects)
        {
            if (existingLeadProjectIds.Contains(cp.Id)) continue;

            var contactId = (!string.IsNullOrWhiteSpace(cp.TenderNumber) && contactLookupByTender.TryGetValue(cp.TenderNumber, out var ctid)) ? (int?)ctid : null;
            var countryCode = NormalizeCountry(cp.Country) ?? NormalizeCountry(cp.SiteRegion) ?? NormalizeCountry(cp.Description) ?? "SA";

            int score = 50;
            if (cp.EstimatedValue.HasValue && cp.EstimatedValue.Value > 50_000_000) score += 25;
            else if (cp.EstimatedValue.HasValue && cp.EstimatedValue.Value > 10_000_000) score += 15;
            if (contactId.HasValue) score += 15;
            if (cp.Stage == ProjectStage.Construction || cp.Stage == ProjectStage.Tender) score += 10;
            if (score > 100) score = 100;

            var notes = $"MEED Project: {cp.Name}\nSector: {cp.Description ?? "Construction"}\nLocation: {cp.SiteRegion}, {countryCode}\nEstimated Value: {cp.EstimatedValue?.ToString("N0") ?? "N/A"} SAR";

            leadsToInsert.Add((
                CompanyId: cp.CompanyId,
                ContactId: contactId,
                ProjectId: cp.Id,
                Source: 20, // LeadSource.MEED
                SourceDetail: $"{cp.TenderNumber ?? "MEED"} ({countryCode})",
                Stage: 0, // LeadStage.New
                Score: score,
                Notes: notes,
                CreatedAt: cp.CreatedAt
            ));
        }

        if (leadsToInsert.Count > 0)
        {
            _logger.LogInformation("Bulk inserting {Count} new leads into CrmDb...", leadsToInsert.Count);
            var leadTable = new DataTable();
            leadTable.Columns.Add("CompanyId", typeof(int));
            leadTable.Columns.Add("ContactId", typeof(int));
            leadTable.Columns.Add("ProjectId", typeof(int));
            leadTable.Columns.Add("Source", typeof(int));
            leadTable.Columns.Add("SourceDetail", typeof(string));
            leadTable.Columns.Add("Stage", typeof(int));
            leadTable.Columns.Add("Score", typeof(int));
            leadTable.Columns.Add("Notes", typeof(string));
            leadTable.Columns.Add("IsEscalated", typeof(bool));
            leadTable.Columns.Add("CreatedAt", typeof(DateTime));
            leadTable.Columns.Add("UpdatedAt", typeof(DateTime));

            foreach (var l in leadsToInsert)
            {
                leadTable.Rows.Add(
                    l.CompanyId,
                    l.ContactId.HasValue ? (object)l.ContactId.Value : DBNull.Value,
                    l.ProjectId,
                    l.Source,
                    l.SourceDetail != null && l.SourceDetail.Length > 200 ? l.SourceDetail[..200] : l.SourceDetail,
                    l.Stage,
                    l.Score,
                    l.Notes != null && l.Notes.Length > 2000 ? l.Notes[..2000] : l.Notes,
                    false,
                    l.CreatedAt,
                    l.CreatedAt
                );
            }

            using var bulk = new SqlBulkCopy(crmConnStr);
            bulk.BatchSize = 1000;
            bulk.BulkCopyTimeout = 300;
            bulk.DestinationTableName = "Leads";
            bulk.ColumnMappings.Add("CompanyId", "CompanyId");
            bulk.ColumnMappings.Add("ContactId", "ContactId");
            bulk.ColumnMappings.Add("ProjectId", "ProjectId");
            bulk.ColumnMappings.Add("Source", "Source");
            bulk.ColumnMappings.Add("SourceDetail", "SourceDetail");
            bulk.ColumnMappings.Add("Stage", "Stage");
            bulk.ColumnMappings.Add("Score", "Score");
            bulk.ColumnMappings.Add("Notes", "Notes");
            bulk.ColumnMappings.Add("IsEscalated", "IsEscalated");
            bulk.ColumnMappings.Add("CreatedAt", "CreatedAt");
            bulk.ColumnMappings.Add("UpdatedAt", "UpdatedAt");
            await bulk.WriteToServerAsync(leadTable);
        }

        // ── 7. Refresh Existing Projects & Leads with Latest MEED LastUpdatedOn Updates ──
        try
        {
            _logger.LogInformation("Synchronizing latest MEED LastUpdatedOn dates and status updates to existing CRM projects and leads...");
            using var crmConn = new SqlConnection(crmConnStr);
            await crmConn.OpenAsync();
            var refreshedCount = await crmConn.ExecuteAsync(@"
                UPDATE p
                SET 
                    p.CreatedAt = TRY_CONVERT(DATETIME, mp.LastUpdatedOn, 103),
                    p.UpdatedAt = GETDATE(),
                    p.Name = CASE 
                                WHEN p.Name LIKE '%Robot Detection%' AND mp.ProjectName NOT LIKE '%Robot Detection%' 
                                THEN mp.ProjectName 
                                ELSE p.Name 
                             END,
                    p.Stage = CASE 
                                WHEN LOWER(mp.Stage) LIKE '%construction%' OR LOWER(mp.Stage) LIKE '%execution%' OR LOWER(mp.Stage) LIKE '%awarded%' THEN 1
                                WHEN LOWER(mp.Stage) LIKE '%tender%' OR LOWER(mp.Stage) LIKE '%bidding%' THEN 2
                                WHEN LOWER(mp.Stage) LIKE '%completed%' THEN 3
                                ELSE p.Stage
                              END,
                    p.EstimatedValue = COALESCE(mp.ProjectValue, mp.EstimatedBudgetValue, mp.NetValue, p.EstimatedValue)
                FROM Projects p
                INNER JOIN MeedRunner.dbo.Meed_Projects mp ON p.TenderNumber = ('MEED-' + CAST(mp.MeedProjectId AS VARCHAR(50)))
                WHERE mp.LastUpdatedOn IS NOT NULL AND mp.LastUpdatedOn != ''
                  AND TRY_CONVERT(DATE, mp.LastUpdatedOn, 103) IS NOT NULL
                  AND (
                      CAST(p.CreatedAt AS DATE) != TRY_CONVERT(DATE, mp.LastUpdatedOn, 103)
                      OR (p.Name LIKE '%Robot Detection%' AND mp.ProjectName NOT LIKE '%Robot Detection%')
                  );

                UPDATE l
                SET 
                    l.CreatedAt = p.CreatedAt,
                    l.UpdatedAt = GETDATE()
                FROM Leads l
                INNER JOIN Projects p ON l.ProjectId = p.Id
                WHERE CAST(l.CreatedAt AS DATE) != CAST(p.CreatedAt AS DATE);

                -- Link existing leads to their newly enriched project contacts
                WITH RankedContacts AS (
                    SELECT 
                        c.Id AS ContactId,
                        c.TenderNumber,
                        ROW_NUMBER() OVER (
                            PARTITION BY c.TenderNumber 
                            ORDER BY 
                                CASE WHEN c.Phone IS NOT NULL AND c.Phone <> '' AND c.Email IS NOT NULL AND c.Email <> '' THEN 3
                                     WHEN c.Email IS NOT NULL AND c.Email <> '' THEN 2
                                     WHEN c.Phone IS NOT NULL AND c.Phone <> '' THEN 1
                                     ELSE 0 END DESC,
                                c.Id DESC
                        ) AS rn
                    FROM Contacts c
                    WHERE c.TenderNumber IS NOT NULL AND c.TenderNumber <> ''
                )
                UPDATE l
                SET l.ContactId = rc.ContactId,
                    l.UpdatedAt = GETDATE()
                FROM Leads l
                INNER JOIN Projects p ON l.ProjectId = p.Id
                INNER JOIN RankedContacts rc ON rc.TenderNumber = p.TenderNumber AND rc.rn = 1
                WHERE (l.ContactId IS NULL 
                   OR l.ContactId NOT IN (SELECT Id FROM Contacts WHERE (Phone IS NOT NULL AND Phone <> '') OR (Email IS NOT NULL AND Email <> '')));

                -- Re-align Projects and Leads company assignments if currently default/private developer and contact has real company
                UPDATE p
                SET p.CompanyId = c.CompanyId,
                    p.UpdatedAt = GETDATE()
                FROM Projects p
                INNER JOIN Contacts c ON c.TenderNumber = p.TenderNumber AND c.CompanyId NOT IN (1, 28)
                WHERE p.CompanyId IN (1, 28);

                UPDATE l
                SET l.CompanyId = p.CompanyId,
                    l.UpdatedAt = GETDATE()
                FROM Leads l
                INNER JOIN Projects p ON l.ProjectId = p.Id
                WHERE l.CompanyId IN (1, 28) AND p.CompanyId NOT IN (1, 28);
            ", commandTimeout: 300);

            _logger.LogInformation("Successfully refreshed existing CRM records, linked leads to enriched contacts, and updated company assignments ({Count} affected rows).", refreshedCount);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Non-critical: could not execute existing project refresh query.");
        }

        _logger.LogInformation("==================================================================");
        _logger.LogInformation("BULK MEED INGESTION COMPLETED SUCCESSFULLY!");
        _logger.LogInformation("==================================================================");
        }
        finally
        {
            localContext?.Dispose();
        }
    }

    private static string? NormalizeCountry(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        if (trimmed.Contains("Saudi", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("KSA", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Riyadh", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Jeddah", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Dammam", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Tabuk", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Neom", StringComparison.OrdinalIgnoreCase))
            return "SA";

        if (trimmed.Contains("Emirates", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("UAE", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Dubai", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Abu Dhabi", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Sharjah", StringComparison.OrdinalIgnoreCase))
            return "AE";

        if (trimmed.Contains("Egypt", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Cairo", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Alexandria", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Giza", StringComparison.OrdinalIgnoreCase))
            return "EG";

        if (trimmed.Contains("Qatar", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Doha", StringComparison.OrdinalIgnoreCase))
            return "QA";

        if (trimmed.Contains("Kuwait", StringComparison.OrdinalIgnoreCase))
            return "KW";

        if (trimmed.Contains("Oman", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Muscat", StringComparison.OrdinalIgnoreCase))
            return "OM";

        if (trimmed.Contains("Bahrain", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Manama", StringComparison.OrdinalIgnoreCase))
            return "BH";

        if (trimmed.Contains("Jordan", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Amman", StringComparison.OrdinalIgnoreCase))
            return "JO";

        if (trimmed.Contains("Lebanon", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Beirut", StringComparison.OrdinalIgnoreCase))
            return "LB";

        if (trimmed.Contains("Iraq", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Baghdad", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Basra", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Erbil", StringComparison.OrdinalIgnoreCase))
            return "IQ";

        if (trimmed.Contains("Syria", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Contains("Damascus", StringComparison.OrdinalIgnoreCase))
            return "SY";

        if (trimmed.Length == 2)
            return trimmed.ToUpper();

        return null;
    }

    private static bool IsValidCompanyName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        var trimmed = name.Trim();
        if (trimmed == "-" || trimmed == "—" || trimmed == "N/A" || trimmed == "TBD" || trimmed == "Unknown") return false;
        
        // Date strings
        if (System.Text.RegularExpressions.Regex.IsMatch(trimmed, @"^\d{1,2}[/-]\d{1,2}[/-]\d{2,4}")) return false;
        if (System.Text.RegularExpressions.Regex.IsMatch(trimmed, @"^\d{1,2}\s+(Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) return false;
        
        // Progress logs / sentences
        if (trimmed.Contains("We have not been able", StringComparison.OrdinalIgnoreCase)) return false;
        if (trimmed.Contains("works are progressing", StringComparison.OrdinalIgnoreCase)) return false;
        if (trimmed.Contains("The project", StringComparison.OrdinalIgnoreCase)) return false;
        if (trimmed.Contains("submission has taken place", StringComparison.OrdinalIgnoreCase)) return false;
        if (trimmed.Contains("Design works", StringComparison.OrdinalIgnoreCase)) return false;
        if (trimmed.Contains("Construction of", StringComparison.OrdinalIgnoreCase)) return false;
        if (trimmed.Contains("Installation of", StringComparison.OrdinalIgnoreCase)) return false;
        if (trimmed.Contains("Laying of", StringComparison.OrdinalIgnoreCase)) return false;
        
        // Numbered lists
        if (System.Text.RegularExpressions.Regex.IsMatch(trimmed, @"^\d+\.\s+")) return false;
        
        // Long sentences
        if (trimmed.Length > 90 && (trimmed.Contains('.') || trimmed.Contains(" is ") || trimmed.Contains(" are "))) return false;

        return true;
    }
}

public class MeedRunnerProjectRow
{
    public int Id { get; set; }
    public long MeedProjectId { get; set; }
    public string ProjectName { get; set; } = string.Empty;
    public string? Country { get; set; }
    public string? CityTown { get; set; }
    public string? LocationData { get; set; }
    public string? Industry { get; set; }
    public string? Sector { get; set; }
    public string? SubSector { get; set; }
    public string? Stage { get; set; }
    public string? Status { get; set; }
    public decimal? EstimatedBudgetValue { get; set; }
    public decimal? ProjectValue { get; set; }
    public decimal? NetValue { get; set; }
    public string? Description { get; set; }
    public string? ScopeOfWork { get; set; }
    public string? LastUpdatedOn { get; set; }
    public DateTime? FirstDiscoveredAt { get; set; }
    public DateTime? LastScrapedAt { get; set; }
}

public class MeedRunnerStakeholderRow
{
    public int Id { get; set; }
    public int ProjectId { get; set; }
    public string? RoleCategory { get; set; }
    public string? CompanyName { get; set; }
    public string? ContactPerson { get; set; }
    public string? Designation { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Website { get; set; }
    public string? Location { get; set; }
}
