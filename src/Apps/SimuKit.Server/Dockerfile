FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG SIMUKIT_VERSION=0.1.0-alpha
WORKDIR /src
COPY . .
RUN dotnet publish src/Apps/SimuKit.Server/SimuKit.Server.csproj -c Release -o /out -p:Version=${SIMUKIT_VERSION}

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
ARG SIMUKIT_VERSION=0.1.0-alpha
ARG SIMUKIT_REVISION=unknown
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_ENVIRONMENT=Production
LABEL org.opencontainers.image.title="SimuKit Server" \
      org.opencontainers.image.version="${SIMUKIT_VERSION}" \
      org.opencontainers.image.revision="${SIMUKIT_REVISION}" \
      org.opencontainers.image.source="https://github.com/SameerOmar/SimuKit" \
      org.opencontainers.image.licenses="Apache-2.0"
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "SimuKit.Server.dll"]
