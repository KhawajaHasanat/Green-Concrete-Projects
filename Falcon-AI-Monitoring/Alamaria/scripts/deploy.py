"""
Single-Command Automated Deployment Engine
==========================================
Verifies Test-Dev with automated test suite, takes an instant safety backup,
and promotes tested modules to production.
"""

import os
import sys
import shutil
import zipfile
import subprocess
from datetime import datetime
from pathlib import Path

PROJECT_ROOT = Path(__file__).resolve().parent.parent
TEST_DEV_ROOT = PROJECT_ROOT / "Test-Dev"
BACKUPS_DIR = PROJECT_ROOT / "archive" / "backups"

def run_pre_deploy_tests() -> bool:
    print("[1/4] Running automated test suite in Test-Dev...")
    test_script = TEST_DEV_ROOT / "tests" / "run_tests.py"
    res = subprocess.run([sys.executable, str(test_script)], cwd=str(PROJECT_ROOT))
    return res.returncode == 0

def create_safety_backup() -> Path:
    print("[2/4] Creating pre-deployment safety backup...")
    BACKUPS_DIR.mkdir(parents=True, exist_ok=True)
    ts = datetime.now().strftime("%Y%m%d_%H%M%S")
    zip_path = BACKUPS_DIR / f"Falcon_PreDeploy_{ts}.zip"

    exclude = {'__pycache__', '.git', 'test_output', 'archive', 'recordings', 'detections', 'logs', 'Test-Dev'}
    with zipfile.ZipFile(zip_path, 'w', zipfile.ZIP_DEFLATED) as z:
        for root, dirs, files in os.walk(PROJECT_ROOT):
            dirs[:] = [d for d in dirs if d not in exclude and not d.startswith('.')]
            for f in files:
                if f.endswith(('.log', '.pyc', '.tmp')):
                    continue
                fp = Path(root) / f
                rel = fp.relative_to(PROJECT_ROOT)
                z.write(fp, rel)

    print(f"      Backup successfully created: {zip_path.name}")
    return zip_path

def promote_changes():
    print("[3/4] Promoting tested modules to production...")
    # 1. Promote modules
    src_modules = TEST_DEV_ROOT / "modules"
    dst_modules = PROJECT_ROOT / "modules"
    for item in src_modules.glob("*.py"):
        shutil.copy2(item, dst_modules / item.name)

    # 2. Promote config (preserve existing values if needed, or update schema)
    src_config = TEST_DEV_ROOT / "config"
    dst_config = PROJECT_ROOT / "config"
    for item in src_config.glob("*.py"):
        shutil.copy2(item, dst_config / item.name)
    for item in src_config.glob("*.json"):
        shutil.copy2(item, dst_config / item.name)

    # 3. Promote entry points
    shutil.copy2(TEST_DEV_ROOT / "main.py", PROJECT_ROOT / "main.py")
    shutil.copy2(TEST_DEV_ROOT / "test_dual_models.py", PROJECT_ROOT / "test_dual_models.py")

def verify_production():
    print("[4/4] Verifying production health...")
    res = subprocess.run(
        [sys.executable, "-c", "import main; print('Production verified!')"],
        cwd=str(PROJECT_ROOT),
        capture_output=True,
        text=True
    )
    if res.returncode == 0:
        print("      Production verified successfully!")
        return True
    else:
        print(f"      Verification warning: {res.stderr}")
        return False

def deploy():
    print("=" * 68)
    print("           FALCON AI MONITORING - 1-COMMAND DEPLOYMENT")
    print("=" * 68)

    # Step 1: Run Tests
    if not run_pre_deploy_tests():
        print("\n[DEPLOY CANCELLED] Automated tests failed! Fix issues in Test-Dev first.")
        return 1

    # Step 2: Safety Backup
    backup_path = create_safety_backup()

    # Step 3: Promote Changes
    promote_changes()

    # Step 4: Verification
    if verify_production():
        print("=" * 68)
        print(" DEPLOYMENT COMPLETE! All features promoted to production safely.")
        print(" Safety Rollback point available via: project.bat rollback")
        print("=" * 68 + "\n")
        return 0
    else:
        print("\n[WARNING] Issues detected after deployment. Consider running rollback.")
        return 1

if __name__ == "__main__":
    sys.exit(deploy())
