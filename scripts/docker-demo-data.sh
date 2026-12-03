#!/usr/bin/env bash
# يزرع بيانات العرض (الشركة التجريبية الكاملة) في قاعدة Docker، من الجهاز بأداة SmartRep.DemoData نفسها (F0.2).
# يحتاج: .NET SDK 10، وتشغيل compose (docker compose up -d)، وملف .env (scripts/docker-env.sh).
# آمن للتكرار. للعرض الكامل (بتاريخ سعر الوقود) شغّله على قاعدة جديدة: docker compose down -v ثم up ثم هذا السكربت.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
set -a
# shellcheck disable=SC1091
. "$root/.env"
set +a
: "${SMARTREP_DEMO_PASSWORD:?اضبط SMARTREP_DEMO_PASSWORD في .env}"

key="$SMARTREP_SIMULATOR_API_KEY"
export ConnectionStrings__Database="Server=localhost,${SMARTREP_SQL_PORT:-1433};Database=${SMARTREP_DATABASE:-SmartRep};User Id=sa;Password=$SMARTREP_SQL_PASSWORD;TrustServerCertificate=True"
export Jwt__SigningKey="$SMARTREP_JWT_SIGNING_KEY"
export Seed__AdminPassword="$SMARTREP_ADMIN_PASSWORD"
export Seed__DemoPassword="$SMARTREP_DEMO_PASSWORD"
# الأداة تعمل على الجهاز، فتصل المحاكي من منفذه المنشور لا من اسمه داخل شبكة compose
sim="http://localhost:${SMARTREP_SIMULATOR_PORT:-5201}"
export Erp__BaseUrl="$sim/" Erp__ApiKey="$key"
for system in hr accounting inventory crm sales; do
  export "CompanySystems__${system}__BaseUrl=$sim/$system/v1/" "CompanySystems__${system}__ApiKey=$key"
done

dotnet run --project "$root/backend/src/Tools/SmartRep.DemoData" -c Release
