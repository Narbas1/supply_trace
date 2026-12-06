FROM mcr.microsoft.com/dotnet/sdk:10.0.302 AS build
WORKDIR /src
COPY backend/ backend/
COPY database/ database/
RUN dotnet publish backend/SupplyTrace.Api -c Release -o /app
FROM mcr.microsoft.com/dotnet/aspnet:10.0.8
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "SupplyTrace.Api.dll"]
