# ChamberQ

A live patient queue for doctors' chambers. The doctor calls patients in turn. Every waiting patient's phone shows their serial, how many people are ahead of them and an expected call time, and these update after each consultation. The called patient gets a notification. Each patient gets a thank-you when their consultation ends.

- **Requirements:** [docs/requirements.md](docs/requirements.md) (with current status)
- **Architecture:** [docs/architecture.html](docs/architecture.html)
- **Decisions:** [docs/adr/](docs/adr/) (ADR-001 to ADR-014)
- **Free test deployment (Render + Neon):** [docs/deploy-test.md](docs/deploy-test.md)
- **Operations (selling and maintaining it):** [docs/operations.md](docs/operations.md): launch blockers, maintenance calendar, releases, billing runbook
- **Stack:**
  - ASP.NET Core on .NET 10 LTS
  - EF Core with PostgreSQL
  - SignalR
  - Web Push (VAPID)
  - Angular 22 PWA

## Run it locally

You need the .NET 10 SDK, Node 24 (`nvm use 24`) and a local PostgreSQL server (version 16 or later) on port 5432.

### 1. One-time setup

```bash
cd ~/Projects/R\&D/chamberq
./scripts/dev-setup.sh          # creates secrets in .NET user-secrets (hashing key, VAPID keys, demo staff password)
./scripts/create-dev-db.sh      # asks for your PostgreSQL 'postgres' password; creates the 'chamberq' role and database
cd src/ChamberQ.Web && npm ci && cd ../..
```

None of these secrets are written to the repository. To see them, run `dotnet user-secrets list --project src/ChamberQ.Api`.

### 2. Start it

```bash
cd src/ChamberQ.Web && npx ng build && cd ../..   # builds the PWA into the API's wwwroot
dotnet run --project src/ChamberQ.Api               # http://localhost:5080
```

On first start the API:
- runs the database migrations
- seeds a demo organisation, chamber, doctor and assistant
- opens a session starting in 15 minutes, with 4 walk-in patients already in the queue

### 3. Try the whole flow

Open **two browser windows** side by side with separate sign-ins: use two Chrome profiles, or two different browsers. Don't use a private or incognito window for the patient: they block notifications.

| Window | Do this |
| --- | --- |
| Admin (any browser) | Sign in on the **Chamber staff** tab as `admin@chamberq.test` (same password). Add chambers, doctors and assistants; each new account gets a one-time password that must be changed at first sign-in. |
| Doctor (first profile or browser) | Go to http://localhost:5080. Choose **Doctor or assistant**. Sign in as `doctor@chamberq.test` with the password `dev-setup.sh` printed. |
| Patient (second profile or browser) | Go to http://localhost:5080. Enter any Bangladeshi mobile number, for example `01712345678`, and tap **Send code**. The 6-digit code appears in the API terminal as `DEV SMS to …`. Enter your name, then **Take serial**. |
| Patient | Tap **Turn on notifications** and allow them. |
| Doctor | Tap **Start session**, then **Call first patient**. Keep tapping **Call next**. |
| Patient | Under **Find the right doctor**, try typing a health problem (`diabetes`, `back pain`), tapping a category tile, or **Nearest to me**. Open a doctor to see their experience, conditions treated, every chamber they sit at, and **Directions**. |
| ChamberQ operations | Sign in on the staff tab as `platform@chamberq.test` (same password) for the **Platform console**: customers, MRR, invoices, record payment, suspend or reactivate. |
| Anyone signed out | Open http://localhost:5080/pricing, then **Start free trial** to sign up as a solo doctor or a clinic/hospital. |

**What you should see:**
- The patient's "around 7:40 PM · 3 ahead" updates within a second of each tap, without a reload.
- When it's the patient's turn, a full-screen "Please come in now" appears, together with a system notification.
- When the doctor calls the next patient, the previous patient gets a thank-you.

> Push notifications need the production build served by the API (step 2), not `ng serve`, because the service worker is only enabled in production builds. Chrome and Edge allow push on `http://localhost`. On a phone you need HTTPS: see "Test on a phone" below.

### Front-end development with hot reload

```bash
dotnet run --project src/ChamberQ.Api        # terminal 1, port 5080
cd src/ChamberQ.Web && npx ng serve          # terminal 2, http://localhost:4300
```

`ng serve` proxies `/api` and `/hubs` to the API, so cookies and SignalR work the same as in production. Push is off in this mode.

### Test on a phone

Web Push needs HTTPS on any host other than localhost. The simplest way is a tunnel to port 5080, for example `cloudflared tunnel --url http://localhost:5080`. Open the tunnel's HTTPS URL on the phone. On an iPhone, add it to the Home Screen first: iOS only delivers push to installed web apps.

### Tests

