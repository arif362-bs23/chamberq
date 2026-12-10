#!/usr/bin/env bash
# Creates the local development secrets in .NET user-secrets (outside the repository).
# Safe to re-run: existing values are kept unless you pass --force.
set -euo pipefail
cd "$(dirname "$0")/.."
API=src/ChamberQ.Api

has() { dotnet user-secrets list --project "$API" 2>/dev/null | grep -q "^$1 = "; }
force=${1:-}

if [[ "$force" == "--force" ]] || ! has "Security:HashingKey"; then
  dotnet user-secrets set "Security:HashingKey" "$(openssl rand -base64 32)" --project "$API" >/dev/null
  echo "✓ Security:HashingKey"
fi

if [[ "$force" == "--force" ]] || ! has "Vapid:PublicKey"; then
  keys=$(node scripts/generate-vapid.mjs)
  dotnet user-secrets set "Vapid:PublicKey" "$(node -e "console.log(JSON.parse(process.argv[1]).publicKey)" "$keys")" --project "$API" >/dev/null
  dotnet user-secrets set "Vapid:PrivateKey" "$(node -e "console.log(JSON.parse(process.argv[1]).privateKey)" "$keys")" --project "$API" >/dev/null
  echo "✓ Vapid key pair"
fi

if [[ "$force" == "--force" ]] || ! has "Seed:StaffPassword"; then
  dotnet user-secrets set "Seed:StaffPassword" "ChamberQ-dev-$(openssl rand -hex 4)" --project "$API" >/dev/null
  echo "✓ Seed:StaffPassword"
fi

echo
echo "Demo staff password (doctor@chamberq.test / assistant@chamberq.test):"
dotnet user-secrets list --project "$API" | sed -n 's/^Seed:StaffPassword = /  /p'
has "ConnectionStrings:Default" || echo "Next: run scripts/create-dev-db.sh to create the database."
