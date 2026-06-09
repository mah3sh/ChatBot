FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY ["src/ChatBot.API/ChatBot.API.csproj", "src/ChatBot.API/"]
COPY ["src/ChatBot.Application/ChatBot.Application.csproj", "src/ChatBot.Application/"]
COPY ["src/ChatBot.Domain/ChatBot.Domain.csproj", "src/ChatBot.Domain/"]
COPY ["src/ChatBot.Infrastructure/ChatBot.Infrastructure.csproj", "src/ChatBot.Infrastructure/"]
RUN dotnet restore "src/ChatBot.API/ChatBot.API.csproj"
COPY . .
RUN dotnet publish "src/ChatBot.API/ChatBot.API.csproj" -c Release -o /app/publish

FROM base AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "ChatBot.API.dll"]
