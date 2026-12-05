# OPTIONAL — only needed by hosts that build from a Dockerfile (Render, Google Cloud Run, Koyeb).
# Local development does NOT need Docker. Build from the backend folder:
#   docker build -t sportsweek-api backend/
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore Api/SportsWeek.Api.csproj && dotnet publish Api/SportsWeek.Api.csproj -c Release -o /out --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_ENVIRONMENT=Production DOTNET_RUNNING_IN_CONTAINER=true
# The host injects PORT; Program.cs binds to it (http://0.0.0.0:$PORT). Run as the image's non-root user.
USER app
ENTRYPOINT ["dotnet", "SportsWeek.Api.dll"]
