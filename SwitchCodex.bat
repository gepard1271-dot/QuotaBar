@echo off
chcp 65001 >nul
python "%~dp0scripts\codex_switch.py" %*
