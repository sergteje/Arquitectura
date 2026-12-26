# Stage 1: Build
FROM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
WORKDIR /src

# Copy the whole tree so restore can see every referenced project.
COPY . .

# Restore and publish the host (the single entry point).
RUN dotnet restore "Arquitectura.Host/Arquitectura.Host.csproj" -p:CI=true
RUN dotnet publish "Arquitectura.Host/Arquitectura.Host.csproj" -c Release -o /app/publish /p:UseAppHost=false --no-restore

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:11.0.1@sha256:7307feb1b08419ff3d001b9f0280fbc090f5ec31f8de3caddac5b460e9e284a9 AS final
WORKDIR /app

# Install curl for health checks
RUN apt-get update && apt-get install -y curl && rm -rf /var/lib/apt/lists/*

# Create non-root user
RUN groupadd -r arquitectura && useradd -r -g arquitectura arquitectura

# Copy published files
COPY --from=build /app/publish .

# Set ownership
RUN mkdir -p /app/exports /app/private-documents && chmod 700 /app/private-documents && chown -R arquitectura:arquitectura /app

# Switch to non-root user
USER arquitectura

# Expose ports
EXPOSE 8080
EXPOSE 8081

# Health check (the /health endpoint is mapped in Development, which docker-compose sets)
HEALTHCHECK --interval=30s --timeout=10s --start-period=10s --retries=3 \
    CMD curl -f http://localhost:8080/health || exit 1

# Set environment variables
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENV DOTNET_RUNNING_IN_CONTAINER=true
ENV DataTable__Export__OutputDirectory=/app/exports

# Entry point
ENTRYPOINT ["dotnet", "Arquitectura.Host.dll"]
