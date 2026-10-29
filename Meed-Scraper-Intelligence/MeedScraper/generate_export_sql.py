import sys
import os
import decimal
import datetime
import pyodbc

def sql_escape(val):
    if val is None:
        return "NULL"
    if isinstance(val, bool):
        return "1" if val else "0"
    if isinstance(val, (int, float, decimal.Decimal)):
        return str(val)
    if isinstance(val, (datetime.datetime, datetime.date)):
        return f"'{val.strftime('%Y-%m-%dT%H:%M:%S')}'"
    # String escaping
    s = str(val).replace("'", "''")
    return f"N'{s}'"

def generate_export_script(month_pattern="09/2026", output_filename="September_2026_MeedData_Export.sql"):
    conn_str = "DRIVER={ODBC Driver 17 for SQL Server};SERVER=(localdb)\\MSSQLLocalDB;DATABASE=MeedRunner;Trusted_Connection=yes;"
    conn = pyodbc.connect(conn_str)
    cursor = conn.cursor()

    print(f"Fetching projects matching LastUpdatedOn LIKE '%{month_pattern}%'...")
    cursor.execute(f"SELECT * FROM Meed_Projects WHERE LastUpdatedOn LIKE '%{month_pattern}%' ORDER BY Id ASC")
    project_rows = cursor.fetchall()
    project_cols = [desc[0] for desc in cursor.description]

    print(f"Found {len(project_rows)} projects.")

    if not project_rows:
        print("No projects found matching the pattern.")
        return

    # Map of internal Id to MeedProjectId
    id_to_meed_id = {row.Id: row.MeedProjectId for row in project_rows}
    internal_ids_tuple = tuple(id_to_meed_id.keys())
    
    # In case there's only 1 ID, format tuple properly for SQL IN clause
    in_clause = f"({internal_ids_tuple[0]})" if len(internal_ids_tuple) == 1 else str(internal_ids_tuple)

    # Fetch child tables
    print("Fetching milestones...")
    cursor.execute(f"SELECT * FROM Meed_ProjectMilestones WHERE ProjectId IN {in_clause} ORDER BY ProjectId, Id")
    milestones = cursor.fetchall()
    milestone_cols = [desc[0] for desc in cursor.description]

    print("Fetching stakeholders...")
    cursor.execute(f"SELECT * FROM Meed_Stakeholders WHERE ProjectId IN {in_clause} ORDER BY ProjectId, Id")
    stakeholders = cursor.fetchall()
    stakeholder_cols = [desc[0] for desc in cursor.description]

    print("Fetching potential bidders...")
    cursor.execute(f"SELECT * FROM Meed_PotentialBidders WHERE ProjectId IN {in_clause} ORDER BY ProjectId, Id")
    bidders = cursor.fetchall()
    bidder_cols = [desc[0] for desc in cursor.description]

    print("Fetching capacities...")
    cursor.execute(f"SELECT * FROM Meed_Capacities WHERE ProjectId IN {in_clause} ORDER BY ProjectId, Id")
    capacities = cursor.fetchall()
    capacity_cols = [desc[0] for desc in cursor.description]

    print("Fetching related packages...")
    cursor.execute(f"SELECT * FROM Meed_RelatedPackages WHERE ProjectId IN {in_clause} ORDER BY ProjectId, Id")
    packages = cursor.fetchall()
    package_cols = [desc[0] for desc in cursor.description]

    conn.close()

    print(f"Generating SQL file: {output_filename} ...")

    with open(output_filename, "w", encoding="utf-8") as f:
        # Header
        f.write("-- ==========================================================================\n")
        f.write(f"-- MEED PROJECTS DATA EXPORT SCRIPT: {month_pattern}\n")
        f.write(f"-- Generated At: {datetime.datetime.now().strftime('%Y-%m-%d %H:%M:%S')}\n")
        f.write(f"-- Total Projects: {len(project_rows)}\n")
        f.write(f"-- Total Milestones: {len(milestones)}\n")
        f.write(f"-- Total Stakeholders: {len(stakeholders)}\n")
        f.write(f"-- Total Potential Bidders: {len(bidders)}\n")
        f.write(f"-- Total Capacities: {len(capacities)}\n")
        f.write(f"-- Total Related Packages: {len(packages)}\n")
        f.write("-- ==========================================================================\n\n")

        f.write("SET NOCOUNT ON;\n")
        f.write("SET XACT_ABORT ON;\n\n")

        f.write("-- 1. ENSURE TABLES EXIST ON DESTINATION SERVER\n")
        f.write("""
IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_Projects')
BEGIN
    CREATE TABLE Meed_Projects (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        MeedProjectId BIGINT NOT NULL UNIQUE,
        ProjectName NVARCHAR(500) NOT NULL,
        MeedUrl NVARCHAR(1000) NULL,
        Country NVARCHAR(100) NULL,
        CityTown NVARCHAR(100) NULL,
        LocationData NVARCHAR(500) NULL,
        Industry NVARCHAR(100) NULL,
        Sector NVARCHAR(100) NULL,
        SubSector NVARCHAR(100) NULL,
        ProfileType NVARCHAR(100) NULL,
        ContractType NVARCHAR(100) NULL,
        FacilityType NVARCHAR(100) NULL,
        TerrainType NVARCHAR(100) NULL,
        Stage NVARCHAR(100) NULL,
        Status NVARCHAR(100) NULL,
        ProgressPercent DECIMAL(5,2) DEFAULT 0,
        EstimatedBudgetValue DECIMAL(18,2) NULL,
        ProjectValue DECIMAL(18,2) NULL,
        NetValue DECIMAL(18,2) NULL,
        CashSpent DECIMAL(18,2) NULL,
        Description NVARCHAR(MAX) NULL,
        ScopeOfWork NVARCHAR(MAX) NULL,
        ScrapeStatus NVARCHAR(50) NOT NULL DEFAULT 'Started',
        ErrorMessage NVARCHAR(MAX) NULL,
        RetryCount INT NOT NULL DEFAULT 0,
        PageNumberDiscovered INT NULL,
        LastUpdatedOn NVARCHAR(50) NULL,
        FirstDiscoveredAt DATETIME NOT NULL DEFAULT GETUTCDATE(),
        LastScrapedAt DATETIME NULL,
        PartitionDiscovered NVARCHAR(100) NULL
    );
    CREATE INDEX IX_Meed_Projects_Status ON Meed_Projects (ScrapeStatus);
    CREATE INDEX IX_Meed_Projects_MeedId ON Meed_Projects (MeedProjectId);
END;

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_ProjectMilestones')
BEGIN
    CREATE TABLE Meed_ProjectMilestones (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        ProjectId INT NOT NULL FOREIGN KEY REFERENCES Meed_Projects(Id) ON DELETE CASCADE,
        MilestoneName NVARCHAR(MAX) NOT NULL,
        MilestoneDate NVARCHAR(MAX) NULL,
        Stage NVARCHAR(MAX) NULL,
        CreatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
    );
END;

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_Stakeholders')
BEGIN
    CREATE TABLE Meed_Stakeholders (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        ProjectId INT NOT NULL FOREIGN KEY REFERENCES Meed_Projects(Id) ON DELETE CASCADE,
        RoleCategory NVARCHAR(MAX) NOT NULL,
        CompanyName NVARCHAR(MAX) NOT NULL,
        ContactPerson NVARCHAR(MAX) NULL,
        Designation NVARCHAR(MAX) NULL,
        Phone NVARCHAR(MAX) NULL,
        Email NVARCHAR(MAX) NULL,
        Website NVARCHAR(MAX) NULL,
        Location NVARCHAR(MAX) NULL,
        CreatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
    );
END;

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_PotentialBidders')
BEGIN
    CREATE TABLE Meed_PotentialBidders (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        ProjectId INT NOT NULL FOREIGN KEY REFERENCES Meed_Projects(Id) ON DELETE CASCADE,
        BidderType NVARCHAR(MAX) NOT NULL,
        CompanyName NVARCHAR(MAX) NOT NULL,
        Phone NVARCHAR(MAX) NULL,
        Country NVARCHAR(MAX) NULL,
        BidStatus NVARCHAR(MAX) NULL,
        CreatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
    );
END;

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_Capacities')
BEGIN
    CREATE TABLE Meed_Capacities (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        ProjectId INT NOT NULL FOREIGN KEY REFERENCES Meed_Projects(Id) ON DELETE CASCADE,
        MetricType NVARCHAR(MAX) NOT NULL,
        CapacityValue NVARCHAR(MAX) NOT NULL,
        Details NVARCHAR(MAX) NULL,
        CreatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
    );
END;

IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Meed_RelatedPackages')
BEGIN
    CREATE TABLE Meed_RelatedPackages (
        Id INT IDENTITY(1,1) PRIMARY KEY,
        ProjectId INT NOT NULL FOREIGN KEY REFERENCES Meed_Projects(Id) ON DELETE CASCADE,
        PackageName NVARCHAR(MAX) NOT NULL,
        Stage NVARCHAR(MAX) NULL,
        PackageValue DECIMAL(18,2) NULL,
        MainContractor NVARCHAR(MAX) NULL,
        CreatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
    );
END;
GO

PRINT 'Schema verified. Beginning data insert...';
GO
""")

        # To ensure foreign key integrity and prevent identity collisions,
        # we insert projects using an upsert pattern, and link children via MeedProjectId.
        # Group child records by MeedProjectId
        milestones_by_meed_id = {}
        for m in milestones:
            mid = id_to_meed_id.get(m.ProjectId)
            if mid:
                milestones_by_meed_id.setdefault(mid, []).append(m)

        stakeholders_by_meed_id = {}
        for s in stakeholders:
            mid = id_to_meed_id.get(s.ProjectId)
            if mid:
                stakeholders_by_meed_id.setdefault(mid, []).append(s)

        bidders_by_meed_id = {}
        for b in bidders:
            mid = id_to_meed_id.get(b.ProjectId)
            if mid:
                bidders_by_meed_id.setdefault(mid, []).append(b)

        capacities_by_meed_id = {}
        for c in capacities:
            mid = id_to_meed_id.get(c.ProjectId)
            if mid:
                capacities_by_meed_id.setdefault(mid, []).append(c)

        packages_by_meed_id = {}
        for p in packages:
            mid = id_to_meed_id.get(p.ProjectId)
            if mid:
                packages_by_meed_id.setdefault(mid, []).append(p)

        # Write data in batches of 50 projects
        cols_to_insert = [c for c in project_cols if c != 'Id']
        cols_str = ", ".join(cols_to_insert)

        batch_size = 50
        for i in range(0, len(project_rows), batch_size):
            batch = project_rows[i:i + batch_size]
            f.write(f"\n-- --------------------------------------------------------------------------\n")
            f.write(f"-- BATCH {i // batch_size + 1}: Projects {i + 1} to {min(i + batch_size, len(project_rows))}\n")
            f.write(f"-- --------------------------------------------------------------------------\n")
            f.write("BEGIN TRANSACTION;\n\n")

            for proj in batch:
                m_id = proj.MeedProjectId
                val_dict = {c: getattr(proj, c) for c in cols_to_insert}
                vals_str = ", ".join(sql_escape(val_dict[c]) for c in cols_to_insert)

                # Upsert project
                update_set = ", ".join(f"[{c}] = {sql_escape(val_dict[c])}" for c in cols_to_insert if c != 'MeedProjectId')

                f.write(f"-- Project MeedId: {m_id} ('{proj.ProjectName[:40]}...')\n")
                f.write(f"IF NOT EXISTS (SELECT 1 FROM Meed_Projects WHERE MeedProjectId = {m_id})\n")
                f.write(f"BEGIN\n")
                f.write(f"    INSERT INTO Meed_Projects ({cols_str})\n")
                f.write(f"    VALUES ({vals_str});\n")
                f.write(f"END\n")
                f.write(f"ELSE\n")
                f.write(f"BEGIN\n")
                f.write(f"    UPDATE Meed_Projects SET {update_set} WHERE MeedProjectId = {m_id};\n")
                f.write(f"END\n\n")

                # Handle child tables
                # To prevent duplicates if re-run, delete existing child rows for this project before re-inserting
                has_children = (
                    m_id in milestones_by_meed_id or 
                    m_id in stakeholders_by_meed_id or 
                    m_id in bidders_by_meed_id or 
                    m_id in capacities_by_meed_id or 
                    m_id in packages_by_meed_id
                )

                if has_children:
                    f.write(f"DECLARE @P_{m_id} INT = (SELECT Id FROM Meed_Projects WHERE MeedProjectId = {m_id});\n")
                    f.write(f"DELETE FROM Meed_ProjectMilestones WHERE ProjectId = @P_{m_id};\n")
                    f.write(f"DELETE FROM Meed_Stakeholders WHERE ProjectId = @P_{m_id};\n")
                    f.write(f"DELETE FROM Meed_PotentialBidders WHERE ProjectId = @P_{m_id};\n")
                    f.write(f"DELETE FROM Meed_Capacities WHERE ProjectId = @P_{m_id};\n")
                    f.write(f"DELETE FROM Meed_RelatedPackages WHERE ProjectId = @P_{m_id};\n\n")

                # Milestones
                if m_id in milestones_by_meed_id:
                    m_list = milestones_by_meed_id[m_id]
                    f.write(f"INSERT INTO Meed_ProjectMilestones (ProjectId, MilestoneName, MilestoneDate, Stage, CreatedAt) VALUES\n")
                    m_lines = []
                    for row in m_list:
                        m_lines.append(f"(@P_{m_id}, {sql_escape(row.MilestoneName)}, {sql_escape(row.MilestoneDate)}, {sql_escape(row.Stage)}, {sql_escape(row.CreatedAt)})")
                    f.write(",\n".join(m_lines) + ";\n\n")

                # Stakeholders
                if m_id in stakeholders_by_meed_id:
                    s_list = stakeholders_by_meed_id[m_id]
                    f.write(f"INSERT INTO Meed_Stakeholders (ProjectId, RoleCategory, CompanyName, ContactPerson, Designation, Phone, Email, Website, Location, CreatedAt) VALUES\n")
                    s_lines = []
                    for row in s_list:
                        s_lines.append(f"(@P_{m_id}, {sql_escape(row.RoleCategory)}, {sql_escape(row.CompanyName)}, {sql_escape(row.ContactPerson)}, {sql_escape(row.Designation)}, {sql_escape(row.Phone)}, {sql_escape(row.Email)}, {sql_escape(row.Website)}, {sql_escape(row.Location)}, {sql_escape(row.CreatedAt)})")
                    f.write(",\n".join(s_lines) + ";\n\n")

                # Potential Bidders
                if m_id in bidders_by_meed_id:
                    b_list = bidders_by_meed_id[m_id]
                    f.write(f"INSERT INTO Meed_PotentialBidders (ProjectId, BidderType, CompanyName, Phone, Country, BidStatus, CreatedAt) VALUES\n")
                    b_lines = []
                    for row in b_list:
                        b_lines.append(f"(@P_{m_id}, {sql_escape(row.BidderType)}, {sql_escape(row.CompanyName)}, {sql_escape(row.Phone)}, {sql_escape(row.Country)}, {sql_escape(row.BidStatus)}, {sql_escape(row.CreatedAt)})")
                    f.write(",\n".join(b_lines) + ";\n\n")

                # Capacities
                if m_id in capacities_by_meed_id:
                    c_list = capacities_by_meed_id[m_id]
                    f.write(f"INSERT INTO Meed_Capacities (ProjectId, MetricType, CapacityValue, Details, CreatedAt) VALUES\n")
                    c_lines = []
                    for row in c_list:
                        c_lines.append(f"(@P_{m_id}, {sql_escape(row.MetricType)}, {sql_escape(row.CapacityValue)}, {sql_escape(row.Details)}, {sql_escape(row.CreatedAt)})")
                    f.write(",\n".join(c_lines) + ";\n\n")

                # Packages
                if m_id in packages_by_meed_id:
                    p_list = packages_by_meed_id[m_id]
                    f.write(f"INSERT INTO Meed_RelatedPackages (ProjectId, PackageName, Stage, PackageValue, MainContractor, CreatedAt) VALUES\n")
                    p_lines = []
                    for row in p_list:
                        p_lines.append(f"(@P_{m_id}, {sql_escape(row.PackageName)}, {sql_escape(row.Stage)}, {sql_escape(row.PackageValue)}, {sql_escape(row.MainContractor)}, {sql_escape(row.CreatedAt)})")
                    f.write(",\n".join(p_lines) + ";\n\n")

            f.write("COMMIT TRANSACTION;\n")
            f.write(f"PRINT 'Completed batch {i // batch_size + 1}: Projects {min(i + batch_size, len(project_rows))} / {len(project_rows)}';\n")
            f.write("GO\n\n")

        f.write("PRINT '=======================================================';\n")
        f.write("PRINT 'ALL SEPTEMBER 2026 PROJECTS & DATA IMPORTED SUCCESSFULLY';\n")
        f.write("PRINT '=======================================================';\n")
        f.write("GO\n")

    print(f"Export script successfully written to {output_filename}")
    size_mb = os.path.getsize(output_filename) / (1024 * 1024)
    print(f"File size: {size_mb:.2f} MB")

if __name__ == "__main__":
    pattern = sys.argv[1] if len(sys.argv) > 1 else "09/2026"
    outfile = sys.argv[2] if len(sys.argv) > 2 else "September_2026_MeedData_Export.sql"
    generate_export_script(pattern, outfile)
