# Build stage
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# Copy csproj and restore dependencies
COPY fintechtracker-backend.csproj ./
RUN dotnet restore fintechtracker-backend.csproj

# Copy the rest of the backend source and publish
COPY . ./
RUN dotnet publish fintechtracker-backend.csproj -c Release -o /app/publish /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS final
WORKDIR /app

# Ensure upload directory exists
RUN mkdir -p /app/wwwroot/uploads/avatars

COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV PORT=10000
EXPOSE 10000

# Respect Render's dynamic PORT environment variable while keeping exec for clean SIGTERM handling
ENTRYPOINT ["sh", "-c", "exec env ASPNETCORE_URLS=http://0.0.0.0:${PORT:-10000} dotnet fintechtracker-backend.dll"]
