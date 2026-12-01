@echo off
rem Quill printing-computer setup launcher - double-click me.
rem Runs the PowerShell script with execution policy bypassed and keeps the
rem window open so any error stays visible.
powershell -NoProfile -ExecutionPolicy Bypass -NoExit -File "%~dp0setup-printer-computer.ps1"
