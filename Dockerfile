FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY joint-learning-module/Models/Models.csproj Models/
COPY joint-learning-module/Application/Application.csproj Application/
COPY joint-learning-module/Data/Data.csproj Data/
COPY joint-learning-module/joint-learning-module/joint-learning-module.csproj joint-learning-module/
RUN dotnet restore joint-learning-module/joint-learning-module.csproj

COPY joint-learning-module/ ./
RUN dotnet publish joint-learning-module/joint-learning-module.csproj \
    -c Release --no-restore -o /publish -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN apt-get update \
    && apt-get install -y --no-install-recommends poppler-utils \
    && rm -rf /var/lib/apt/lists/* \
    && install -d -o app -g app -m 0700 /app/App_Data/artifacts

COPY --from=build /publish/ ./
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080 8081
ENTRYPOINT ["dotnet", "joint-learning-module.dll"]
