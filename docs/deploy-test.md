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

## 4. Create the secrets (on your computer)

Run this in a terminal on **your own computer**, from the repository folder. Neon and Render have no part in this
step. Put your Neon connection string from step 2 and a contact email in the command:

```bash
cd ~/Projects/R\&D/chamberq
scripts/render-secrets.sh 'Host=...;Database=neondb;Username=...;Password=...;SSL Mode=Require' you@example.com
```

It writes two files to `~/chamberq-render-secrets/`, outside the repository and readable by you only:

| File | What it is | Where it goes |
| --- | --- | --- |
| `render.env` | All 13 settings: database, sign-in code key, push keys, certificate password, test-mode switches | Render → Environment → **Add from .env** |
| `dataprotection.pem` | Certificate and encrypted key that protect the cookie keys stored in the database | Render → **Secret Files** |

It's a text (PEM) file because Render's secret files are entered as text. Never commit either file. If you lose
them, run the script again (delete the folder first) and replace both on Render; everyone is simply signed out.

If you ran the app locally against Neon for demo data (step 3), clear the cookie key it saved **unencrypted**:
in Neon, open **SQL Editor** and run `DELETE FROM data_protection_keys;`. Render then creates a new encrypted one.

## 5. Create the web service (Render)

Everything here happens in the Render website.

1. Sign in at **dashboard.render.com** → **+ New** → **Web Service** → **Git Provider: GitHub** → allow access to the
   ChamberQ repository → select it → **Connect**.
2. Fill in the form:

   | Field | Value |
   | --- | --- |
   | Name | `chamberq-test` (becomes `chamberq-test.onrender.com` if free) |
   | Language | **Docker** (Render finds the `Dockerfile` in the repository root) |
   | Branch | `main` |
   | Region | **Singapore** |
   | Root Directory, Dockerfile Path | leave empty |
   | Instance Type | **Free** |

3. **Environment Variables** → **Add from .env** → open `~/chamberq-render-secrets/render.env`
   (`cat ~/chamberq-render-secrets/render.env`), paste the whole file → **Add variables**. You should see 13 rows.
   What the less obvious ones do:
   - `ASPNETCORE_ENVIRONMENT=Staging`: production-like security, but allows the test settings below.
   - `Worker__InProcess=true`: runs the background jobs inside the web service (the free plan has no worker).
   - `Sms__LogMessagesForTesting=true`: sign-in codes go to the Render log (see the warning at the top).
   - `ReverseProxy__KnownNetworks__0/1`: trust Render's proxy for the visitor's address and for HTTPS. Safe here
     because a Render container can only be reached through that proxy; without them the page redirects in a loop.
   - `AllowedHosts=*`: only for the first deploy; narrowed in step 7.
4. **Advanced** → **Secret Files** → **+ Add Secret File** → Filename `dataprotection.pem` → Contents: paste the whole
   of `~/chamberq-render-secrets/dataprotection.pem` (`cat` it; include the `-----BEGIN` and `-----END` lines) →
   **Save**. Render mounts it at `/etc/secrets/dataprotection.pem`.
5. Still under **Advanced**: **Health Check Path** `/health/ready`. Leave Auto-Deploy on.
6. **Deploy Web Service.** The first build takes about 5–10 minutes. When the log shows
   `Now listening on: http://[::]:8080` and the status says **Live**, open the `https://….onrender.com` address at
   the top of the page.
7. **Environment** → edit `AllowedHosts` → your host name without `https://`, e.g. `chamberq-test.onrender.com` →
   **Save, rebuild, and deploy**.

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
| Deploy fails with `Set DataProtection:CertificatePath`, or a certificate/PEM error | The secret file is missing, its name isn't `dataprotection.pem`, or part of it was cut off when pasting (it must include the `BEGIN`/`END` lines of both blocks) |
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
