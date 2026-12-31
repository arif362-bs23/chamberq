# Deploying a free test copy of ChamberQ

This guide puts ChamberQ on the internet for testing, at no cost:
- **App:** one Docker container on **Render**'s free plan (API, PWA and background jobs together).
- **Database:** PostgreSQL on **Neon**'s free plan.
- **Result:** a public HTTPS address that testers can open on their phones, with push notifications working.

> **For testing only, with made-up data.** Sign-in codes are written to the server log instead of being sent by
> SMS, so anyone who can read the log can sign in as any patient. Never put real patients on this copy.

Free plans change. Check the current limits on each provider's pricing page before you start. At the time of
writing:

| | Render (free web service) | Neon (free plan) |
| --- | --- | --- |
| Limit that matters | Sleeps after about 15 minutes without visits. The next visit waits about a minute while it wakes | The database pauses when idle and resumes on the next query (a second or two) |
| Memory / storage | 512 MB RAM | 0.5 GB storage |
| Pick region | Singapore (closest to Bangladesh) | Singapore (AWS ap-southeast-1) |

Why these two: Render runs a Docker image straight from your Git repository and supports WebSockets (live queue
updates need them). Render's own free PostgreSQL is deleted after 30 days; Neon's is not.

---

## 1. Before you start

You need:
- the code pushed to a **GitHub** (or GitLab) repository; it can be private;
- free accounts on **render.com** and **neon.tech**;
- on your computer: the .NET 10 SDK, Node 24 and `openssl` (all already used for local development).

## 2. Create the database (Neon)

1. In Neon, **Create project** → name `chamberq-test`, PostgreSQL 17 or later, region **Singapore**.
2. Open **Connect**. Turn **Connection pooling off** (use the direct connection: migrations and the app's row locks
   need it). Copy the details.
3. Write them as a .NET connection string (keep it private, it contains the password):

   ```text
   Host=ep-xxxx.ap-southeast-1.aws.neon.tech;Database=neondb;Username=neondb_owner;Password=YOUR_PASSWORD;SSL Mode=Require
   ```

## 3. Create the tables

From the repository folder on your computer, apply the migrations to Neon:

```bash
cd ~/Projects/R\&D/chamberq
dotnet tool restore
ConnectionStrings__Default='Host=...;Database=neondb;Username=...;Password=...;SSL Mode=Require' \
  dotnet ef database update -p src/ChamberQ.Infrastructure -s src/ChamberQ.Infrastructure
```

It ends with `Done.` Run the same command again whenever a new migration is added.

**Optional: demo data.** To get the demo organisation, doctors, a platform admin and 30 days of history (as on your
computer), run the app locally once against Neon in Development mode, wait for `Now listening on`, then press
Ctrl+C without opening it in a browser:

```bash
ConnectionStrings__Default='Host=...;SSL Mode=Require' ASPNETCORE_ENVIRONMENT=Development \
  dotnet run --project src/ChamberQ.Api --no-launch-profile --urls http://localhost:5099
```

The demo accounts (`doctor@chamberq.test`, `admin@chamberq.test`, `platform@chamberq.test`) use the staff password
`scripts/dev-setup.sh` printed. Skip this if you'd rather test sign-up from scratch at `/signup`.

## 4. Create the secrets

Run these on your computer and keep the output somewhere safe (a password manager):

```bash
# Key for hashing sign-in codes (Security__HashingKey)
openssl rand -base64 32

# Push notification keys (Vapid__PublicKey and Vapid__PrivateKey)
node scripts/generate-vapid.mjs

# Certificate that encrypts the cookie keys stored in the database (DataProtection)
openssl req -x509 -newkey rsa:2048 -sha256 -days 730 -nodes -subj "/CN=ChamberQ test data protection" \
  -keyout dp.key -out dp.crt
openssl pkcs12 -export -inkey dp.key -in dp.crt -out dataprotection.pfx -passout pass:CHOOSE_A_PASSWORD
rm dp.key dp.crt
```

`dataprotection.pfx` is uploaded to Render in the next step. Don't commit it (`.gitignore` blocks `*.pfx`).
If you lose it, everyone is simply signed out; nothing else breaks.

## 5. Create the web service (Render)

