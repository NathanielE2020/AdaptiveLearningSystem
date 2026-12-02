# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY AdaptiveLearningSystem.csproj ./
RUN dotnet restore AdaptiveLearningSystem.csproj

COPY . .
RUN dotnet publish AdaptiveLearningSystem.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:10000
EXPOSE 10000

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "AdaptiveLearningSystem.dll"]
