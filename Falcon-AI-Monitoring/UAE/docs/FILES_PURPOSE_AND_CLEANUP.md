# Remaining Files - Purpose & Further Cleanup Analysis

**Date:** November 27, 2025

---

## 📊 Summary

**Total Files:** 37  
**Total Size:** ~152MB  
**Can Delete:** 6 files (~15MB)  
**Should Keep:** 31 files (~137MB)

---

## 🟢 CORE SCRIPTS (KEEP ALL - 8 files)

### Purpose: Main Detection & Monitoring

| File | Size | Purpose | Can Delete |
|------|------|---------|-----------|
| `test_dual_models.py` | 75KB | **PRIMARY** - Main detection engine with interactive menu | ❌ NO |
| `autoRoom201-210.py` | 17KB | Automated monitoring for ALL 10 rooms (201-210) | ❌ NO |
| `autoRoom201-205.py` | 17KB | Automated monitoring for rooms 201-205 only | ⚠️ OPTIONAL |
| `app.py` | 16KB | Web API server for remote access | ⚠️ OPTIONAL |
| `falcon_service.py` | 13KB | Windows service wrapper for background running | ⚠️ OPTIONAL |
| `initialize_folder_structure.py` | 3KB | Auto-creates folder hierarchy on startup | ❌ NO |
| `simpleRooms201-205.py` | 25KB | Simple monitoring for rooms 201-205 | ⚠️ OPTIONAL |
| `create_backup.py` | 7KB | Backup utility script | ⚠️ OPTIONAL |

**Recommendation:** Keep all 8. They serve different purposes.

---

## 🟢 AI MODELS (KEEP ALL - 4 files, 204MB)

### Purpose: Detection Models

| File | Size | Purpose | Can Delete |
|------|------|---------|-----------|
| `yolo11l.pt` | 51MB | **MAIN** - Falcon detection model | ❌ NO |
| `best100.pt` | 5.5MB | Egg detection model | ❌ NO |
| `couple100best.pt` | 51MB | Mating behavior detection | ❌ NO |
| `Eatingbest100.pt` | 51MB | Eating behavior detection | ❌ NO |

**Recommendation:** Keep all 4. All are actively used.

---

## 🟢 CONFIGURATION FILES (KEEP ALL - 2 files)

### Purpose: Project Setup

| File | Size | Purpose | Can Delete |
|------|------|---------|-----------|
| `requirements.txt` | 1.5KB | Python dependencies list | ❌ NO |
| `setup.py` | 28KB | Project setup configuration | ❌ NO |

**Recommendation:** Keep all 2. Essential for installation.

---

## 🟢 BATCH LAUNCHERS (KEEP MOST - 13 files)

### Purpose: Windows Batch Scripts for Running Project

| File | Size | Purpose | Can Delete |
|------|------|---------|-----------|
| `autoRoom201-210_simple.bat` | 3KB | **MAIN** - Simple launcher for all 10 rooms | ❌ NO |
| `autoRoom201-210.bat` | 5KB | Full launcher with all features | ❌ NO |
| `autoRoom201-205.bat` | 4KB | Launcher for rooms 201-205 | ⚠️ OPTIONAL |
| `simpleRooms201-205.bat` | 1KB | Simple launcher for rooms 201-205 | ⚠️ OPTIONAL |
| `setup_clean_environment.bat` | 6KB | **ESSENTIAL** - Installs all dependencies | ❌ NO |
| `install_cuda_dependencies.bat` | 5KB | GPU setup script | ⚠️ OPTIONAL |
| `install_dependencies.bat` | 1KB | Basic dependency installer | ⚠️ OPTIONAL |
| `install_service.bat` | 3KB | Windows service installer | ⚠️ OPTIONAL |
| `install_python311.bat` | 3KB | Python 3.11 installer | ⚠️ OPTIONAL |
| `run_service.bat` | 303B | Service runner | ⚠️ OPTIONAL |
| `create_backup.bat` | 1KB | Backup utility | ⚠️ OPTIONAL |
| `diagnose_installation.bat` | 5KB | Diagnostics script | ⚠️ OPTIONAL |
| `run_api_server_conda.bat` | 689B | API server runner (conda) | ⚠️ OPTIONAL |

**Recommendation:** Keep all 13. Different use cases.

---

## 🟢 DOCUMENTATION (KEEP MOST - 4 files)

### Purpose: Project Documentation

| File | Size | Purpose | Can Delete |
|------|------|---------|-----------|
| `README.md` | 7KB | **MAIN** - Main project documentation | ❌ NO |
| `README_CUDA.md` | 6KB | GPU setup guide | ⚠️ OPTIONAL |
| `PROJECT_UNDERSTANDING.md` | 11KB | Complete project overview | ⚠️ OPTIONAL |
| `CLEANUP_SUMMARY.md` | 4KB | Cleanup report (reference only) | ✅ YES |

**Recommendation:** Keep README.md and PROJECT_UNDERSTANDING.md. Can delete CLEANUP_SUMMARY.md and README_CUDA.md if not using GPU.

