@echo off
setlocal EnableExtensions EnableDelayedExpansion

rem ============================================================
rem Unity ML-Agents environment setup
rem
rem Place this file in the ROOT of a Unity project, next to:
rem     Assets\
rem     Packages\
rem     ProjectSettings\
rem
rem Current ML-Agents release:
rem     Unity package 4.0.0 / Python package 1.1.0
rem     Python 3.10.11 (3.10.1 - 3.10.12 supported)
rem
rem The script deliberately installs the ML-Agents package with
rem its declared dependency ranges instead of blindly upgrading
rem every dependency to the newest available version.
rem ============================================================

set "PROJECT_ROOT=%~dp0"
set "VENV=%PROJECT_ROOT%.venv"
set "PREFERRED_PYTHON_VERSION=3.10.11"
set "MINIMUM_PYTHON_VERSION=3,10,1"
set "MAXIMUM_PYTHON_VERSION=3,10,12"
set "MLAGENTS_VERSION=1.1.0"

echo.
echo ============================================================
echo             Unity ML-Agents environment
echo ============================================================
echo Project: %PROJECT_ROOT%
echo PREFERRED Python: %PREFERRED_PYTHON_VERSION%
echo ML-Agents: %MLAGENTS_VERSION%
echo ============================================================

rem ------------------------------------------------------------
rem 1. Find the required Python version through the Windows
rem    Python Launcher. "py -3.10" is preferable to relying on
rem    PATH, because several Python versions may be installed.
rem ------------------------------------------------------------

echo [1/6] Checking for Python 3.10.X...
py -3.10 --version >nul 2>&1

if errorlevel 1 (
    echo Python 3.10.X was not found through the Python Launcher.
	echo Attempting automatic install of version %PREFERRED_PYTHON_VERSION%...

	powershell -NoProfile -Command "Invoke-WebRequest -Uri 'https://www.python.org/ftp/python/%PREFERRED_PYTHON_VERSION%/python-%PREFERRED_PYTHON_VERSION%-amd64.exe' -OutFile '%TEMP%\python-%PREFERRED_PYTHON_VERSION%-amd64.exe'"

    if errorlevel 1 (
		echo.
		echo Could not download Python %PREFERRED_PYTHON_VERSION%.
		echo.
		echo Install 64-bit Python %PREFERRED_PYTHON_VERSION% and run this script again.
		echo Download:
		echo https://www.python.org/ftp/python/%PREFERRED_PYTHON_VERSION%
		echo.
		pause
		exit /b 1
    )
	
	echo Download finished, installing Python %PREFERRED_PYTHON_VERSION%.
	
	powershell -NoProfile -Command "$p = Start-Process -FilePath '%TEMP%\python-%PREFERRED_PYTHON_VERSION%-amd64.exe' -ArgumentList '/quiet','InstallAllUsers=0','Include_launcher=1','Include_pip=1','PrependPath=0' -Wait -PassThru; exit $p.ExitCode"

    if errorlevel 1 (
		echo.
		echo Could not install Python %PREFERRED_PYTHON_VERSION%.
		echo.
		echo Run file manualy or try re-downloading:
		echo %TEMP%\python-%PREFERRED_PYTHON_VERSION%-amd64.exe
		echo.
		pause
		exit /b 1
    )
	
	set "PYTHON_INSTALLER=%TEMP%\python-%PREFERRED_PYTHON_VERSION%-amd64.exe"
)

py -3.10 -c "import sys; v=sys.version_info; exit(0 if (3,10,1) <= (v.major,v.minor,v.micro) <= (3,10,12) else 1)" >nul 2>&1

if errorlevel 1 (
    echo.
    echo ERROR: Installed Python 3.10 version is outside the supported range.
    echo.
    pause
    exit /b 1
)

for /f "tokens=*" %%i in ('py -3.10 --version 2^>nul') do set "PYTHON_FOUND=%%i"

echo Found Python !PYTHON_FOUND!

rem ------------------------------------------------------------
rem 2. Create the virtual environment if necessary.
rem ------------------------------------------------------------

