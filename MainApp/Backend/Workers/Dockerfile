FROM mcr.microsoft.com/dotnet/runtime:10.0 AS base
WORKDIR /app

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["MainApp/Backend/Workers/Workers.csproj", "MainApp/Backend/Workers/"]
COPY ["MainApp/Backend/Application/Application.csproj", "MainApp/Backend/Application/"]
COPY ["MainApp/Backend/Domain/Domain.csproj", "MainApp/Backend/Domain/"]
COPY ["MainApp/Backend/Infrastructure/Infrastructure.csproj", "MainApp/Backend/Infrastructure/"]
RUN dotnet restore "MainApp/Backend/Workers/Workers.csproj"
COPY MainApp/Backend/. MainApp/Backend/
WORKDIR "/src/MainApp/Backend/Workers"
RUN dotnet build "Workers.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "Workers.csproj" -c Release -o /app/publish

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV DOTNET_ENVIRONMENT=Production

ENTRYPOINT ["dotnet", "Workers.dll"]
