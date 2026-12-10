#!/usr/bin/env bash
# Creates the local PostgreSQL role and database for ChamberQ and stores the connection string in
# .NET user-secrets (never in the repository).
#
# It connects as a PostgreSQL admin user over TCP and asks for that user's password once.
# Override the defaults with environment variables if needed:
#   PGADMIN_USER=postgres  PGHOST=localhost  PGPORT=5432  ./scripts/create-dev-db.sh
set -euo pipefail
cd "$(dirname "$0")/.."

API=src/ChamberQ.Api
ADMIN_USER=${PGADMIN_USER:-postgres}
HOST=${PGHOST:-localhost}
PORT=${PGPORT:-5432}
APP_PASSWORD=$(openssl rand -hex 16)

if [[ -z "${PGPASSWORD:-}" ]]; then
  read -rsp "PostgreSQL password for '$ADMIN_USER' on $HOST:$PORT: " PGPASSWORD
  echo
fi
export PGPASSWORD

admin_psql() { psql -h "$HOST" -p "$PORT" -U "$ADMIN_USER" -d postgres -v ON_ERROR_STOP=1 -q "$@"; }

if ! admin_psql -c "SELECT 1" >/dev/null 2>&1; then
  echo "✗ Could not sign in to PostgreSQL as '$ADMIN_USER'. Check the password, or set PGADMIN_USER to another admin user." >&2
  exit 1
fi

admin_psql <<SQL
DO \$\$
BEGIN
  IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'chamberq') THEN
    CREATE ROLE chamberq LOGIN PASSWORD '$APP_PASSWORD';
  ELSE
    ALTER ROLE chamberq LOGIN PASSWORD '$APP_PASSWORD';
  END IF;
END
\$\$;
SQL

if [[ "$(admin_psql -tAc "SELECT 1 FROM pg_database WHERE datname = 'chamberq'")" != "1" ]]; then
  admin_psql -c "CREATE DATABASE chamberq OWNER chamberq"
fi
unset PGPASSWORD

dotnet user-secrets set "ConnectionStrings:Default" \
  "Host=$HOST;Port=$PORT;Database=chamberq;Username=chamberq;Password=$APP_PASSWORD" --project "$API" >/dev/null
echo "✓ Database 'chamberq' ready on $HOST:$PORT; connection string saved to user-secrets."
