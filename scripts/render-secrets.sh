#!/usr/bin/env bash
# Creates every secret a test deployment needs (docs/deploy-test.md) in a private folder OUTSIDE the repository:
#   render.env          → paste into Render: Environment → Add from .env
#   dataprotection.pem  → paste into Render: Secret Files (file name: dataprotection.pem)
# Usage: scripts/render-secrets.sh 'Host=...;Database=...;Username=...;Password=...;SSL Mode=Require' you@example.com
set -euo pipefail

connection="${1:-}"
contact="${2:-}"
if [[ "$connection" != Host=* || "$contact" != *@* ]]; then
  echo "Usage: $0 'Host=...;Database=...;Username=...;Password=...;SSL Mode=Require' you@example.com" >&2
  exit 1
fi

root="$(cd "$(dirname "$0")/.." && pwd)"
out="${CHAMBERQ_SECRETS_DIR:-$HOME/chamberq-render-secrets}"
if [[ -e "$out/render.env" ]]; then
  echo "$out/render.env already exists. Delete the folder first to make new secrets." >&2
  exit 1
fi
umask 077 # files readable by you only
mkdir -p "$out"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

hashing_key="$(openssl rand -base64 32)"
cert_password="$(openssl rand -hex 24)"
vapid="$(node "$root/scripts/generate-vapid.mjs")"
vapid_public="$(node -e 'console.log(JSON.parse(process.argv[1]).publicKey)' "$vapid")"
vapid_private="$(node -e 'console.log(JSON.parse(process.argv[1]).privateKey)' "$vapid")"

# Self-signed certificate that encrypts the cookie keys stored in the database; the private key is encrypted.
openssl req -x509 -newkey rsa:2048 -sha256 -days 730 -subj "/CN=ChamberQ test data protection" \
  -passout "pass:$cert_password" -keyout "$tmp/key.pem" -out "$tmp/cert.pem" 2>/dev/null
cat "$tmp/cert.pem" "$tmp/key.pem" > "$out/dataprotection.pem"

cat > "$out/render.env" <<EOF
ASPNETCORE_ENVIRONMENT=Staging
ConnectionStrings__Default=$connection
Security__HashingKey=$hashing_key
Vapid__PublicKey=$vapid_public
Vapid__PrivateKey=$vapid_private
Vapid__Subject=mailto:$contact
DataProtection__CertificatePath=/etc/secrets/dataprotection.pem
DataProtection__CertificatePassword=$cert_password
Worker__InProcess=true
Sms__LogMessagesForTesting=true
ReverseProxy__KnownNetworks__0=0.0.0.0/0
ReverseProxy__KnownNetworks__1=::/0
AllowedHosts=*
EOF

echo "Secrets written to $out (readable by you only):"
echo "  render.env          → Render: Environment → Add from .env → paste the whole file"
echo "  dataprotection.pem  → Render: Secret Files → file name dataprotection.pem → paste the whole file"
echo "Keep the folder private and out of git. Delete it when you take the test copy down."