```bash
dotnet test        # 130 tests: queue rules, check-in, billing lifecycle, day filter, photo rules, pace learning, expected times, input rules, architecture rules
```

## Project layout

```text
src/ChamberQ.Domain          Queue rules: ConsultationSession aggregate, PacePolicy, events. No dependencies.
src/ChamberQ.Application     Use cases, QueueEtaCalculator, notification policy, access checks
src/ChamberQ.Infrastructure  EF Core and PostgreSQL, outbox, session lock, sign-in codes, SignalR hub, Web Push, jobs
src/ChamberQ.Api             HTTP endpoints, cookies and anti-forgery, security headers, rate limits; serves the PWA
src/ChamberQ.Worker          Outbox and jobs as a separate process (needs ConnectionStrings:Valkey to reach browsers)
src/ChamberQ.Web             Angular PWA: patient, chamber console, sign-in
tests/                       Domain and architecture tests
```

## What this increment includes

Milestone M0 plus the core of M1 (architecture §18):
- **Queue rules:** take a serial, start, pause, resume, close; **Call next** (also ends the current consultation); end the consultation; skip and recall; check-in; walk-ins. All rules live in one aggregate.
- **Check-in policy:** a per-chamber switch, **Call only patients who have arrived**, off by default.
  - When it's on, Call next takes the first patient who has checked in, and patients who haven't are skipped until they arrive.
  - Walk-ins count as arrived.
  - Patients see a "tell the assistant when you arrive" prompt, and the "your turn is near" message asks them to check in.
- **Organisation admin:**
  - A dashboard with live tiles, a 7-day chart of patients seen, a doctors-today table and recent activity.
  - Add chambers, doctors (linked to one or more chambers) and assistants (linked to a doctor at a chamber), and reset staff passwords.
  - Everything is scoped to the admin's own organisation and written to an append-only audit log.
  - New and reset accounts get a random one-time password, shown once. Until it's changed, the server blocks every other API call for that account.
- **Brand and PWA:**
  - A logo whose Q is a clock face (`src/ChamberQ.Web/brand/`); every icon is generated from it, including maskable icons for Android.
  - A complete manifest: id, screenshots for the install dialog, shortcuts, categories.
  - An in-app **Install app** button, a "new version ready, reload" prompt, and an offline banner.
  - iOS home-screen tags; theme colours for light and dark.
  - Inter is self-hosted (the CSP allows no font CDN), and only its Latin subset is precached.
  - The service worker never caches API data.
- **No extra work for doctors or patients:**
  - **Weekly schedules (admin):** sessions open themselves a week ahead. Running the scheduler again never opens a session twice, and a unique database index backs that up.
  - **Forgotten sessions:** a started session that is an hour past its end and idle closes itself. A session that never started is cancelled, and its patients are notified.
  - **Family booking:** patients add family members and take serials for them from one phone.
