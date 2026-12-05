#!/bin/bash
# dev cycle: kill running daemon, rebuild, relaunch in background.
# the daemon locks its DLLs while running, so builds fail if you skip the kill.
set -e
cd "$(dirname "$0")/.."
powershell -Command "Get-CimInstance Win32_Process | Where-Object {\$_.CommandLine -like '*UiaDriver*serve*' -or \$_.Name -eq 'uia-driver.exe'} | ForEach-Object { Stop-Process -Id \$_.ProcessId -Force -ErrorAction SilentlyContinue }" >/dev/null 2>&1 || true
sleep 1
dotnet build src/UiaDriver -v q 2>&1 | grep -E " error " | head -5 || true
echo "build done"
(dotnet run --project src/UiaDriver --no-build -- serve > /tmp/uia-driver-daemon.log 2>&1 &)
sleep 3
head -2 /tmp/uia-driver-daemon.log
