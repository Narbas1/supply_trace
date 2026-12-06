FROM mcr.microsoft.com/dotnet/sdk:10.0.302 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY backend/SupplyTrace.Api/SupplyTrace.Api.csproj backend/SupplyTrace.Api/packages.lock.json backend/SupplyTrace.Api/
COPY backend/SupplyTrace.Infrastructure/SupplyTrace.Infrastructure.csproj backend/SupplyTrace.Infrastructure/packages.lock.json backend/SupplyTrace.Infrastructure/
RUN dotnet restore backend/SupplyTrace.Api --locked-mode
COPY backend/ backend/
COPY database/ database/
RUN dotnet publish backend/SupplyTrace.Api --no-restore -c Release -o /app
FROM mcr.microsoft.com/dotnet/aspnet:10.0.8
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "SupplyTrace.Api.dll"]
