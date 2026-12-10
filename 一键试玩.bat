@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
chcp 936 >nul 2>&1

title PalBaseMVP 一键试玩
set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"
set "EXE=%ROOT%\Builds\PalBaseMVP.exe"
set "LOG=%ROOT%\Builds\build.log"

if /i "%~1"=="rebuild" if exist "%EXE%" del /q "%EXE%" >nul 2>&1

if exist "%EXE%" (
    echo.
    echo  已找到试玩程序，直接启动：
    echo  %EXE%
    echo.
    start "" "%EXE%"
    exit /b 0
)

echo.
echo  ============================================================
echo   第一次运行：自动生成场景并打包，需要等 Unity 编译。
echo   快的话 3 分钟，慢的话 10 分钟，窗口别关，日志在：
echo   %LOG%
echo  ============================================================
echo.

rem ---------- 找 Unity.exe ----------
set "UNITY="
for %%D in (E D C F G H) do (
    for %%V in ("%%D:\Unity\Editors\*\Editor\Unity.exe" "%%D:\Unity\Hub\Editor\*\Editor\Unity.exe" "%%D:\Unity\Hub\Editors\*\Editor\Unity.exe" "%%D:\Program Files\Unity\Hub\Editor\*\Editor\Unity.exe" "%%D:\Unity\Editor\Unity.exe") do (
        for %%U in (%%~V) do (
            if not defined UNITY if exist "%%U" set "UNITY=%%U"
        )
    )
)
if not defined UNITY (
    for %%P in ("E:\" "D:\") do (
        if not defined UNITY if exist "%%~P" (
            for /f "delims=" %%U in ('dir /b /s "%%~PUnity.exe" 2^>nul') do (
                if not defined UNITY set "UNITY=%%U"
            )
        )
    )
)

if not defined UNITY (
    echo  [x] 没找到 Unity.exe。
    echo.
    echo  先装好 Unity Hub 和 Unity 2022.3 LTS（安装时勾选 Windows Build Support），
    echo  建议装在 E:\Unity，装完再双击本文件即可。
    echo.
    pause
    exit /b 1
)

echo  使用 Unity：%UNITY%
echo  工程目录：%ROOT%
echo  正在打包，请稍候...
echo.

if not exist "%ROOT%\Builds" mkdir "%ROOT%\Builds" >nul 2>&1

"%UNITY%" -batchmode -nographics -quit -accept-apiupdate -projectPath "%ROOT%" -buildTarget Win64 -executeMethod PalBaseMVP.EditorTools.AutoBuildPlayable.BuildWindows64 -logFile "%LOG%"
set "RET=%ERRORLEVEL%"

if exist "%EXE%" (
    echo.
    echo  打包完成，启动试玩！
    echo.
    start "" "%EXE%"
    exit /b 0
)

echo.
echo  [x] 打包失败（Unity 退出码 %RET%）。
echo  日志最后 40 行：
echo  ------------------------------------------------------------
if exist "%LOG%" powershell -NoProfile -Command "Get-Content -LiteralPath '%LOG%' -Tail 40"
echo  ------------------------------------------------------------
echo  完整日志：%LOG%
echo  把上面这些发到群里，我们接着修。
echo.
pause
exit /b 1
