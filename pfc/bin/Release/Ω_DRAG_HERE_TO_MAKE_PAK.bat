@echo off
:: author: Redcube
setlocal enabledelayedexpansion
cd /d "%~dp0"

set "PFC_EXE=%~dp0net10.0\pfc.exe"
set "U4PAK_EXE=%~dp0net10.0\u4pak.exe"
set "TEXCONV_EXE=%~dp0net10.0\texconv.exe"
set "STAGING=%~dp0mod_staging"
set "WORKDIR=%TEMP%\pakmaker_work"
set "PAKDIR=%~dp0pak"
set "PAKNAME=%~n1"
set "SUFFIX=_p1000"
set "PAKROOT="
set "CFG=%~dp0net10.0\Path.cfg"

if "%~1"=="" (
    echo drop your image files onto this
    pause
    exit /b 1
)

if not exist "%PFC_EXE%" (
    echo pfc.exe not found -- run build.bat first
    pause
    exit /b 1
)

if not exist "%U4PAK_EXE%" (
    echo u4pak.exe not found at %U4PAK_EXE%
    pause
    exit /b 1
)

if not exist "%TEXCONV_EXE%" (
    echo ERROR: texconv.exe not found at %TEXCONV_EXE%
    echo get it from Microsoft's DirectXTex releases and drop it into net10.0\
    pause
    exit /b 1
)

if exist "%STAGING%" rd "%STAGING%" /s /q
if exist "%WORKDIR%" rd "%WORKDIR%" /s /q
mkdir "%WORKDIR%"

if not exist "%CFG%" (
    type nul > "%CFG%"
)

set "PAKSPATH="
set /p PAKSPATH=<"%CFG%"
if defined PAKSPATH (
    set "PAKSPATH=!PAKSPATH:"=!"
    if "!PAKSPATH:~-1!"=="\" set "PAKSPATH=!PAKSPATH:~0,-1!"
)

if not defined PAKSPATH goto ASK
if not exist "!PAKSPATH!" goto ASK

for %%I in ("!PAKSPATH!") do (
    if /I not "%%~nxI"=="Paks" goto ASK
)

goto CONTINUE

:ASK
cls
echo.
echo Enter the FULL path to your Sea of Thieves Paks folder
echo Example:
echo C:\Program Files (x86)\Steam\steamapps\common\Sea of Thieves\Athena\Content\Paks
echo.

:ASKLOOP
set "PAKSPATH="
set /p "PAKSPATH=> "
if defined PAKSPATH (
    set "PAKSPATH=!PAKSPATH:"=!"
    if "!PAKSPATH:~-1!"=="\" set "PAKSPATH=!PAKSPATH:~0,-1!"
)

if not defined PAKSPATH goto ASKLOOP
if not exist "!PAKSPATH!" (
    echo.
    echo That folder doesn't exist.
    echo.
    goto ASKLOOP
)

for %%I in ("!PAKSPATH!") do (
    if /I not "%%~nxI"=="Paks" (
        echo.
        echo The selected folder must end in a folder named Paks.
        echo.
        goto ASKLOOP
    )
)

> "%CFG%" echo !PAKSPATH!

echo.
echo Path saved to Path.cfg.
timeout /t 1 >nul

:CONTINUE

cls

echo [^^!] Any old %PAKNAME%%SUFFIX%.pak will be overwritten.
echo Close the window to abort or press any key to continue...
pause >nul

for %%F in (%*) do call :process "%%~F"

if exist "%WORKDIR%" rd "%WORKDIR%" /s /q

if "%PAKROOT%"=="" (
    if exist "%STAGING%" rd "%STAGING%" /s /q
    echo nothing got staged, no pak to build
    pause
    exit /b 1
)

echo  -----------------
echo   u4pak
echo  -----------------

if not exist "%PAKDIR%" mkdir "%PAKDIR%"

cd /d "%STAGING%"
"%U4PAK_EXE%" pack "%PAKDIR%\%PAKNAME%.pak" %PAKROOT%
cd /d "%~dp0"

rd "%STAGING%" /s /q

if exist "%PAKDIR%\%PAKNAME%.pak" (
    move /y "%PAKDIR%\%PAKNAME%.pak" "%PAKDIR%\%PAKNAME%%SUFFIX%.pak" >nul
)

echo.
"%U4PAK_EXE%" list "%PAKDIR%\%PAKNAME%%SUFFIX%.pak"
echo.
"%U4PAK_EXE%" info "%PAKDIR%\%PAKNAME%%SUFFIX%.pak"
echo.
"%U4PAK_EXE%" test "%PAKDIR%\%PAKNAME%%SUFFIX%.pak"

echo.
echo -^> %PAKDIR%\%PAKNAME%%SUFFIX%.pak
echo.
pause
exit /b 0

:process
set "INPUT=%~1"
set "BASENAME=%~n1"
set "DDS_OUT=%WORKDIR%\%BASENAME%.dds"
set "UASSET=%WORKDIR%\%BASENAME%.uasset"
set "INFO_OUT=%WORKDIR%\pfc_info.txt"
set "INFO_ERR=%WORKDIR%\pfc_info_err.txt"
set "PATH_OUT=%WORKDIR%\pfc_path.txt"
set "PIXFMT="
set "TEXSIZEX="
set "TEXSIZEY="
set "MIPCOUNT="
set "TCFMT="

