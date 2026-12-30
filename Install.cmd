@echo off
setlocal
pushd "%~dp0" || exit /b 1
powershell.exe -NoProfile -NonInteractive -Command "if(Get-Process -Name acad -ErrorAction SilentlyContinue){exit 1};exit 0"
if errorlevel 1 (
 echo Save your drawings and close AutoCAD first.
 pause
 exit /b 1
)
set "DST=%APPDATA%\Autodesk\ApplicationPlugins\DDBatch.bundle"
set "BACK=%LOCALAPPDATA%\DDBatch\Backup-%RANDOM%-%RANDOM%"
if not exist "DDBatch.bundle\Contents\Win64\DDBatch.dll" goto fail
if not exist "DDBatch.bundle\PackageContents.xml" goto fail
if exist "%DST%\" (
 if exist "%BACK%\" goto fail
 xcopy "%DST%\*" "%BACK%\" /E /I /H /Y >nul || goto fail
 echo Backup: "%BACK%"
)
xcopy "DDBatch.bundle\*" "%DST%\" /E /I /Y >nul || goto rollback
fc /b "DDBatch.bundle\Contents\Win64\DDBatch.dll" "%DST%\Contents\Win64\DDBatch.dll" >nul || goto rollback
fc /b "DDBatch.bundle\PackageContents.xml" "%DST%\PackageContents.xml" >nul || goto rollback
echo DDBatch 3.0 installed. Open AutoCAD 2024 and enter PLJTK.
pause
exit /b 0
:rollback
if exist "%BACK%\" xcopy "%BACK%\*" "%DST%\" /E /I /Y
:fail
echo Update failed. Check extracted files and folder permissions.
pause
exit /b 1




