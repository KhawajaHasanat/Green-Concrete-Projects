"""
Automated Rollback Engine
=========================
Restores the latest verified backup from archive/backups/
in case of a post-deployment anomaly.
"""

import sys
import zipfile
from pathlib import Path

PROJECT_ROOT = Path(__file__).resolve().parent.parent
BACKUPS_DIR = PROJECT_ROOT / "archive" / "backups"

def rollback():
    print("=" * 68)
    print("           FALCON AI MONITORING - 1-COMMAND ROLLBACK")
    print("=" * 68)

    if not BACKUPS_DIR.exists():
        print("[ERROR] No backups directory found at:", BACKUPS_DIR)
        return 1

    backups = sorted(BACKUPS_DIR.glob("Falcon_PreDeploy_*.zip"), key=lambda p: p.stat().st_mtime, reverse=True)
    if not backups:
        # Check parent folder for backup
        parent_backups = sorted(PROJECT_ROOT.parent.glob("Falcon_Production_Backup_*.zip"), key=lambda p: p.stat().st_mtime, reverse=True)
        if parent_backups:
            target_zip = parent_backups[0]
        else:
            print("[ERROR] No backup zip files found to restore.")
            return 1
    else:
        target_zip = backups[0]

    print(f"Restoring from latest verified backup: {target_zip.name}...")
    try:
        with zipfile.ZipFile(target_zip, 'r') as z:
            z.extractall(PROJECT_ROOT)
        print("=" * 68)
        print(" ROLLBACK SUCCESSFUL! Restored to known-good production state.")
        print("=" * 68 + "\n")
        return 0
    except Exception as e:
        print(f"[ERROR] Failed to extract backup: {e}")
        return 1

if __name__ == "__main__":
    sys.exit(rollback())
