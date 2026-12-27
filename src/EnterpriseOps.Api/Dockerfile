FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY EnterpriseOps.sln ./
COPY src/EnterpriseOps.Domain/EnterpriseOps.Domain.csproj src/EnterpriseOps.Domain/
COPY src/EnterpriseOps.Application/EnterpriseOps.Application.csproj src/EnterpriseOps.Application/
COPY src/EnterpriseOps.Infrastructure/EnterpriseOps.Infrastructure.csproj src/EnterpriseOps.Infrastructure/
COPY src/EnterpriseOps.Api/EnterpriseOps.Api.csproj src/EnterpriseOps.Api/
COPY tests/EnterpriseOps.Tests/EnterpriseOps.Tests.csproj tests/EnterpriseOps.Tests/
RUN dotnet restore src/EnterpriseOps.Api/EnterpriseOps.Api.csproj
COPY src/ src/
RUN dotnet publish src/EnterpriseOps.Api/EnterpriseOps.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
RUN mkdir -p /data
ENV ASPNETCORE_URLS=http://+:8080
ENV ConnectionStrings__Default="Data Source=/data/enterprise-ops.db"
EXPOSE 8080
ENTRYPOINT ["dotnet", "EnterpriseOps.Api.dll"]
