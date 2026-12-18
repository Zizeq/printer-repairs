# Stage 1: Build and publish using the full .NET SDK image
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy only .csproj files first for layer caching and strict inter-service isolation
COPY ["PrinterRepair.Repair.Domain/PrinterRepair.BAH.Domain.csproj", "PrinterRepair.Repair.Domain/"]
COPY ["PrinterRepair.Repair.Application/PrinterRepair.BAH.Application.csproj", "PrinterRepair.Repair.Application/"]
COPY ["PrinterRepair.Repair.Infrastructure/PrinterRepair.BAH.Infrastructure.csproj", "PrinterRepair.Repair.Infrastructure/"]
COPY ["PrinterRepair.Repair.Presentation/PrinterRepair.BAH.Presentation.csproj", "PrinterRepair.Repair.Presentation/"]

RUN dotnet restore "PrinterRepair.Repair.Presentation/PrinterRepair.BAH.Presentation.csproj"

# Copy only BAH source directories and publish Release binaries
COPY ["PrinterRepair.Repair.Domain/", "PrinterRepair.Repair.Domain/"]
COPY ["PrinterRepair.Repair.Application/", "PrinterRepair.Repair.Application/"]
COPY ["PrinterRepair.Repair.Infrastructure/", "PrinterRepair.Repair.Infrastructure/"]
COPY ["PrinterRepair.Repair.Presentation/", "PrinterRepair.Repair.Presentation/"]

RUN dotnet publish "PrinterRepair.Repair.Presentation/PrinterRepair.BAH.Presentation.csproj" \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false

# Stage 2: Lean ASP.NET Core runtime image without SDK or root privileges
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

EXPOSE 8080
USER $APP_UID

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "PrinterRepair.BAH.Presentation.dll"]
