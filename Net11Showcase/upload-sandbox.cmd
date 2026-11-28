@echo off
rem Gui source (khong gom bin/obj/.dotnet/logs) len Vercel Sandbox de chay ban web public
cd /d "%~dp0"
if not exist logs mkdir logs
tar -czf "%TEMP%\n11src.tgz" --exclude=bin --exclude=obj --exclude=.dotnet --exclude=logs global.json Net11Showcase.slnx src tests > "logs\upload.log" 2>&1
curl.exe -s -S --max-time 60 -X POST --data-binary @"%TEMP%\n11src.tgz" -H "Content-Type: application/octet-stream" "https://sb-2ogncez6r71y.vercel.run/upload?token=5d6a78d5cee6725b47633849e44392f4" >> "logs\upload.log" 2>&1
echo. >> "logs\upload.log"
echo done >> "logs\upload.log"
