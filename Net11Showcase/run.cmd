@echo off
rem Chạy web Net11Showcase bằng SDK .NET 11 cục bộ, mở trình duyệt tại /catalog
set "ROOT=%~dp0"
if exist "%ROOT%.dotnet\dotnet.exe" (set "DOTNET_ROOT=%ROOT%.dotnet" & set "PATH=%ROOT%.dotnet;%PATH%")
set ASPNETCORE_ENVIRONMENT=Development
start "" http://localhost:5080/catalog
dotnet run --project "%ROOT%src\Net11Showcase" --urls http://localhost:5080
