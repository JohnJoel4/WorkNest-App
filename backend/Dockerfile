# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend/global.json backend/Directory.Build.props backend/WorkNest.slnx ./backend/
COPY backend/src/WorkNest.Domain/*.csproj ./backend/src/WorkNest.Domain/
COPY backend/src/WorkNest.Application/*.csproj ./backend/src/WorkNest.Application/
COPY backend/src/WorkNest.Infrastructure/*.csproj ./backend/src/WorkNest.Infrastructure/
COPY backend/src/WorkNest.Api/*.csproj ./backend/src/WorkNest.Api/
RUN dotnet restore backend/src/WorkNest.Api/WorkNest.Api.csproj
COPY backend/.editorconfig ./backend/
COPY backend/src ./backend/src
RUN dotnet publish backend/src/WorkNest.Api/WorkNest.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "WorkNest.Api.dll"]
