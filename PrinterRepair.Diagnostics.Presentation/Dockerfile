# Stage 1: Build and publish using the full .NET SDK image
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy only .csproj files first for layer caching and strict inter-service isolation
COPY ["PrinterRepair.Diagnostics.Domain/PrinterRepair.Diagnostics.Domain.csproj", "PrinterRepair.Diagnostics.Domain/"]
COPY ["PrinterRepair.Diagnostics.Application/PrinterRepair.Diagnostics.Application.csproj", "PrinterRepair.Diagnostics.Application/"]
COPY ["PrinterRepair.Diagnostics.Infrastructure/PrinterRepair.Diagnostics.Infrastructure.csproj", "PrinterRepair.Diagnostics.Infrastructure/"]
COPY ["PrinterRepair.Diagnostics.Presentation/PrinterRepair.Diagnostics.Presentation.csproj", "PrinterRepair.Diagnostics.Presentation/"]

RUN dotnet restore "PrinterRepair.Diagnostics.Presentation/PrinterRepair.Diagnostics.Presentation.csproj"

# Copy only Diagnostics source directories and publish Release binaries
COPY ["PrinterRepair.Diagnostics.Domain/", "PrinterRepair.Diagnostics.Domain/"]
COPY ["PrinterRepair.Diagnostics.Application/", "PrinterRepair.Diagnostics.Application/"]
COPY ["PrinterRepair.Diagnostics.Infrastructure/", "PrinterRepair.Diagnostics.Infrastructure/"]
COPY ["PrinterRepair.Diagnostics.Presentation/", "PrinterRepair.Diagnostics.Presentation/"]

RUN dotnet publish "PrinterRepair.Diagnostics.Presentation/PrinterRepair.Diagnostics.Presentation.csproj" \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false

# Stage 2: Lean ASP.NET Core runtime image without SDK or root privileges
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

EXPOSE 8080
USER $APP_UID

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "PrinterRepair.Diagnostics.Presentation.dll"]
