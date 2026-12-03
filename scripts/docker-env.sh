#!/usr/bin/env bash
# ينشئ ملف .env في جذر المستودع بأسرار عشوائية قوية للتشغيل بـ Docker (F0.2). لا يُرفع (.gitignore).
#   ./scripts/docker-env.sh            ينشئه إن لم يوجد
#   ./scripts/docker-env.sh --force    يستبدله (القاعدة القائمة تبقى بكلمة مرور sa القديمة: احذف حجمها أولاً)
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
env_file="$root/.env"

if [[ -f "$env_file" && "${1:-}" != "--force" ]]; then
  echo ".env موجود مسبقاً: $env_file (استخدم --force لاستبداله)" >&2
  exit 1
fi

# أحرف وأرقام فقط: آمنة داخل سلسلة الاتصال وملف .env دون تنصيص
# (يقرأ 2048 بايتاً كاملة ثم يقتطع، فلا يُقطع أنبوب في منتصفه تحت pipefail)
random() {
  local chars
  chars="$(head -c 2048 /dev/urandom | LC_ALL=C tr -dc 'A-Za-z0-9')"
  printf '%s' "${chars:0:$1}"
}

admin_password="Adm-$(random 12)a1"
demo_password="Demo-$(random 12)a1"

umask 077
cat > "$env_file" <<ENV
SMARTREP_SQL_PASSWORD=Sql_$(random 24)_9a
SMARTREP_JWT_SIGNING_KEY=$(random 64)
SMARTREP_ADMIN_PASSWORD=$admin_password
SMARTREP_SIMULATOR_API_KEY=$(random 32)
SMARTREP_DEMO_PASSWORD=$demo_password
ENV

echo "أُنشئ $env_file"
echo "  admin : $admin_password"
echo "  المستخدمون التجريبيون (بعد scripts/docker-demo-data.sh): $demo_password"
echo "التشغيل: docker compose up -d --build"
