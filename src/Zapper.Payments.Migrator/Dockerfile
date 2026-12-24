# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props BannedSymbols.txt .editorconfig ./
COPY src/Zapper.Payments.Domain/*.csproj src/Zapper.Payments.Domain/
COPY src/Zapper.Payments.Application/*.csproj src/Zapper.Payments.Application/
COPY src/Zapper.Payments.Infrastructure/*.csproj src/Zapper.Payments.Infrastructure/
COPY src/Zapper.Payments.Migrator/*.csproj src/Zapper.Payments.Migrator/
RUN dotnet restore src/Zapper.Payments.Migrator/Zapper.Payments.Migrator.csproj

COPY docs/sql/ docs/sql/
COPY src/ src/
RUN dotnet publish src/Zapper.Payments.Migrator/Zapper.Payments.Migrator.csproj \
    -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "Zapper.Payments.Migrator.dll"]