- **Find the right doctor (patients):**
  - Search by doctor, specialty, chamber, area or **health problem**: "diabetes" finds endocrinology and medicine, "back pain" orthopaedics. The specialty catalogue (19 specialties in 8 categories, with the conditions each treats) lives in `Domain/Scheduling/SpecialtyCatalog.cs`.
  - Category tiles, specialty chips, and filters for day (any day, today, tomorrow, or a date picked up to two weeks ahead, by the chamber's own calendar), doctor's gender, fee and area.
  - **Where the doctor sits:** every card and profile lists each chamber with its address and a **Directions** link (Google Maps). A doctor can sit at several chambers; the patient's own ticket also shows where to go.
  - **Nearest to me:** sorts by distance from the patient. The browser position is rounded to about 1 km on the device, used for that request only, and never stored or logged. With an area or "nearest" chosen, **Take serial** books at that chamber.
  - **Doctor profile:** qualifications, years of experience, fee, languages, BMDC number, about, conditions treated, chambers with distance, and the next two weeks of sessions.
  - Doctors edit their public profile on **Edit profile → Professional profile**. Admins set each chamber's area and map position (**Chambers → Set location**, with **Use my current location**).
- **Subscriptions (selling ChamberQ to doctors and hospitals):**
  - Plans live in configuration (`Billing:Plans`) with defaults in `PlanCatalog`: Solo Doctor (৳1,500/month), Clinic (৳6,000) and Hospital (৳18,000); yearly is ten months' price. The prices are proposals to confirm before launch.
  - Public **Pricing** and **Sign-up** pages. Sign-up creates the organisation, the admin account and a 30-day trial; a solo doctor also gets their doctor profile and first chamber, ready to take serials.
  - Plan limits (doctors, chambers) are enforced when adding staff and chambers, and a plan can't be changed to one smaller than current use.
  - An hourly billing run: trial ends → invoice → payment due → 7 days' grace → suspended. A suspended customer's doctors disappear from search and take no new serials; serials already taken are kept.
  - **Plan and billing** page for admins (usage, change plan, invoices, how to pay) and a **Platform console** for the ChamberQ team (customers, MRR, money to collect, record bKash/bank payments, suspend and reactivate). Payments are recorded manually for now; set `Billing:PaymentInstructions` to your account details.
- **CI** (`.github/workflows/ci.yml`): build with warnings as errors, all tests, vulnerable-package check, a check that migrations match the model, the PWA production build, and npm audit.
- **Reports and business analytics (admin):**
  - **Activity history:** every queue action (booked, arrived, called, ended, skipped, paused) is recorded with who did it, in the same database save as the action.
  - **Reports:** for any period (today, 7, 30 or 90 days, this month, or custom), filtered by doctor or chamber.
    - Figures: patients seen, no-show rate, median and 90th-percentile waits and consultations, how late sessions start, and new vs returning patients.
    - Charts: patients seen per day, and the busiest hours.
    - Tables: booking channels, doctor performance and chamber capacity used.
  - **Sessions:** a list that opens to each patient's times and the session's full activity timeline.
  - **Patients:** a searchable list that opens to a patient's visit history.
  - **CSV export** for daily figures, doctors, chambers, sessions and patients. The files open correctly in Excel, and their cells can't run as spreadsheet formulas.
  - **Privacy:** an admin sees only patients who visited their own organisation, phone numbers are masked, and every patient view and export is written to the audit log.
  - **Demo data:** in Development, a 30-day demo history is seeded so the reports have data. Turn it off with `Seed:DemoHistory=false`.
- **Navbar and account:**
  - A notification bell with an unread count; new notifications arrive live.
  - An avatar (photo, or initials) that opens a menu: **Edit profile** (name and photo), **Change password** (staff only, since patients sign in with a code), **Sign out**.
- **Concurrency:**
  - Commands on a session run under a row lock.
  - A request from an outdated screen is rejected with 409.
  - Database indexes guarantee that only one patient is called at a time and that each patient holds at most one serial per session.
- **Live updates:**
  - Expected times are learned from the doctor's actual pace, with an outlier clamp.
  - Screens update through SignalR on every event and every 60 seconds.
- **Notifications** for serial confirmed, session started, your turn is near, called, on a break, and thank you:
  - delivered in the app and by Web Push
  - "called" escalates to SMS when it isn't acknowledged within 60 seconds
- **Transactional outbox:** a crash cannot lose a notification, and a retry cannot send it twice.
- **Security:**
  - Same-origin HttpOnly cookies and an anti-forgery check on every state-changing API request
  - Strict CSP and security headers
  - Rate limits on sign-in
  - One-time codes stored only as HMACs
  - Resource-level authorization that answers 404, so ids can't be probed
  - Anonymous group broadcasts
  - Push endpoints restricted to known push services (blocks server-side request forgery)

## Production configuration

- **Behind a reverse proxy or load balancer**, list it in `ReverseProxy:KnownProxies` (IP addresses) or `ReverseProxy:KnownNetworks` (CIDR ranges). Only then are its `X-Forwarded-For`/`X-Forwarded-Proto` headers trusted. Without this, every visitor appears to come from the proxy's address, so one person can use up the sign-in rate limits for everyone.
- **Set `AllowedHosts`** to your domain (for example `app.chamberq.com.bd`) instead of `*`, so requests for other host names are refused.

Outside Development the API refuses to start unless `DataProtection:CertificatePath` (and `DataProtection:CertificatePassword` if needed) points to a PKCS#12 certificate. That certificate encrypts the cookie-encryption keys stored in PostgreSQL. In Development they are stored unencrypted, and the API logs a warning saying so.

## Deferred, by milestone

| Item | Milestone |
| --- | --- |
| Integration tests with Testcontainers; Playwright end-to-end tests; CodeQL, Trivy and ZAP in the CI pipeline | M1 (needs Docker running) |
| `Idempotency-Key` handling on POST commands | M1 |
| PostgreSQL LISTEN/NOTIFY to wake the outbox (now polls every 250 ms) | M1 |
| TypeScript client generated from OpenAPI (models are hand-written in `core/models.ts` for now) | M1 |
| Real SMS gateway adapter (development logs messages instead) | M2 |
| "Your time changed by 15+ minutes" push; iOS install guide screen | M2 |
| Staff two-factor sign-in (TOTP) and organisation SSO; switching between organisations | M3 |
| PostgreSQL row-level security; application-level encryption of phone numbers and names | M3 |
| Deactivating staff; patient data export and erasure; Bangla | M3 |
| Online payment gateway (SSLCommerz or bKash) with automatic receipts; enforcing the monthly SMS quota; email verification at sign-up | M2 |
| Map picker for chamber locations (now typed in or taken from the admin's device) | M2 |
| .NET Aspire AppHost, Terraform, load and resilience tests | M4 |
