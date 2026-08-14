@echo off
REM Doble clic para correr el instalador guiado (instalar.ps1) sin pelear con
REM la politica de ejecucion de PowerShell. Ver INSTALACION.md para el detalle
REM completo de cada paso.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0instalar.ps1"
pause
