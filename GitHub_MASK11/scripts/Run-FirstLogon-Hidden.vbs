' MASK 11 — Completely Silent First-Logon Launcher (ZERO terminal window or flash!)
Set shell = CreateObject("WScript.Shell")
shell.Run "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""C:\Windows\Setup\MASK11\FirstLogon-Mask11.ps1""", 0, False