echo ============================================
echo converting: %~nx1
echo input: %INPUT%
echo.

echo checking pak for pixel format / size / mips / texconv format...
"%PFC_EXE%" info "%BASENAME%" > "%INFO_OUT%" 2>"%INFO_ERR%"
set "INFOLINE="
set /p INFOLINE= < "%INFO_OUT%"

if not "!INFOLINE!"=="" (
    for /f "tokens=1,2,3,4,5 delims=|" %%A in ("!INFOLINE!") do (
        set "PIXFMT=%%A"
        set "TEXSIZEX=%%B"
        set "TEXSIZEY=%%C"
        set "MIPCOUNT=%%D"
        set "TCFMT=%%E"
    )
)

if not "!TCFMT!"=="" goto :run

if not "!PIXFMT!"=="" (
    findstr /C:"is not supported" "%INFO_ERR%" >nul 2>nul
    if not errorlevel 1 (
        type "%INFO_ERR%" 2>nul
        echo skipping %BASENAME%.
        goto :eof
    )
)

if "!PIXFMT!"=="" (
    echo could not look up %BASENAME% in your paks:
    type "%INFO_ERR%" 2>nul
    echo pls select format manually
) else (
    echo %PIXFMT% has no texconv mapping yet, pls select manually
    type "%INFO_ERR%" 2>nul
)

echo.
echo 1 = BC1_UNORM
echo 2 = BC2_UNORM
echo 3 = BC3_UNORM
echo 4 = BC4_UNORM
echo 5 = BC5_UNORM
echo 6 = BC6H_UF16
echo 7 = BC7_UNORM
echo.

:ask
set "CHOICE="
set /p "CHOICE=format: "
if "!CHOICE!"=="1" ( set "TCFMT=BC1_UNORM" & goto :run )
if "!CHOICE!"=="2" ( set "TCFMT=BC2_UNORM" & goto :run )
if "!CHOICE!"=="3" ( set "TCFMT=BC3_UNORM" & goto :run )
if "!CHOICE!"=="4" ( set "TCFMT=BC4_UNORM" & goto :run )
if "!CHOICE!"=="5" ( set "TCFMT=BC5_UNORM" & goto :run )
if "!CHOICE!"=="6" ( set "TCFMT=BC6H_UF16" & goto :run )
if "!CHOICE!"=="7" ( set "TCFMT=BC7_UNORM" & goto :run )
echo invalid
goto :ask

:run
if "!TEXSIZEY!"=="" set "TEXSIZEY=!TEXSIZEX!"
set "MIPARG=0"
if not "!MIPCOUNT!"=="" set "MIPARG=!MIPCOUNT!"

echo using texconv format: !TCFMT!
if not "!TEXSIZEX!"=="" echo forcing size: !TEXSIZEX!x!TEXSIZEY!
echo mip levels: !MIPARG!
echo running texconv...
echo.

if "!TEXSIZEX!"=="" (
    "%TEXCONV_EXE%" -f !TCFMT! -m !MIPARG! -y -o "%WORKDIR%" "%INPUT%"
) else (
    "%TEXCONV_EXE%" -f !TCFMT! -m !MIPARG! -y -w !TEXSIZEX! -h !TEXSIZEY! -o "%WORKDIR%" "%INPUT%"
)

if errorlevel 1 (
    echo ERROR: texconv conversion failed for %BASENAME%
    goto :eof
)

if not exist "%DDS_OUT%" (
    echo ERROR: expected output file was not created -- %DDS_OUT%
    goto :eof
)

echo.
echo done -- %DDS_OUT%
echo.

echo exporting uasset and patching all mips...
echo.

"%PFC_EXE%" inject "%BASENAME%" "%DDS_OUT%" "%UASSET%"

if errorlevel 1 (
    echo ERROR: pfc inject failed for %BASENAME%
    goto :eof
)

if not exist "%UASSET%" (
    echo ERROR: expected output file was not created -- %UASSET%
    goto :eof
)

del "%DDS_OUT%" 2>nul

echo.
echo done -- %UASSET%
echo.

echo looking up in-game path...
"%PFC_EXE%" path "%BASENAME%" > "%PATH_OUT%" 2>nul
set "ASSETPATH="
set /p ASSETPATH= < "%PATH_OUT%"

if "!ASSETPATH!"=="" (
    echo ERROR: could not resolve in-game path, skipping staging for this file
    goto :eof
)

set "RELPATH=!ASSETPATH:/=\!"
set "STAGEDEST=%STAGING%\!RELPATH!"
for %%D in ("!STAGEDEST!") do set "STAGEDESTDIR=%%~dpD"

if not exist "!STAGEDESTDIR!" mkdir "!STAGEDESTDIR!"
copy /y "%UASSET%" "!STAGEDEST!" > nul
del "%UASSET%" 2>nul

if "%PAKROOT%"=="" (
    for /f "delims=\" %%R in ("!RELPATH!") do set "PAKROOT=%%R"
)

echo staged -^> !RELPATH!
echo.
goto :eof
