# The Find That Book API. Built by docker compose from the repository root.

# --- Build: restore first (cached until a project file changes), then publish the API only. ---
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/FindThatBook.Core/FindThatBook.Core.csproj src/FindThatBook.Core/
COPY src/FindThatBook.Infrastructure/FindThatBook.Infrastructure.csproj src/FindThatBook.Infrastructure/
COPY src/FindThatBook.Api/FindThatBook.Api.csproj src/FindThatBook.Api/
RUN dotnet restore src/FindThatBook.Api/FindThatBook.Api.csproj
COPY src/ src/
RUN dotnet publish src/FindThatBook.Api/FindThatBook.Api.csproj -c Release -o /app --no-restore

# --- Run: the ASP.NET runtime only (no SDK), as a non-root user. ---
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
# No curl in this image: the app checks its own /health (see Setup/HealthCheckCommand.cs).
HEALTHCHECK --interval=10s --timeout=5s --start-period=10s --retries=3 CMD ["dotnet", "FindThatBook.Api.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "FindThatBook.Api.dll"]
