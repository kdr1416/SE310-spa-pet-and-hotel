#!/usr/bin/env bash
# Generates the demo data on local PostgreSQL, then copies it into a NEW database on the server in an env file.
# Existing databases are never touched: both steps stop when the name is already taken.
#
#   PETSPA_TEST_POSTGRES must point at a loopback server (see backend/README.md).
#   scripts/demo-data.sh <database> <now> [env-file]
#   scripts/demo-data.sh petspa_demo_2912 2026-12-29T14:30:00+07:00 .env
#
# <now> must fall inside a shift; visits "in progress" are frozen at that moment.
# The three seeded passwords come from SeedData__* in the env file. Without an env file nothing leaves this machine.
set -euo pipefail
cd "$(dirname "$0")/.."
database=$1 now=$2 env_file=${3:-}

# Prints shell exports; callers eval it so that no secret reaches the terminal or the process list.
exports() {
    python - "$@" <<'PY'
import os, re, shlex, sys
mode, path = sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else ""
values = dict(os.environ)
if path:
    for line in open(path, encoding="utf-8-sig"):
        key, found, value = line.strip().partition("=")
        if found and not key.startswith("#"):
            values[key.strip()] = value.strip().strip("'\"") if value.count('"') < 3 else value.strip().strip("'")
if mode == "passwords":
    result = {k: v for k, v in values.items() if re.fullmatch(r"SeedData__\w+Password", k)}
else:
    raw = values["PETSPA_TEST_POSTGRES" if mode == "local" else "ConnectionStrings__MigrationConnection"]
    parts = {k.strip().lower(): v.strip().strip('"') for k, _, v in (p.partition("=") for p in raw.split(";")) if k.strip()}
    names = {"host": "PGHOST", "port": "PGPORT", "username": "PGUSER", "password": "PGPASSWORD", "database": "PGDATABASE"}
    result = {names[k]: v for k, v in parts.items() if k in names}
    if mode == "target" and result["PGHOST"] not in ("localhost", "127.0.0.1", "::1"):
        result["PGSSLMODE"] = "require"
for key, value in result.items():
    print(f"export {key}={shlex.quote(value)}")
PY
}

if [[ -n $env_file ]]; then eval "$(exports passwords "$env_file")"; fi
export Logging__LogLevel__Default=Warning
PETSPA_DEMO_DATABASE=$database PETSPA_DEMO_NOW=$now dotnet test tests/PetSpa.Tests --nologo -v q \
    --filter "FullyQualifiedName~DemoDataGenerator" --logger "console;verbosity=detailed" | grep -E "Đơn:|Khách |Passed:|Failed:|<= \{|Assert"
[[ -n $env_file ]] || exit 0

dump=$(mktemp)
trap 'rm -f "$dump"' EXIT
(eval "$(exports local)"; pg_dump --no-owner --no-privileges --dbname "$database" --file "$dump")
(
    eval "$(exports target "$env_file")"
    echo "Target: ${PGHOST%%.*} / $database"
    psql -X -q -v ON_ERROR_STOP=1 -c "CREATE DATABASE \"$database\""
    psql -X -q -v ON_ERROR_STOP=1 --single-transaction --dbname "$database" --file "$dump" > /dev/null
    psql -X -At --dbname "$database" -c "SELECT 'Copied bookings: ' || count(*) FROM don_dat_lich"
)
