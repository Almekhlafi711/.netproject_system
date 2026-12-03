# syntax=docker/dockerfile:1
# ============================================================================
# صورة محاكي أنظمة الشركة (F0.2، ADR-0004): يقوم مقام الـ ERP في التطوير والعرض، ملتزماً بعقد التكامل v1.
# سياق البناء: جذر المستودع (انظر .dockerignore). المفتاح من متغير البيئة ApiKey. البيانات في الذاكرة وتبدأ من جديد مع كل تشغيل.
# ============================================================================
ARG DOTNET_VERSION=10.0

FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
WORKDIR /src
COPY . .
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages \
    dotnet publish backend/src/Tools/SmartRep.CompanySimulator/SmartRep.CompanySimulator.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS runtime
WORKDIR /app
COPY --from=build --chown=root:root /app .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app

HEALTHCHECK --interval=10s --timeout=5s --start-period=30s --retries=5 \
    CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /openapi/v1.json HTTP/1.1\\r\\nHost: localhost\\r\\nConnection: close\\r\\n\\r\\n' >&3 && head -n1 <&3 | grep -q ' 200 '"]

ENTRYPOINT ["dotnet", "SmartRep.CompanySimulator.dll"]
