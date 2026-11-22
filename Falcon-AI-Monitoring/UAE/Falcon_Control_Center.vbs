' Binjarra Falcon AI™ - Silent Desktop Software Launcher
' Launches the desktop application without any command prompt or terminal window.
' All live system and AI activity logs are displayed directly inside the UI.

Set WshShell = CreateObject("WScript.Shell")
Set FSO = CreateObject("Scripting.FileSystemObject")
ScriptDir = FSO.GetParentFolderName(WScript.ScriptFullName)

WshShell.CurrentDirectory = ScriptDir

' Set UTF-8 environment variables for clean process execution
Set WshProcessEnv = WshShell.Environment("PROCESS")
WshProcessEnv("PYTHONIOENCODING") = "utf-8"
WshProcessEnv("PYTHONUTF8") = "1"

' Detect python executable location
PyPath = "python"
UserPy312 = WshShell.ExpandEnvironmentStrings("%LOCALAPPDATA%\Programs\Python\Python312\python.exe")
UserPy311 = WshShell.ExpandEnvironmentStrings("%LOCALAPPDATA%\Programs\Python\Python311\python.exe")
UserPy310 = WshShell.ExpandEnvironmentStrings("%LOCALAPPDATA%\Programs\Python\Python310\python.exe")

If FSO.FileExists(UserPy312) Then
    PyPath = UserPy312
ElseIf FSO.FileExists(UserPy311) Then
    PyPath = UserPy311
ElseIf FSO.FileExists(UserPy310) Then
    PyPath = UserPy310
End If

' Window style 0 (SW_HIDE): Runs completely hidden in background without any console or prompt
WshShell.Run """" & PyPath & """ control_center_app.py", 0, False

