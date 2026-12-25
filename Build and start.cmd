@echo off
rem Builds "Starlit Observatory.exe" from the source folder with the C# compiler that is part of Windows, then starts it.
rem Nothing is downloaded or installed.
setlocal
cd /d "%~dp0source"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" (
    echo The C# compiler that comes with Windows was not found.
    pause
    exit /b 1
)
"%FW%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /warn:0 "/out:..\Starlit Observatory.exe" /win32icon:App.ico /win32manifest:App.manifest /resource:Window.xaml,Window.xaml /resource:App.ico,App.ico "/r:%FW%\WPF\PresentationFramework.dll" "/r:%FW%\WPF\PresentationCore.dll" "/r:%FW%\WPF\WindowsBase.dll" "/r:%FW%\System.Xaml.dll" *.cs > ..\build.log 2>&1
if errorlevel 1 (
    echo The build failed. If the app is running, right-click its icon beside the clock, choose Exit and try again. The compiler said:
    type ..\build.log
    pause
    exit /b 1
)
cd ..
del build.log
start "" "Starlit Observatory.exe"
