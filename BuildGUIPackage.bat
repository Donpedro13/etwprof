@ECHO OFF
SETLOCAL
:: Builds the MSIX package of etwprof GUI (Release_StaticCRT) for one architecture.
::   Usage: BuildGUIPackage.bat [x64|ARM64] [store|sideload]
::   store    (default): .msixupload for Partner Center (unsigned; the Store signs it)
::   sideload          : unsigned .msix (sign it with signtool before installing)
:: Prerequisite: the Visual Studio solution has been generated with GenerateVSSolution.bat. The solution only has the
:: platform it was generated for (the host architecture by default), so the architecture must match it.
:: Output: Binaries\Release_StaticCRT\AppPackages\

SET "ARCH=%~1"
IF "%ARCH%"=="" IF /I "%PROCESSOR_ARCHITECTURE%"=="ARM64" (SET "ARCH=ARM64") ELSE (SET "ARCH=x64")
IF /I NOT "%ARCH%"=="x64" IF /I NOT "%ARCH%"=="ARM64" GOTO usage

SET "MODE=StoreUpload"
IF /I "%~2"=="sideload" SET "MODE=SideloadOnly"
IF NOT "%~2"=="" IF /I NOT "%~2"=="store" IF /I NOT "%~2"=="sideload" GOTO usage

IF NOT EXIST "%~dp0IDE\etwprof.slnx" (
    echo The Visual Studio solution was not found, run GenerateVSSolution.bat first.
    GOTO abort
)

SET "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
FOR /F "usebackq delims=" %%i IN (`"%VSWHERE%" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) DO (
    SET "MSBUILD=%%i"
    GOTO found_msbuild
)
echo MSBuild was not found.
GOTO abort
:found_msbuild

:: Build etwprof (and the rest of the solution) first; the package contains etwprof.exe and its dependencies
"%MSBUILD%" "%~dp0IDE\etwprof.slnx" -restore -m -nologo -v:m -p:Configuration=Release_StaticCRT -p:Platform=%ARCH% || GOTO abort

"%MSBUILD%" "%~dp0Sources\etwprof GUI\etwprof GUI.csproj" -restore -m -nologo -v:m ^
    -p:Configuration=Release_StaticCRT -p:Platform=%ARCH% -p:EtwpPackaged=true ^
    -p:GenerateAppxPackageOnBuild=true -p:AppxBundle=Never -p:UapAppxPackageBuildMode=%MODE% ^
    -p:AppxPackageSigningEnabled=false || GOTO abort

echo.
echo Package(s) written to %~dp0Binaries\Release_StaticCRT\AppPackages\
GOTO exit

:usage
echo Usage: %~nx0 [x64^|ARM64] [store^|sideload]

:abort
echo.
echo Script failed!
EXIT /B 1

:exit
