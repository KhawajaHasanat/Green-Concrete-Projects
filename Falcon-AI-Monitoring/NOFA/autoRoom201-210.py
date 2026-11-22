"""
Legacy entry point for Rooms 201-210.
Forwarded to autoRoom01-40.py for Block A (Rooms 01-40).
"""
import sys
import logging
import importlib

logging.basicConfig(level=logging.INFO)
logger = logging.getLogger("autoRoom201-210")
logger.info("[MIGRATION NOTICE] autoRoom201-210 has been migrated to autoRoom01-40 for Block A.")

mod = importlib.import_module("autoRoom01-40")

if __name__ == "__main__":
    sys.exit(mod.main())
