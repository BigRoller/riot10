FROM mcr.microsoft.com/dotnet/runtime:8.0 AS runtime
WORKDIR /app
COPY 1/publish .

EXPOSE 5000
ENV APP_MODE=default
ENTRYPOINT ["dotnet", "Server.dll"]