---

## 🟡 CLEANUP SCRIPTS (CAN DELETE - 2 files)

### Purpose: One-Time Cleanup (Already Used)

| File | Size | Purpose | Can Delete |
|------|------|---------|-----------|
| `cleanup.ps1` | 4KB | PowerShell cleanup script (already executed) | ✅ YES |
| `cleanup_backup.bat` | 5KB | Batch cleanup script (already executed) | ✅ YES |

**Recommendation:** DELETE BOTH. They were one-time use scripts.

---

## 🟡 INSTALL SCRIPTS (OPTIONAL - 4 files)

### Purpose: One-Time Setup (Use Once, Then Optional)

| File | Size | Purpose | Can Delete |
|------|------|---------|-----------|
| `install_service_python_deps.bat` | 1KB | Install service dependencies | ✅ YES |
| `install_cuda_dependencies.bat` | 5KB | GPU setup (only if using GPU) | ⚠️ OPTIONAL |
| `install_python311.bat` | 3KB | Python 3.11 installer (one-time) | ✅ YES |
| `diagnose_installation.bat` | 5KB | Diagnostics (one-time use) | ✅ YES |

**Recommendation:** DELETE 3 files (install_service_python_deps.bat, install_python311.bat, diagnose_installation.bat). Keep install_cuda_dependencies.bat only if using GPU.

---

## 📁 FOLDERS (KEEP ALL - 2 folders)

| Folder | Purpose | Can Delete |
|--------|---------|-----------|
| `modules/` | Core detection modules (17 files) | ❌ NO |
| `static/` | Web server static files | ❌ NO |

---

## 🎯 FINAL CLEANUP RECOMMENDATION

### Files to DELETE (6 files, ~15MB):

```
❌ cleanup.ps1 (4KB) - One-time cleanup script
❌ cleanup_backup.bat (5KB) - One-time cleanup script
❌ install_service_python_deps.bat (1KB) - One-time setup
❌ install_python311.bat (3KB) - One-time setup
❌ diagnose_installation.bat (5KB) - One-time diagnostics
❌ CLEANUP_SUMMARY.md (4KB) - Reference only
```

**Total to Delete:** 6 files (~15MB)

### Optional DELETE (if not using these features):

```
⚠️ README_CUDA.md (6KB) - Delete if NOT using GPU
⚠️ install_cuda_dependencies.bat (5KB) - Delete if NOT using GPU
⚠️ autoRoom201-205.bat (4KB) - Delete if only using all 10 rooms
⚠️ autoRoom201-205.py (17KB) - Delete if only using all 10 rooms
⚠️ simpleRooms201-205.bat (1KB) - Delete if only using all 10 rooms
⚠️ simpleRooms201-205.py (25KB) - Delete if only using all 10 rooms
⚠️ app.py (16KB) - Delete if NOT using web API
⚠️ falcon_service.py (13KB) - Delete if NOT using Windows service
```

---

## 📊 After Final Cleanup

### If you DELETE only the 6 recommended files:
- **Current:** 37 files, ~152MB
- **After:** 31 files, ~137MB
- **Space Saved:** ~15MB

### If you also DELETE optional files (GPU, rooms 201-205, API, service):
- **After:** 15 files, ~85MB
- **Space Saved:** ~67MB

---

## 🎯 RECOMMENDED FINAL STRUCTURE

### Minimum Essential (15 files, ~85MB):
```
✅ test_dual_models.py
✅ autoRoom201-210.py
✅ autoRoom201-210_simple.bat
✅ autoRoom201-210.bat
✅ setup_clean_environment.bat
✅ install_dependencies.bat
✅ requirements.txt
✅ setup.py
✅ initialize_folder_structure.py
✅ create_backup.py
✅ README.md
✅ PROJECT_UNDERSTANDING.md
✅ yolo11l.pt
✅ best100.pt
✅ couple100best.pt
✅ Eatingbest100.pt
✅ modules/
```

### Full Feature Set (31 files, ~137MB):
Keep all except the 6 cleanup/setup scripts

---

## 📋 Summary Table

| Category | Files | Size | Keep | Delete |
|----------|-------|------|------|--------|
| Core Scripts | 8 | 150KB | 8 | 0 |
| AI Models | 4 | 204MB | 4 | 0 |
| Configuration | 2 | 30KB | 2 | 0 |
| Batch Files | 13 | 50KB | 13 | 0 |
| Documentation | 4 | 30KB | 3 | 1 |
| Cleanup Scripts | 2 | 9KB | 0 | 2 |
| Setup Scripts | 4 | 12KB | 1 | 3 |
| **TOTAL** | **37** | **~152MB** | **31** | **6** |

---

## ✅ Next Steps

**Option 1: Minimal Cleanup (Recommended)**
- Delete 6 files (cleanup scripts + setup scripts)
- Result: 31 files, ~137MB
- Keeps all features

**Option 2: Aggressive Cleanup**
- Delete 14 files (cleanup + optional features)
- Result: 15 files, ~85MB
- Minimal, essential only

**Which option would you prefer?**

