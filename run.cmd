@echo off
rem 用用户级 .NET 11 SDK（%USERPROFILE%\.dotnet）构建并运行 Peapod。
rem 应用目标框架为 net11.0，需要 .NET SDK 11。
setlocal
set "DOTNET_ROOT=%USERPROFILE%\.dotnet"
set "PATH=%DOTNET_ROOT%;%PATH%"
dotnet run --project "%~dp0src\Peapod.App\Peapod.App.csproj" -- %*
endlocal
