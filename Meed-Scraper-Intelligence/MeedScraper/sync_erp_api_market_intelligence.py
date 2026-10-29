"""
Automated ERP API Ingestion & Synchronization for Market Intelligence.
Pulls live customer and project records from Green Concrete ERP API:
https://erp.greenconcrete.sa:8010/GCCCustAPI/api/CustProject/GetALLCustomerProject

Upserts:
  1. Market_Internal_Customers (CustomerCode, CustomerName, CleanCustomerName, Country)
  2. Market_Internal_Projects (ProjectCode, CustomerCode, ProjectName, CleanProjectName, Country, ProjectLocation, TotalProjectQty, OrderQty, SuppliedQty, BalanceQty, Address)
  3. Rebuilds Market_Company_Matches against MEED Stakeholders.

Scheduled to run daily at 9:00 AM.
"""

import os
import sys
import re
import time
import datetime
import requests
import urllib3
import pyodbc

urllib3.disable_warnings()

API_URL = "https://erp.greenconcrete.sa:8010/GCCCustAPI/api/CustProject/GetALLCustomerProject"
KEY_FILE = r"d:\ERP\api_key.txt"
CONN_STR = "Driver={ODBC Driver 17 for SQL Server};Server=192.168.42.227;Database=MeedRunner;UID=sa;PWD=GCC@PP$@786;TrustServerCertificate=yes;"

def clean_company_name(name: str) -> str:
    if not name:
        return ""
    s = str(name).upper().strip()
    s = re.sub(r'[\(\)\[\],.\-\/\'\"’`\\]', ' ', s)
    s = re.sub(r'\b(LTD|LLC|LIMITED|COMPANY|CO|CORPORATION|CORP|EST|ESTABLISHMENT|GROUP|HOLDING|BRANCH|FOR|TRADING|CONTRACTING|GENERAL|GEN|SERVICES|SERVICE|SAUDI|SAUDIA|ARABIA|EGYPT|EMIRATES|INTERNATIONAL|INTL|WLL|FZE|PJSC|JSC)\b', ' ', s)
    s = re.sub(r'\s+', ' ', s).strip()
    return s

def clean_project_name(name: str) -> str:
    if not name:
        return ""
    s = str(name).upper().strip()
    s = re.sub(r'[\(\)\[\],.\-\/\'\"’`\\]', ' ', s)
    s = re.sub(r'\s+', ' ', s).strip()
    return s

def parse_decimal(v):
    if v is None:
        return None
    try:
        if isinstance(v, (int, float)):
            return float(v)
        s = str(v).replace(",", "").strip()
        return float(s) if s else None
    except Exception:
        return None

def get_api_key():
    if not os.path.exists(KEY_FILE):
        print(f"❌ Error: Key file not found at {KEY_FILE}")
        return None
    with open(KEY_FILE, "r", encoding="utf-8") as f:
        lines = [l.strip() for l in f if l.strip() and not l.strip().startswith("#")]
        if not lines:
            return None
        return lines[0]

def ensure_columns(cursor):
    """Ensure optional columns exist in Market_Internal_Projects."""
    columns_to_add = [
        ("OrderQty", "DECIMAL(18,2) NULL"),
        ("SuppliedQty", "DECIMAL(18,2) NULL"),
        ("BalanceQty", "DECIMAL(18,2) NULL"),
        ("Address", "NVARCHAR(500) NULL"),
        ("UpdatedAt", "DATETIME NULL")
    ]
    for col_name, col_def in columns_to_add:
        cursor.execute(f"""
            IF NOT EXISTS (
                SELECT 1 FROM sys.columns 
                WHERE object_id = OBJECT_ID('Market_Internal_Projects') AND name = '{col_name}'
            )
            BEGIN
                ALTER TABLE Market_Internal_Projects ADD {col_name} {col_def};
            END
        """)

