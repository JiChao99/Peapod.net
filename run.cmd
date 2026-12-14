@echo off
rem 用用户级 .NET 11 SDK（%USERPROFILE%\.dotnet）构建并运行 Peapod。
rem 系统 SDK 只有 10.x，而 vendor 的 global.json 要求 11.0.100+。
setlocal
set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
set "PATH=%DOTNET_ROOT%;%PATH%"
dotnet run --project "%~dp0src\Peapod.App\Peapod.App.csproj" -- %*
endlocal
