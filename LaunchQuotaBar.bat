@echo off
powershell -NoProfile -WindowStyle Hidden -Command "Get-Process -Name '*TaskbarQuota*' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue"
start "" "%~dp0publish\TaskbarQuota.exe" --startup-widget
