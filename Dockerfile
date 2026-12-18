FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY global.json Directory.Build.props ./
COPY src/ src/
ARG PRIVATE_PUBLISH=true
RUN dotnet publish src/CuidadosFinanceiros.Web -c Release -o /out -p:UseAppHost=false -p:PrivatePublish=$PRIVATE_PUBLISH

FROM build AS script
COPY .config/dotnet-tools.json .config/
RUN dotnet tool restore && ASPNETCORE_ENVIRONMENT=Development ConnectionStrings__DefaultConnection='Host=localhost;Database=design' \
    dotnet ef migrations script --idempotent --configuration Release --no-build \
    --project src/CuidadosFinanceiros.Infrastructure --startup-project src/CuidadosFinanceiros.Web -o /schema.sql

FROM postgres:18 AS local-migrate
COPY --from=script /schema.sql /schema.sql
USER postgres
CMD ["psql","-X","--no-password","-v","ON_ERROR_STOP=1","-f","/schema.sql"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS web
WORKDIR /app
COPY --from=build /out/ ./
RUN mkdir -p /data/keys /data/mail && chown -R app:app /data
ENV ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS=https://+:8443 DataProtection__KeyRingPath=/data/keys
USER app
EXPOSE 8443
ENTRYPOINT ["dotnet","CuidadosFinanceiros.Web.dll"]
