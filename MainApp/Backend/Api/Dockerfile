FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["MainApp/Backend/Api/Api.csproj", "MainApp/Backend/Api/"]
COPY ["MainApp/Backend/Application/Application.csproj", "MainApp/Backend/Application/"]
COPY ["MainApp/Backend/Domain/Domain.csproj", "MainApp/Backend/Domain/"]
COPY ["MainApp/Backend/Infrastructure/Infrastructure.csproj", "MainApp/Backend/Infrastructure/"]
RUN dotnet restore "MainApp/Backend/Api/Api.csproj"
COPY MainApp/Backend/. MainApp/Backend/
WORKDIR "/src/MainApp/Backend/Api"
RUN dotnet build "Api.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "Api.csproj" -c Release -o /app/publish

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_URLS=http://+:8080

ENTRYPOINT ["dotnet", "Api.dll"]