1. In Render: **New → Web Service** → connect your GitHub account → pick the ChamberQ repository.
2. Settings:
   - **Language/Runtime:** Docker (Render finds the `Dockerfile` in the repository root).
   - **Region:** Singapore. **Instance type:** Free. **Branch:** `main`.
   - **Health check path:** `/health/ready`
3. **Environment variables** (Advanced → Add environment variable). The `__` (two underscores) maps to the `:` in
   the app's settings:

   | Key | Value |
   | --- | --- |
   | `ASPNETCORE_ENVIRONMENT` | `Staging` (production-like security, but allows the test settings below) |
   | `ConnectionStrings__Default` | the Neon connection string from step 2 |
   | `Security__HashingKey` | the `openssl rand -base64 32` output |
   | `Vapid__PublicKey` | from `generate-vapid.mjs` |
   | `Vapid__PrivateKey` | from `generate-vapid.mjs` |
   | `Vapid__Subject` | `mailto:you@example.com` (a contact address for the push services) |
   | `DataProtection__CertificatePath` | `/etc/secrets/dataprotection.pfx` |
   | `DataProtection__CertificatePassword` | the password you chose in step 4 |
   | `Worker__InProcess` | `true` (runs the background jobs inside the web service; the free plan has no separate worker) |
   | `Sms__LogMessagesForTesting` | `true` (sign-in codes go to the Render log; see the warning at the top) |
   | `ReverseProxy__KnownNetworks__0` | `0.0.0.0/0` |
   | `ReverseProxy__KnownNetworks__1` | `::/0` |
   | `AllowedHosts` | `*` for the first deploy; then your address, e.g. `chamberq-test.onrender.com` |

   The two `ReverseProxy` lines tell the app to trust Render's proxy for the visitor's address and for HTTPS.
   That's safe here because a Render container can only be reached through Render's proxy. Without them, the app
   thinks every request is plain HTTP and redirects in a loop.
4. **Secret Files** (same page) → Add secret file → name `dataprotection.pfx` → upload the file from step 4.
   Render mounts it at `/etc/secrets/dataprotection.pfx`.
5. **Create Web Service.** The first build takes about 5–10 minutes. When the log shows `Now listening on: http://[::]:8080`
   and the health check passes, open the `https://….onrender.com` address.
6. Set `AllowedHosts` to that host name (step 3's table) and let it redeploy.

Every push to `main` now redeploys automatically.

## 6. Test it

| Who | Do this |
| --- | --- |
| Clinic or doctor | Open `/pricing` → **Start free trial**, or sign in with a demo account if you seeded one |
| Patient | Open the site on a phone, enter any Bangladeshi mobile number, tap **Send code**. In Render, open **Logs** and search for `DEV SMS` to read the 6-digit code |
| Patient (push) | Tap **Turn on notifications**. On Android/Chrome it works straight away. On iPhone, first **Share → Add to Home Screen** and open ChamberQ from the home-screen icon |
| Doctor | Start the session and **Call next**: the patient's phone should update within a second and show "Please come in now" |

**Keep in mind:** after 15 minutes without visitors the app sleeps. The first visit then takes about a minute, and
background jobs (expected-time ticks, the billing run) don't run while it's asleep. That's fine for testing; a paid
instance doesn't sleep.

## 7. If something goes wrong

| Symptom | Likely cause |
| --- | --- |
| Deploy fails with `Set DataProtection:CertificatePath` | The secret file isn't uploaded, or its name doesn't match `DataProtection__CertificatePath` |
| `Security:HashingKey must be a base64 secret` | The hashing key is missing or was cut off when pasting |
| Health check fails, log shows a database error | Connection string: check the password, `SSL Mode=Require`, and that pooling is off |
| The page keeps redirecting | The two `ReverseProxy__KnownNetworks` variables are missing |
| `400 Bad Request` on every page | `AllowedHosts` doesn't match the address you opened |
| No sign-in code in the log | `Sms__LogMessagesForTesting` isn't `true`, or `ASPNETCORE_ENVIRONMENT` is `Production` (test mode is refused there by design) |
| Push never arrives | Notifications blocked in the browser, a private/incognito window, or on iPhone the app wasn't opened from the home screen |

## 8. Taking it down

Delete the web service in Render and the project in Neon. Both remove all data. Rotate (regenerate) the secrets
before using any of this for a real deployment; a real deployment also needs the launch blockers in
[operations.md](operations.md), starting with a real SMS gateway.
