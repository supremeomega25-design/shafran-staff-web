FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY nuget.config ./
COPY src/Shafran.Web/Shafran.Web.csproj src/Shafran.Web/
RUN dotnet restore src/Shafran.Web/Shafran.Web.csproj
COPY src/ src/
RUN dotnet publish src/Shafran.Web/Shafran.Web.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV TZ=Asia/Tashkent
ENTRYPOINT ["dotnet", "Shafran.Web.dll"]
