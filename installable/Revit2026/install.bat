@echo off
setlocal
set "VER=2026"
if not "%~1"=="" set "VER=%~1"
set "DEST=%APPDATA%\Autodesk\Revit\Addins\%VER%"
if not exist "%DEST%" mkdir "%DEST%"
xcopy /E /I /Y "%~dp0TransformerSizing" "%DEST%\TransformerSizing" >nul
copy /Y "%~dp0TransformerSizing.addin" "%DEST%\" >nul
echo TransformerSizing installed to %DEST%
echo Restart Revit and click "Always Load" when asked.
pause