def sync_erp():
    t_start = time.time()
    now_str = datetime.datetime.now().strftime("%Y-%m-%d %H:%M:%S")
    print(f"==================================================")
    print(f"🚀 GREEN CONCRETE ERP API SYNC STARTED [{now_str}]")
    print(f"==================================================")

    # 1. Read API Key
    api_key = get_api_key()
    if not api_key:
        print("❌ Cannot proceed without valid API key.")
        return False

    # 2. Fetch from ERP API
    print(f"📡 Fetching live data from {API_URL} ...")
    headers = {
        "X-Api-Key": api_key,
        "Accept": "application/json"
    }
    try:
        resp = requests.get(API_URL, headers=headers, verify=False, timeout=90)
    except Exception as e:
        print(f"❌ Network/Request failure: {e}")
        return False

    if resp.status_code != 200:
        print(f"❌ API returned HTTP {resp.status_code}: {resp.text[:200]}")
        return False

    data = resp.json()
    if not isinstance(data, list):
        print("❌ Unexpected API response format: expected list of project records.")
        return False

    total_api_rows = len(data)
    print(f"✅ Received {total_api_rows:,} project records from ERP API.")

    # 3. Connect to Database
    print(f"🔌 Connecting to SQL Server: 192.168.42.227 [MeedRunner] ...")
    conn = pyodbc.connect(CONN_STR)
    cursor = conn.cursor()

    ensure_columns(cursor)
    conn.commit()

    # 4. Process Customers
    print(f"\n--- 1. Reconciling Customers (KSA) ---")
    cursor.execute("SELECT CustomerCode, CustomerName FROM Market_Internal_Customers WHERE Country = 'KSA'")
    existing_custs = {row[0]: row[1] for row in cursor.fetchall()}
    print(f"Existing DB KSA Customers: {len(existing_custs):,}")

    new_cust_rows = []
    update_cust_rows = []
    seen_cust_codes = set()

    for item in data:
        c_code = str(item.get("customer_code") or "").strip()
        c_name = str(item.get("customer_name") or "").strip()
        if not c_code:
            continue
        if c_code in seen_cust_codes:
            continue
        seen_cust_codes.add(c_code)

        clean_name = clean_company_name(c_name)

        if c_code not in existing_custs:
            new_cust_rows.append((c_code[:50], c_name[:255], clean_name[:255], "KSA"))
        else:
            if c_name and c_name != existing_custs[c_code]:
                update_cust_rows.append((c_name[:255], clean_name[:255], c_code[:50]))

    if new_cust_rows:
        print(f"  Inserting {len(new_cust_rows):,} brand new customers...")
        insert_cust_sql = """
            INSERT INTO Market_Internal_Customers (CustomerCode, CustomerName, CleanCustomerName, Country, CreatedAt)
            VALUES (?, ?, ?, ?, GETUTCDATE())
        """
        cursor.fast_executemany = True
        cursor.executemany(insert_cust_sql, new_cust_rows)
        conn.commit()

    if update_cust_rows:
        print(f"  Updating {len(update_cust_rows):,} existing customers with refreshed names...")
        update_cust_sql = """
            UPDATE Market_Internal_Customers
            SET CustomerName = ?, CleanCustomerName = ?, UpdatedAt = GETUTCDATE()
            WHERE CustomerCode = ? AND Country = 'KSA'
        """
        cursor.fast_executemany = True
        cursor.executemany(update_cust_sql, update_cust_rows)
        conn.commit()

    print(f"✅ Customers up to date. (Added: {len(new_cust_rows):,}, Updated: {len(update_cust_rows):,}, Total Unique in API: {len(seen_cust_codes):,})")

    # 5. Process Projects
    print(f"\n--- 2. Reconciling Projects (KSA) ---")
    cursor.execute("SELECT ProjectCode, CustomerCode, ProjectName, TotalProjectQty FROM Market_Internal_Projects WHERE Country = 'KSA'")
    existing_projs = {row[0]: (row[1], row[2], row[3]) for row in cursor.fetchall() if row[0]}
    print(f"Existing DB KSA Projects: {len(existing_projs):,}")

    new_proj_rows = []
    update_proj_rows = []
    seen_proj_codes = set()

    for item in data:
        p_code = str(item.get("project_code") or "").strip()
        c_code = str(item.get("customer_code") or "").strip()
        p_desc = str(item.get("project_desc") or "").strip()
        p_loc = str(item.get("project_location") or "").strip()
        addr = str(item.get("address") or "").strip()
        p_qty = parse_decimal(item.get("project_qty"))
        ord_qty = parse_decimal(item.get("orderQty"))
        sup_qty = parse_decimal(item.get("suppliedQty"))
        bal_qty = parse_decimal(item.get("balanceQty"))

        if not p_code:
            continue
        if p_code in seen_proj_codes:
            continue
        seen_proj_codes.add(p_code)

        clean_p_name = clean_project_name(p_desc)

        if p_code not in existing_projs:
            new_proj_rows.append((
                p_code[:100],
                c_code[:50],
                p_desc[:500],
                clean_p_name[:500],
                "KSA",
                p_loc[:255] if p_loc else None,
                p_qty,
                ord_qty,
                sup_qty,
                bal_qty,
                addr[:500] if addr else None
            ))
        else:
            update_proj_rows.append((
                p_desc[:500],
                clean_p_name[:500],
                c_code[:50],
                p_loc[:255] if p_loc else None,
                p_qty,
                ord_qty,
                sup_qty,
                bal_qty,
                addr[:500] if addr else None,
                p_code[:100]
            ))

    if new_proj_rows:
        print(f"  Inserting {len(new_proj_rows):,} brand new projects...")
        insert_proj_sql = """
            INSERT INTO Market_Internal_Projects (
                ProjectCode, CustomerCode, ProjectName, CleanProjectName, Country,
                ProjectLocation, TotalProjectQty, OrderQty, SuppliedQty, BalanceQty, Address, CreatedAt
            )
            VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, GETUTCDATE())
        """
        cursor.fast_executemany = True
        batch_size = 2000
        for i in range(0, len(new_proj_rows), batch_size):
            cursor.executemany(insert_proj_sql, new_proj_rows[i:i + batch_size])
            conn.commit()

    if update_proj_rows:
        print(f"  Updating {len(update_proj_rows):,} existing projects with refreshed quantities and names...")
        update_proj_sql = """
            UPDATE Market_Internal_Projects
            SET ProjectName = ?,
                CleanProjectName = ?,
                CustomerCode = ?,
                ProjectLocation = COALESCE(?, ProjectLocation),
                TotalProjectQty = COALESCE(?, TotalProjectQty),
                OrderQty = ?,
                SuppliedQty = ?,
                BalanceQty = ?,
                Address = COALESCE(?, Address),
                UpdatedAt = GETUTCDATE()
            WHERE ProjectCode = ? AND Country = 'KSA'
        """
        cursor.fast_executemany = True
        batch_size = 2000
        for i in range(0, len(update_proj_rows), batch_size):
            cursor.executemany(update_proj_sql, update_proj_rows[i:i + batch_size])
            conn.commit()

    print(f"✅ Projects up to date. (Added: {len(new_proj_rows):,}, Updated: {len(update_proj_rows):,}, Total Unique in API: {len(seen_proj_codes):,})")

    # 6. Rebuild Market_Company_Matches against MEED Stakeholders
    print(f"\n--- 3. Rebuilding Market Intelligence MEED Matches ---")
    try:
        from build_market_matches import main as rebuild_matches
        rebuild_matches()
    except Exception as e:
        # Fallback inline match rebuild if import path differs
        print(f"⚠️ Notice: Executing inline company match rebuild: {e}")
        rebuild_matches_inline(cursor, conn)

    conn.close()

    elapsed = time.time() - t_start
    print(f"\n🎉 ERP SYNC COMPLETE in {elapsed:.1f}s at {datetime.datetime.now().strftime('%Y-%m-%d %H:%M:%S')}")
    print(f"==================================================")
    return True

