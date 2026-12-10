FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY SupplyFlow.sln global.json ./
COPY src/BuildingBlocks/SupplyFlow.BuildingBlocks.Domain/SupplyFlow.BuildingBlocks.Domain.csproj src/BuildingBlocks/SupplyFlow.BuildingBlocks.Domain/
COPY src/BuildingBlocks/SupplyFlow.BuildingBlocks.Application/SupplyFlow.BuildingBlocks.Application.csproj src/BuildingBlocks/SupplyFlow.BuildingBlocks.Application/
COPY src/BuildingBlocks/SupplyFlow.BuildingBlocks.Infrastructure/SupplyFlow.BuildingBlocks.Infrastructure.csproj src/BuildingBlocks/SupplyFlow.BuildingBlocks.Infrastructure/
COPY src/Modules/SupplyFlow.Modules.Identity/SupplyFlow.Modules.Identity.csproj src/Modules/SupplyFlow.Modules.Identity/
COPY src/Modules/SupplyFlow.Modules.Organization/SupplyFlow.Modules.Organization.csproj src/Modules/SupplyFlow.Modules.Organization/
COPY src/Modules/SupplyFlow.Modules.Catalog/SupplyFlow.Modules.Catalog.csproj src/Modules/SupplyFlow.Modules.Catalog/
COPY src/Modules/SupplyFlow.Modules.Barcode/SupplyFlow.Modules.Barcode.csproj src/Modules/SupplyFlow.Modules.Barcode/
COPY src/Modules/SupplyFlow.Modules.Stock/SupplyFlow.Modules.Stock.csproj src/Modules/SupplyFlow.Modules.Stock/
COPY src/Modules/SupplyFlow.Modules.Assets/SupplyFlow.Modules.Assets.csproj src/Modules/SupplyFlow.Modules.Assets/
COPY src/Modules/SupplyFlow.Modules.Loans/SupplyFlow.Modules.Loans.csproj src/Modules/SupplyFlow.Modules.Loans/
COPY src/Modules/SupplyFlow.Modules.Requests/SupplyFlow.Modules.Requests.csproj src/Modules/SupplyFlow.Modules.Requests/
COPY src/Modules/SupplyFlow.Modules.Notifications/SupplyFlow.Modules.Notifications.csproj src/Modules/SupplyFlow.Modules.Notifications/
COPY src/Modules/SupplyFlow.Modules.Audit/SupplyFlow.Modules.Audit.csproj src/Modules/SupplyFlow.Modules.Audit/
COPY src/SupplyFlow.Api/SupplyFlow.Api.csproj src/SupplyFlow.Api/
COPY tests/SupplyFlow.UnitTests/SupplyFlow.UnitTests.csproj tests/SupplyFlow.UnitTests/
COPY tests/SupplyFlow.IntegrationTests/SupplyFlow.IntegrationTests.csproj tests/SupplyFlow.IntegrationTests/

RUN dotnet restore src/SupplyFlow.Api/SupplyFlow.Api.csproj

COPY src/ src/
RUN dotnet publish src/SupplyFlow.Api/SupplyFlow.Api.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "SupplyFlow.Api.dll"]