echo.
echo [2/6] Creating virtual environment...

if exist "%VENV%\Scripts\python.exe" (
    echo Virtual environment already exists:
    echo %VENV%
) else (
    py -3.10 -m venv "%VENV%"

    if errorlevel 1 (
        echo.
        echo ERROR: Could not create the virtual environment.
        echo.
        pause
        exit /b 1
    )

    echo Virtual environment created.
	set "VENV_CREATED=%VENV%"
)

set "VENV_PYTHON=%VENV%\Scripts\python.exe"
set "VENV_PIP=%VENV%\Scripts\pip.exe"

rem ------------------------------------------------------------
rem 3. Verify the Python interpreter inside the venv and
rem    activate the environment.
rem ------------------------------------------------------------

echo.
echo [3/6] Verifying virtual environment...

"%VENV_PYTHON%" --version

if errorlevel 1 (
    echo.
    echo ERROR: The virtual environment Python could not be started.
    echo.
    pause
    exit /b 1
)

call "%VENV%\Scripts\activate.bat"

if not defined VIRTUAL_ENV (
	echo.
    echo ERROR: could not activate virtual environment.
	echo.
    pause
    exit /b 1
)

echo "%VENV%" activated.

rem ------------------------------------------------------------
rem 4. Update pip only. Do NOT blindly upgrade all ML-Agents
rem    dependencies: ML-Agents declares compatible version ranges.
rem ------------------------------------------------------------

echo.
echo [4/6] Updating pip...

python -m pip install --upgrade pip

if errorlevel 1 (
    echo.
    echo ERROR: pip could not be updated.
    echo.
    pause
    exit /b 1
)

python -m pip install "setuptools==77.0.3"

if errorlevel 1 (
    echo.
    echo ERROR: setuptools could not be updated to selected version.
    echo.
    pause
    exit /b 1
)

rem ------------------------------------------------------------
rem 5. Install the exact ML-Agents Python release.
rem    pip tries to resolve its declared dependencies, but
rem    failes, so some manual adjustments are required.
rem ------------------------------------------------------------

echo.
echo [5/6] Checking if ML-Agents %MLAGENTS_VERSION% is installed...
pip show mlagents 2>nul | findstr /C:"Version: %MLAGENTS_VERSION%" >nul

if %ERRORLEVEL% equ 1 (
	echo Installing ML-Agents %MLAGENTS_VERSION%

	:: "%VENV_PYTHON%" -m pip install "mlagents==%MLAGENTS_VERSION%"
	python -m pip install "mlagents==%MLAGENTS_VERSION%"

	if errorlevel 1 (
		echo.
		echo ERROR: ML-Agents installation failed.
		echo.
		echo If the error mentions grpcio, see the official ML-Agents
		echo installation documentation.
		echo.
		pause
		exit /b 1
	)
	
	.venv\Scripts\python.exe -m pip install --force-reinstall "torch==2.8.0"
	if errorlevel 1 (
		echo ERROR: PyTorch installation failed.
		pause
		exit /b 1
	)

	.venv\Scripts\python.exe -m pip install --force-reinstall "numpy==1.23.5" "onnx==1.15.0" "protobuf==3.20.3"
	if errorlevel 1 (
		echo ERROR: ML-Agents dependency installation failed.
		pause
		exit /b 1
	)
) else (
	echo ML-Agents version %MLAGENTS_VERSION% found.
)

rem ------------------------------------------------------------
rem 6. Verify installation, write a reproducible package list,
rem    and create a convenient train.bat in the project root.
rem
rem train.bat expects the trainer configuration at:
rem     config.yaml
rem
rem You can change TRAIN_CONFIG below if you prefer another name
rem or location, for example config\ppo.yaml.
rem ------------------------------------------------------------

echo.
echo [6/6] Verifying installation...

echo python -m mlagents.trainers.learn --help
python -m mlagents.trainers.learn --help >nul 2>&1

