@echo off
set OUT=%~dp0logs\diag2.log
echo == wsl > "%OUT%"
wsl.exe -l -v >> "%OUT%" 2>&1
wsl.exe --status >> "%OUT%" 2>&1
echo == docker >> "%OUT%"
docker version >> "%OUT%" 2>&1
docker info --format "{{.OSType}} {{.ServerVersion}}" >> "%OUT%" 2>&1
echo == done >> "%OUT%"
