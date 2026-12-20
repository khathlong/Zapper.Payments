# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props BannedSymbols.txt .editorconfig ./
COPY src/Acme.Stub/*.csproj src/Acme.Stub/
RUN dotnet restore src/Acme.Stub/Acme.Stub.csproj

COPY src/ src/
RUN dotnet publish src/Acme.Stub/Acme.Stub.csproj \
    -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS final
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Acme.Stub.dll"]
