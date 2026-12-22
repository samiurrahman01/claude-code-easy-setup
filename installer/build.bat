@echo off
rem Builds dist\Easy Setup for Claude Code.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "..\dist" mkdir "..\dist"
"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu ^
  /out:"..\dist\Easy Setup for Claude Code.exe" ^
  /win32icon:app.ico /win32manifest:app.manifest ^
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll ^
  /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll ^
  /resource:"..\workspace\CLAUDE.md",CLAUDE.md ^
  "/resource:..\workspace\Starter Prompt.txt,Starter Prompt.txt" ^
  "/resource:..\workspace\Continue Prompt.txt,Continue Prompt.txt" ^
  /resource:"..\workspace\MEMORY.md",MEMORY.md ^
  /resource:app.ico,app.ico ^
  Setup.cs
if errorlevel 1 (echo BUILD FAILED & exit /b 1)
copy /y "..\workspace\Starter Prompt.txt" "..\dist\Starter Prompt.txt" >nul
copy /y "..\workspace\Continue Prompt.txt" "..\dist\Continue Prompt.txt" >nul
echo Built: ..\dist\Easy Setup for Claude Code.exe
