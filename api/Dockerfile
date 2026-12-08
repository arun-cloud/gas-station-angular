FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY GasStation.slnx ./
COPY src/GasStation.Domain/*.csproj src/GasStation.Domain/
COPY src/GasStation.Application/*.csproj src/GasStation.Application/
COPY src/GasStation.Infrastructure/*.csproj src/GasStation.Infrastructure/
COPY src/GasStation.Api/*.csproj src/GasStation.Api/
COPY tests/GasStation.Tests/*.csproj tests/GasStation.Tests/
RUN dotnet restore
COPY . .
RUN dotnet publish src/GasStation.Api -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "GasStation.Api.dll"]
