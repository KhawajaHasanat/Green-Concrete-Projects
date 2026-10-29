# 🔍 MEED Project Intelligence Scraper Engine

A high-performance automated data collection and market intelligence system for MEED Projects.

---

## 🚀 Quick Execution
* **Daily Scrape (Today + Yesterday)**:
  ```cmd
  Start_MeedScraper_TodayOnly.bat
  ```
* **Parallel Multi-Worker Crawl**:
  ```cmd
  Start_MeedScraper_3Workers.bat
  ```
* **Smart Autonomous Engine**:
  ```cmd
  Start_MeedScraper_Smart.bat
  ```
* **Live Log Viewer**:
  ```cmd
  View_Logs.bat
  ```

---

## ⚙️ Configuration
Configure `MeedScraper\appsettings.json`:
* `ConnectionStrings`: Connection to `MeedRunner` and `CRMLeads`.
* `MeedSettings:Email`: MEED subscriber email.
* `MeedSettings:Password`: MEED subscriber password.
* `MeedSettings:Headless`: `true` (background) or `false` (visible browser).