if errorlevel 1 (
    echo.
    echo ERROR: mlagents-learn could not be started.
    echo.
    pause
    exit /b 1
)

echo Writing requirements-lock.txt...
python -m pip freeze > "requirements-lock.txt"

if errorlevel 1 (
    echo.
    echo WARNING: Could not create requirements-lock.txt
    echo.
    pause
    exit /b 1
)

echo Creating train.bat...

set "TRAIN_CONFIG=config.yaml"

(
    echo @echo off
    echo setlocal
    echo cd /d "%%~dp0"
    echo.
    echo if not exist ".venv\Scripts\python.exe" ^(
    echo     echo ERROR: The .venv environment was not found.
    echo     echo Run setup_mlagents.bat first.
    echo     pause
    echo     exit /b 1
    echo ^)
    echo.
    echo if not exist "%TRAIN_CONFIG%" ^(
    echo     echo ERROR: Trainer configuration was not found:
    echo     echo     %TRAIN_CONFIG%
    echo     echo.
    echo     echo Create the YAML configuration file and run train.bat again.
    echo     pause
    echo     exit /b 1
    echo ^)
    echo.
	echo echo Select work mode:
    echo echo     leave empty - resume from last point
    echo echo     force - overwrites existing data
    echo.
    echo set /p "WORK_MODE=Tryb pracy: "
    echo if not defined WORK_MODE ^(
    echo     set "WORK_MODE=--resume"
    echo ^)
    echo if "%%WORK_MODE%%" == "force" ^(
    echo 	set "WORK_MODE=--force"
    echo 	echo force
    echo ^)
    echo set /p "AGENT_NAME=Nazwa agenta: "
    echo.
    echo echo Starting ML-Agents training...
    echo echo.
    echo if defined AGENT_NAME ^(
    echo     echo Using command ".venv\Scripts\python.exe" -m mlagents.trainers.learn "%TRAIN_CONFIG%" --run-id=%%AGENT_NAME%% %%WORK_MODE%%
    echo     ".venv\Scripts\python.exe" -m mlagents.trainers.learn "%TRAIN_CONFIG%" --run-id=%%AGENT_NAME%% %%WORK_MODE%%
    echo ^) else ^(
    echo     echo Using command ".venv\Scripts\python.exe" -m mlagents.trainers.learn "%TRAIN_CONFIG%" %%WORK_MODE%%
    echo     ".venv\Scripts\python.exe" -m mlagents.trainers.learn "%TRAIN_CONFIG%" %%WORK_MODE%%
    echo ^)
    echo.
    echo if errorlevel 1 ^(
    echo     echo.
    echo     echo Training process ended with an error.
    echo     pause
    echo     exit /b 1
    echo ^)
    echo.
    echo echo.
    echo echo Training process finished.
    echo pause
) > "%PROJECT_ROOT%train.bat"

if errorlevel 1 (
    echo WARNING: Could not create train.bat
)

echo.
echo ============================================================
echo Srodowisko ML-Agents jest gotowe.
echo ============================================================
echo Utworzono:
echo     .venv\
echo     requirements-lock.txt
echo     train.bat
echo.
if defined PYTHON_INSTALLER (
	echo Zainstalowano:
	echo     Python %PREFERRED_PYTHON_VERSION%
	echo     Instalator: %PYTHON_INSTALLER%
	echo.
)
if defined VENV_CREATED (
	echo Utworzono srodowisko wirtualne:
	echo     Wersja jezyka Python: !PYTHON_FOUND!
	echo     Lokalizacja: %VENV_CREATED%
	echo.
	echo W srodowisku zainstalowano:
	echo     setuptools 77.0.3
	echo     torch 2.8.0
	echo     numpy 1.23.5
	echo     onnx 1.15.0
	echo     protobuf 3.20.3
	echo     ML-Agents %MLAGENTS_VERSION%
	echo.
)
echo Umiesc konfiguracje w pliku:
echo     config.yaml
echo.
echo A nastepnie uruchom plik:
echo     train.bat
echo ============================================================
pause
exit /b