import pyodbc
import re
import time

CONN_STR = "Driver={ODBC Driver 17 for SQL Server};Server=192.168.42.227;Database=MeedRunner;UID=sa;PWD=GCC@PP$@786;TrustServerCertificate=yes;"

def clean_comp(n: str) -> str:
    if not n:
        return ""
    s = str(n).upper().strip()
    s = re.sub(r'[\(\)\[\],.\-\/\'\"’`\\]', ' ', s)
    s = re.sub(r'\b(LTD|LLC|LIMITED|COMPANY|CO|CORPORATION|CORP|EST|ESTABLISHMENT|GROUP|HOLDING|BRANCH|FOR|TRADING|CONTRACTING|GENERAL|GEN|SERVICES|SERVICE|SAUDI|SAUDIA|ARABIA|EGYPT|EMIRATES|INTERNATIONAL|INTL|WLL|FZE|PJSC|JSC)\b', ' ', s)
    s = re.sub(r'\s+', ' ', s).strip()
    return s

def main():
    t0 = time.time()
    conn = pyodbc.connect(CONN_STR)
    cursor = conn.cursor()

    # 1. Ensure Market_Company_Matches table exists
    cursor.execute("""
    IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'Market_Company_Matches')
    BEGIN
        CREATE TABLE Market_Company_Matches (
            Id INT IDENTITY(1,1) PRIMARY KEY,
            CustomerCode VARCHAR(50) NOT NULL,
            CustomerName NVARCHAR(255) NOT NULL,
            MeedCompanyName NVARCHAR(255) NOT NULL,
            Country VARCHAR(10) NOT NULL,
            MatchType VARCHAR(50) NOT NULL,
            CreatedAt DATETIME NOT NULL DEFAULT GETUTCDATE()
        );
        CREATE INDEX IX_MarketMatches_CustCode ON Market_Company_Matches(CustomerCode);
        CREATE INDEX IX_MarketMatches_MeedComp ON Market_Company_Matches(MeedCompanyName);
        CREATE INDEX IX_MarketMatches_Country ON Market_Company_Matches(Country);
    END
    """)
    conn.commit()

    # 2. Fetch internal customers
    cursor.execute("SELECT CustomerCode, CustomerName, CleanCustomerName, Country FROM Market_Internal_Customers")
    internal_custs = cursor.fetchall()
    print(f"Loaded {len(internal_custs):,} internal customer records.")

    # 3. Fetch distinct MEED stakeholders with Country
    cursor.execute("""
        SELECT DISTINCT 
            s.CompanyName,
            CASE 
                WHEN p.Country = 'Saudi Arabia' THEN 'KSA'
                WHEN p.Country = 'UAE' THEN 'UAE'
                WHEN p.Country = 'Egypt' THEN 'EGY'
                ELSE 'OTHER'
            END as Country
        FROM Meed_Stakeholders s
        INNER JOIN Meed_Projects p ON p.Id = s.ProjectId
        WHERE s.CompanyName IS NOT NULL AND LEN(s.CompanyName) > 1
    """)
    meed_records = cursor.fetchall()
    print(f"Loaded {len(meed_records):,} distinct MEED stakeholder-country pairs.")

    # Build MEED lookup by country
    meed_by_country = {"KSA": {}, "UAE": {}, "EGY": {}}
    for m_orig, m_country in meed_records:
        if m_country in meed_by_country:
            m_clean = clean_comp(m_orig)
            if len(m_clean) >= 3:
                meed_by_country[m_country][m_clean] = m_orig

    # Perform matching
    matches = [] # (CustomerCode, CustomerName, MeedCompanyName, Country, MatchType)
    seen_pairs = set()

    for c_code, c_name, c_clean, country in internal_custs:
        if country not in meed_by_country:
            continue
        country_meed = meed_by_country[country]

        # Tier 1: Exact Clean match
        if c_clean in country_meed:
            m_orig = country_meed[c_clean]
            pair_key = (c_code, m_orig)
            if pair_key not in seen_pairs:
                seen_pairs.add(pair_key)
                matches.append((c_code, c_name, m_orig, country, "EXACT_NORMALIZED"))
                continue

        # Tier 2: High-confidence token / substring match (min length 7)
        if len(c_clean) >= 7:
            for m_clean, m_orig in country_meed.items():
                if len(m_clean) >= 7:
                    # If one string completely encapsulates the other as word boundaries
                    if f" {c_clean} " in f" {m_clean} " or f" {m_clean} " in f" {c_clean} ":
                        pair_key = (c_code, m_orig)
                        if pair_key not in seen_pairs:
                            seen_pairs.add(pair_key)
                            matches.append((c_code, c_name, m_orig, country, "WORD_CONTAINMENT"))
                            break

    print(f"Found {len(matches):,} company matches in {time.time() - t0:.2f}s!")

    # Truncate and bulk insert into Market_Company_Matches
    cursor.execute("TRUNCATE TABLE Market_Company_Matches")
    conn.commit()

    insert_sql = """
        INSERT INTO Market_Company_Matches (CustomerCode, CustomerName, MeedCompanyName, Country, MatchType)
        VALUES (?, ?, ?, ?, ?)
    """
    cursor.fast_executemany = True
    cursor.executemany(insert_sql, matches)
    conn.commit()
    print("✅ Market_Company_Matches table successfully populated.")

    # Show Breakdown
    cursor.execute("""
        SELECT Country, MatchType, COUNT(*)
        FROM Market_Company_Matches
        GROUP BY Country, MatchType
        ORDER BY Country, MatchType
    """)
    print("\nMatch Summary by Country & Type:")
    for r in cursor.fetchall():
        print(f"  {r[0]} | {r[1]}: {r[2]:,}")

    conn.close()

if __name__ == "__main__":
    main()
