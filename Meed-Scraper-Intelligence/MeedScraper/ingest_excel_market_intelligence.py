import os
import re
import sys
import datetime
import openpyxl
import pyodbc

EXCEL_PATH = r"C:\Users\GCKL0294\Desktop\Customer & Projects 25-26 Data_Updated.xlsx"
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

def normalize_country(c: str) -> str:
    if not c:
        return "UNKNOWN"
    cu = str(c).upper().strip()
    if "KSA" in cu or "SAUDI" in cu or cu == "SA":
        return "KSA"
    if "UAE" in cu or "EMIRATES" in cu or cu == "AE" or "DUBAI" in cu or "ABU DHABI" in cu:
        return "UAE"
    if "EGY" in cu or "EGYPT" in cu or cu == "EG":
        return "EGY"
    return cu

def parse_date(v):
    if isinstance(v, (datetime.datetime, datetime.date)):
        return v
    if isinstance(v, str) and v.strip():
        for fmt in ("%Y-%m-%d", "%d/%m/%Y", "%m/%d/%Y", "%Y/%m/%d"):
            try:
                return datetime.datetime.strptime(v.strip(), fmt)
            except Exception:
                pass
    return None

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

def main():
    if not os.path.exists(EXCEL_PATH):
        print(f"ERROR: File not found at {EXCEL_PATH}")
        sys.exit(1)

    print(f"Loading Excel file: {EXCEL_PATH} ...")
    wb = openpyxl.load_workbook(EXCEL_PATH, data_only=True, read_only=True)

    customers_dict = {} # CustomerCode -> (CustomerCode, CustomerName, CleanCustomerName, Country)
    projects_list = []  # list of tuples

    sheet_names = ["Sheet2", "Sheet1"] if "Sheet2" in wb.sheetnames else wb.sheetnames

    total_rows_read = 0
    for sheet_name in sheet_names:
        if sheet_name not in wb.sheetnames:
            continue
        ws = wb[sheet_name]
        rows = list(ws.iter_rows(values_only=True))
        if not rows:
            continue
        header = [str(h).strip() if h is not None else "" for h in rows[0]]
        
        col_map = {name.lower(): idx for idx, name in enumerate(header)}
        
        def get_val(r, col_names, default=None):
            for cn in col_names:
                idx = col_map.get(cn.lower())
                if idx is not None and idx < len(r) and r[idx] is not None:
                    return r[idx]
            return default

        for r in rows[1:]:
            cust_code = str(get_val(r, ["Customer Code", "Cus_code", "customer_code", "Clean Customer Code"], "")).strip()
            cust_name = str(get_val(r, ["Customer Name"], "")).strip()
            proj_code = str(get_val(r, ["Project Code", "Pro_code", "project_code"], "")).strip()
            proj_name = str(get_val(r, ["Project Name"], "")).strip()
            country_raw = get_val(r, ["Country"], "")
            country = normalize_country(country_raw)

            if not cust_code and not cust_name:
                continue
            if not cust_code:
                cust_code = f"AUTO_{clean_company_name(cust_name)[:20]}"

            clean_cust = clean_company_name(cust_name)
            if cust_code not in customers_dict:
                customers_dict[cust_code] = (cust_code[:50], cust_name[:255], clean_cust[:255], country[:10])

            if proj_code or proj_name:
                if not proj_code:
                    proj_code = f"AUTO_P_{cust_code}_{len(projects_list)}"
                clean_proj = clean_project_name(proj_name)
                loc = str(get_val(r, ["Project Location"], "") or "").strip()
                main_loc = str(get_val(r, ["Main Supply Location"], "") or "").strip()
                qty = parse_decimal(get_val(r, ["Total Project Qty", "supplied_qty"]))
                s_date = parse_date(get_val(r, ["Start Date", "last_supplied_date"]))
                dur = str(get_val(r, ["Duration"], "") or "").strip()
                client_n = str(get_val(r, ["Client Name"], "") or "").strip()
                consultant_n = str(get_val(r, ["Consultant Name"], "") or "").strip()
                sales_p = str(get_val(r, ["Sales Person"], "") or "").strip()
                enquiry_t = str(get_val(r, ["Enquiry Type"], "") or "").strip()
                pay_t = str(get_val(r, ["Pay Term"], "") or "").strip()
                poss = str(get_val(r, ["Possibility To Success"], "") or "").strip()
                bdm = str(get_val(r, ["BDM Name"], "") or "").strip()

                projects_list.append((
                    proj_code[:100],
                    cust_code[:50],
                    proj_name[:500],
                    clean_proj[:500],
                    country[:10],
                    loc[:255] if loc else None,
                    main_loc[:255] if main_loc else None,
                    qty,
                    s_date,
                    dur[:255] if dur else None,
                    client_n[:255] if client_n else None,
                    consultant_n[:255] if consultant_n else None,
                    sales_p[:255] if sales_p else None,
                    enquiry_t[:255] if enquiry_t else None,
                    pay_t[:100] if pay_t else None,
                    poss[:100] if poss else None,
                    bdm[:255] if bdm else None
                ))
            total_rows_read += 1

    print(f"Extracted {len(customers_dict)} unique customers and {len(projects_list)} project rows from {total_rows_read} Excel rows.")

    print("Connecting to SQL Server 192.168.42.227...")
    conn = pyodbc.connect(CONN_STR)
    cursor = conn.cursor()
    cursor.fast_executemany = True

    print("Clearing prior internal market intelligence records...")
    cursor.execute("TRUNCATE TABLE Market_Internal_Projects;")
    cursor.execute("DELETE FROM Market_Internal_Customers;")
    conn.commit()

    print(f"Inserting {len(customers_dict)} customers...")
    cust_insert_sql = """
        INSERT INTO Market_Internal_Customers (CustomerCode, CustomerName, CleanCustomerName, Country)
        VALUES (?, ?, ?, ?)
    """
    cursor.executemany(cust_insert_sql, list(customers_dict.values()))
    conn.commit()
    print("✅ Customers inserted.")

    print(f"Inserting {len(projects_list)} projects...")
    proj_insert_sql = """
        INSERT INTO Market_Internal_Projects (
            ProjectCode, CustomerCode, ProjectName, CleanProjectName, Country,
            ProjectLocation, MainSupplyLocation, TotalProjectQty, StartDate,
            Duration, ClientName, ConsultantName, SalesPerson, EnquiryType,
            PayTerm, PossibilityToSuccess, BDMName
        )
        VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
    """
    batch_size = 5000
    for i in range(0, len(projects_list), batch_size):
        batch = projects_list[i:i + batch_size]
        cursor.executemany(proj_insert_sql, batch)
        conn.commit()
        print(f"  Inserted batch {i // batch_size + 1} ({len(batch)} rows)...")

    print("✅ All projects inserted successfully!")

    cursor.execute("SELECT Country, COUNT(*) FROM Market_Internal_Customers GROUP BY Country")
    print("\nCustomer Counts by Country:")
    for row in cursor.fetchall():
        print(f"  {row[0]}: {row[1]:,}")

    cursor.execute("SELECT Country, COUNT(*) FROM Market_Internal_Projects GROUP BY Country")
    print("\nProject Counts by Country:")
    for row in cursor.fetchall():
        print(f"  {row[0]}: {row[1]:,}")

    conn.close()
    print("\n🎉 Market Intelligence Ingestion Complete!")

if __name__ == "__main__":
    main()
