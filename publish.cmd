@echo off
dotnet publish "%~dp0SshTabManager.csproj" -p:PublishProfile=win-x64
