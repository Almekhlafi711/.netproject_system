# syntax=docker/dockerfile:1
# ============================================================================
# صورة خادم SmartRep (F0.2). سياق البناء: جذر المستودع (قواعد المحللات وglobal.json فيه؛ انظر .dockerignore).
#   docker build -f backend/src/Host/SmartRep.Api/Dockerfile -t smartrep/api .
# الإعدادات والأسرار من متغيرات البيئة وقت التشغيل (ConnectionStrings__Database، Jwt__SigningKey، ...)، ولا شيء منها في
# الصورة. التشغيل الكامل مع القاعدة والمحاكي: compose.yaml في جذر المستودع.
# ============================================================================
ARG DOTNET_VERSION=10.0

# ---------- البناء: SDK كامل، يُرمى بعد النشر ----------
FROM mcr.microsoft.com/dotnet/sdk:${DOTNET_VERSION} AS build
WORKDIR /src
COPY . .
# ذاكرة الحزم تبقى بين عمليات البناء (BuildKit)، فلا تُنزَّل الحزم في كل مرة
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages \
    dotnet publish backend/src/Host/SmartRep.Api/SmartRep.Api.csproj -c Release -o /app /p:UseAppHost=false

# ---------- التشغيل: وقت تشغيل ASP.NET فقط، بمستخدم غير root ----------
FROM mcr.microsoft.com/dotnet/aspnet:${DOTNET_VERSION} AS runtime
WORKDIR /app

# المجلدات التي يكتب فيها الخادم: السجلات، والمرفقات (مجلد دائم في compose)، ومفاتيح حماية البيانات
RUN mkdir -p /app/logs /app/App_Data/files /home/app/.aspnet/DataProtection-Keys \
    && chown -R app:app /app/logs /app/App_Data /home/app/.aspnet

COPY --from=build --chown=root:root /app .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app

# الصحة من /health (يفحص القاعدة) دون أدوات إضافية في الصورة: طلب HTTP بسيط عبر bash
HEALTHCHECK --interval=15s --timeout=5s --start-period=90s --retries=5 \
    CMD ["bash", "-c", "exec 3<>/dev/tcp/127.0.0.1/8080 && printf 'GET /health HTTP/1.1\\r\\nHost: localhost\\r\\nConnection: close\\r\\n\\r\\n' >&3 && head -n1 <&3 | grep -q ' 200 '"]

ENTRYPOINT ["dotnet", "SmartRep.Api.dll"]
