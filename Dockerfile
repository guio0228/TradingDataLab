FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG PROJECT
WORKDIR /source
COPY . .
RUN dotnet publish "src/${PROJECT}/${PROJECT}.csproj" -c Release -o /app --no-self-contained

FROM mcr.microsoft.com/dotnet/aspnet:10.0
ARG PROJECT
ENV APP_PROJECT=${PROJECT}
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["sh", "-c", "dotnet ${APP_PROJECT}.dll"]

