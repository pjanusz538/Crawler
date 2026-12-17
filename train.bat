@echo off
setlocal
cd /d "%~dp0"

if not exist ".venv\Scripts\python.exe" (
    echo ERROR: The .venv environment was not found.
    echo Run setup_mlagents.bat first.
    pause
    exit /b 1
)

if not exist "config.yaml" (
    echo ERROR: Trainer configuration was not found:
    echo     config.yaml
    echo.
    echo Create the YAML configuration file and run train.bat again.
    pause
    exit /b 1
)

echo Select work mode:
echo     leave empty - resume from last point
echo     force - overwrites existing data

set /p "WORK_MODE=Tryb pracy: "
if not defined WORK_MODE (
    set "WORK_MODE=--resume"
)
if "%WORK_MODE%" == "force" (
	set "WORK_MODE=--force"
	echo force
)
set /p "AGENT_NAME=Nazwa agenta: "

echo Starting ML-Agents training...
echo.
if defined AGENT_NAME (
    echo Using command ".venv\Scripts\python.exe" -m mlagents.trainers.learn "config.yaml" --run-id=%AGENT_NAME% %WORK_MODE%
    ".venv\Scripts\python.exe" -m mlagents.trainers.learn "config.yaml" --run-id=%AGENT_NAME% %WORK_MODE%
) else (
    echo Using command ".venv\Scripts\python.exe" -m mlagents.trainers.learn "config.yaml" %WORK_MODE%
    ".venv\Scripts\python.exe" -m mlagents.trainers.learn "config.yaml" %WORK_MODE%
)

if errorlevel 1 (
    echo.
    echo Training process ended with an error.
    pause
    exit /b 1
)

echo.
echo Training process finished.
pause
