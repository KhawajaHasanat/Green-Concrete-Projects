# Multi Source Lead & Green Concrete CRM — Agent Guidelines

## ⚠️ MANDATORY RULE: Starting & Restarting the Application
Whenever the user asks to **"start"**, **"run"**, or **"restart"** the application, **ALL THREE (3)** components MUST ALWAYS be started together as background daemons:

1. **CRM.Api (Backend Web API & Hangfire)**
   - **Command**: `dotnet run --project CRM.Api --launch-profile https`
   - **WorkingDirectory**: Workspace root
   - **Ports**: `https://localhost:7100` / `http://localhost:5100`
   - **Daemon**: `true`

2. **CRM.Web (Frontend Blazor Server)**
   - **Command**: `dotnet run --project CRM.Web --launch-profile https`
   - **WorkingDirectory**: Workspace root
   - **Ports**: `https://localhost:7200` / `http://localhost:5200`
   - **Daemon**: `true`

3. **Telephony Micro-Daemon (WebRTC VoIP, IVR & Call Bot)**
   - **Command**: `python "CRM.Web\Modules\Telephony\telephony_daemon.py"`
   - **WorkingDirectory**: Workspace root
   - **Port**: `http://127.0.0.1:5300`
   - **Daemon**: `true`
   - **Note**: This service handles WebRTC PBX registration, inbound/outbound auto-dialer, DTMF receiver, and Gemini voice bot for sales calls. The CRM Web UI relies on this daemon for all calling features.

---

## Service Restart Procedure for Agents
When restarting:
1. Check running background tasks using `manage_task(Action="list")`.
2. Terminate previous instances of `CRM.Api`, `CRM.Web`, and `telephony_daemon.py` if running.
3. Launch all 3 services in the background using `run_command` with `IsDaemon=true`.
4. Verify health:
   - Check `http://localhost:5100/health` (should return `"Healthy"`).
   - Check `http://127.0.0.1:5300/status` (telephony daemon status).
   - Check `https://localhost:7200` (Blazor frontend).
