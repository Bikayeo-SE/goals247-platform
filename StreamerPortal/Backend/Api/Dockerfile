FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["StreamerPortal/Backend/Api/Api.csproj", "StreamerPortal/Backend/Api/"]
COPY ["StreamerPortal/Backend/Application/Application.csproj", "StreamerPortal/Backend/Application/"]
COPY ["StreamerPortal/Backend/Domain/Domain.csproj", "StreamerPortal/Backend/Domain/"]
COPY ["StreamerPortal/Backend/Infrastructure/Infrastructure.csproj", "StreamerPortal/Backend/Infrastructure/"]
RUN dotnet restore "StreamerPortal/Backend/Api/Api.csproj"
COPY StreamerPortal/Backend/ StreamerPortal/Backend/
WORKDIR "/src/StreamerPortal/Backend/Api"
RUN dotnet build "Api.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "Api.csproj" -c Release -o /app/publish

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_URLS=http://+:8080

ENTRYPOINT ["dotnet", "Api.dll"]