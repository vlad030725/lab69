FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY DataService/DataService.csproj DataService/
RUN dotnet restore DataService/DataService.csproj

COPY DataService/ DataService/
RUN dotnet publish DataService/DataService.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "DataService.dll"]