def rebuild_matches_inline(cursor, conn):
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
    meed_by_country = {"KSA": {}, "UAE": {}, "EGY": {}}
    for m_orig, m_country in meed_records:
        if m_country in meed_by_country:
            m_clean = clean_company_name(m_orig)
            if len(m_clean) >= 3:
                meed_by_country[m_country][m_clean] = m_orig

    cursor.execute("SELECT CustomerCode, CustomerName, CleanCustomerName, Country FROM Market_Internal_Customers")
    internal_custs = cursor.fetchall()

    matches = []
    seen_pairs = set()

    for c_code, c_name, c_clean, country in internal_custs:
        if country not in meed_by_country:
            continue
        country_meed = meed_by_country[country]

        if c_clean in country_meed:
            m_orig = country_meed[c_clean]
            pair_key = (c_code, m_orig)
            if pair_key not in seen_pairs:
                seen_pairs.add(pair_key)
                matches.append((c_code, c_name, m_orig, country, "EXACT_NORMALIZED"))
                continue

        if len(c_clean) >= 7:
            for m_clean, m_orig in country_meed.items():
                if len(m_clean) >= 7:
                    if f" {c_clean} " in f" {m_clean} " or f" {m_clean} " in f" {c_clean} ":
                        pair_key = (c_code, m_orig)
                        if pair_key not in seen_pairs:
                            seen_pairs.add(pair_key)
                            matches.append((c_code, c_name, m_orig, country, "WORD_CONTAINMENT"))
                            break

    cursor.execute("TRUNCATE TABLE Market_Company_Matches")
    conn.commit()

    insert_sql = """
        INSERT INTO Market_Company_Matches (CustomerCode, CustomerName, MeedCompanyName, Country, MatchType)
        VALUES (?, ?, ?, ?, ?)
    """
    cursor.fast_executemany = True
    cursor.executemany(insert_sql, matches)
    conn.commit()
    print(f"✅ Market_Company_Matches rebuilt with {len(matches):,} matches.")

if __name__ == "__main__":
    sync_erp()
