@ECHO OFF
SETLOCAL
:: Generates the Visual Studio solution into IDE\<architecture> (solutions of different architectures can coexist).
::   Usage: GenerateVSSolution.bat [x64|ARM64|all]   (default: the architecture of this machine)

:: Detect system architecture (used as the toolset's host architecture, and as the default target architecture)
IF /I "%PROCESSOR_ARCHITECTURE%"=="ARM64" (SET "HOST_ARCH=ARM64") ELSE (SET "HOST_ARCH=x64")

SET "ARCH=%~1"
IF "%ARCH%"=="" SET "ARCH=%HOST_ARCH%"
IF /I "%ARCH%"=="x64" SET "ARCH=x64"
IF /I "%ARCH%"=="ARM64" SET "ARCH=ARM64"
IF /I NOT "%ARCH%"=="x64" IF /I NOT "%ARCH%"=="ARM64" IF /I NOT "%ARCH%"=="all" GOTO usage

:: Remove the solution of the old layout (directly in the IDE folder, for one architecture), if it exists
IF EXIST "%~dp0IDE\CMakeCache.txt" (
    FOR /D %%d IN ("%~dp0IDE\*") DO IF /I NOT "%%~nxd"=="x64" IF /I NOT "%%~nxd"=="ARM64" (rd /S /Q "%%d" || GOTO abort)
    del /Q "%~dp0IDE\*" || GOTO abort
)
:: Remove "CMakeFiles" dir, if it exists
IF EXIST "%~dp0CMakeFiles" rd /S /Q "%~dp0CMakeFiles" || GOTO abort

::Print cmake version
cmake --version | find /i "version"

IF /I "%ARCH%"=="all" (
    CALL :generate x64 || GOTO abort
    CALL :generate ARM64 || GOTO abort
) ELSE (
    CALL :generate %ARCH% || GOTO abort
)
GOTO exit

:generate
:: Remove project dir, if it exists, then create it
IF EXIST "%~dp0IDE\%~1" rd /S /Q "%~dp0IDE\%~1" || EXIT /B 1
mkdir "%~dp0IDE\%~1" || EXIT /B 1
:: Call cmake with the Visual Studio 2026 generator, for the target architecture, and use the host's toolset
:: MSBuild 18 requires an output path even for CMake's VCTargetsPath probe project
SET "BaseOutputPath=%~dp0IDE\%~1\CMakeFiles\MSBuild\"
cmake -G "Visual Studio 18 2026" -A %~1 -T host=%HOST_ARCH% -S "%~dp0." -B "%~dp0IDE\%~1" || EXIT /B 1
EXIT /B 0

:usage
echo Usage: %~nx0 [x64^|ARM64^|all]

:abort
echo.
echo Script failed!
EXIT /B 1

:exit
