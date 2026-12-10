# ChamberQ requirements

A live patient queue for doctors' chambers, sold on subscription to doctors, clinics and hospitals.

- **Sources:** architecture §1 (problem and requirements), §2 (quality attributes and SLOs) and §12 (security and privacy) in [architecture.html](architecture.html), plus features added since.
- **Status:** checked against the code on 4 December 2026.
- **Status key:** **Done** = built and tested · **Partial** = built with a gap noted · **Planned** = milestone shown (see the README's deferred list).

## 1. Problem

Patients wait at chambers for hours without knowing when they will be called. ChamberQ gives every waiting
patient a live, honest expected time and calls them by phone notification when it's their turn.

## 2. Users

| Role | Scope | Sign-in |
| --- | --- | --- |
| Patient (account holder) | Their own and their family's serials, across every organisation | Phone number + one-time code |
| Doctor | Their own sessions at the chambers they're linked to | Email + password (two-factor sign-in planned) |
| Chamber assistant | Sessions of the doctors they assist, at their chamber | Email + password (two-factor sign-in planned) |
| Organisation admin | One organisation: chambers, doctors, schedules, staff, reports, billing | Email + password (two-factor sign-in planned) |
| Platform operator (ChamberQ team) | Customers, invoices, payments, suspensions. Cannot see patient data | Email + password (hardware key planned) |

**Out of scope for v1:** clinical records, prescriptions, billing patients for serials, insurance, and apps in the app stores.

## 3. Functional requirements

### Queue (the core flow)

| ID | Requirement | Priority | Status |
| --- | --- | --- | --- |
| FR-1 | A patient signs in with a phone number and a one-time code, and manages profiles for themselves and family members | must | **Partial**: built, but production needs a real SMS gateway to send the code |
| FR-2 | A patient takes a serial for a published session; an assistant adds walk-in and phone patients | must | **Done** (phone patients are entered through the walk-in form) |
| FR-3 | The doctor or assistant starts, pauses, resumes and closes a session | must | **Done** |
| FR-4 | The doctor calls the next patient (this also ends the current consultation). The called patient is notified in the app and by push; SMS follows if the push isn't acknowledged within 60 s | must | **Done** (SMS needs the production gateway) |
| FR-5 | Every waiting patient sees an expected call time and the number of patients ahead, updated live after each consultation and every 60 s | must | **Done** |
| FR-6 | Each patient receives a thank-you notification when their consultation ends | must | **Done** |
| FR-7 | The assistant can skip, recall, check in, cancel and reprioritise patients (for emergencies); every change is audited | must | **Partial**: reprioritising isn't built yet |
| FR-8 | Per-chamber check-in policy: when on, Call next takes only patients who have arrived; walk-ins count as arrived | should | **Done** |
| FR-9 | A waiting-room TV display showing the serial being called | could | **Planned** |

### Notifications

| ID | Requirement | Priority | Status |
| --- | --- | --- | --- |
| FR-10 | Notifications for serial taken, session started, turn near (2 ahead), called, on a break or cancelled, and thank you | must | **Done** |
| FR-11 | "Your expected time moved by 15 minutes or more" (at most one every 20 minutes) | should | **Planned** (M2) |
| FR-12 | In-app notification bell with an unread count; new notifications arrive live | should | **Done** |
| FR-13 | Guided "Add to Home Screen" for iPhone users so they can receive push | should | **Planned** (M2) |

### Finding a doctor (patients)

| ID | Requirement | Priority | Status |
| --- | --- | --- | --- |
| FR-14 | Search by doctor, specialty, chamber, area or health problem (e.g. "back pain" finds orthopaedics) | should | **Done** |
| FR-15 | Filters for day (any day, today, tomorrow or a picked date), doctor's gender, fee and area; "nearest to me" (position rounded to about 1 km, never stored) | should | **Done** |
| FR-16 | Doctor profile: qualifications, experience, fee, languages, BMDC number, chambers with directions, sessions for the next two weeks | should | **Done** |

### Running an organisation (admin)

| ID | Requirement | Priority | Status |
| --- | --- | --- | --- |
| FR-17 | Manage chambers, doctors and assistants; one-time passwords that must be changed at first sign-in; password resets | must | **Done** |
| FR-18 | Weekly schedules that open sessions automatically a week ahead | must | **Done** |
| FR-19 | Forgotten sessions close or cancel themselves, and patients are told | should | **Done** |
| FR-20 | Reports: patients seen, no-show rate, waits, consultation times, late starts, new vs returning patients, doctor performance, chamber capacity; CSV export | should | **Done** |
| FR-21 | Session and patient history; an append-only audit log of admin actions and patient-data views | must | **Done** |
| FR-22 | Deactivate staff accounts | should | **Planned** (M3) |

### Selling ChamberQ (subscriptions)

| ID | Requirement | Priority | Status |
| --- | --- | --- | --- |
| FR-23 | Public pricing page; plans for solo doctors and for clinics/hospitals, monthly or yearly, set in configuration | must | **Done** (prices to confirm) |
| FR-24 | Self-service sign-up with a 30-day free trial; a solo doctor gets their profile and first chamber ready | must | **Done** |
| FR-25 | Plan limits on doctors and chambers; no downgrade below current use | must | **Done** |
| FR-26 | Billing lifecycle: trial → invoice → 7 days to pay → 7 days' grace → suspended (no new serials or sessions; nothing deleted) → reactivated when paid | must | **Done** |
| FR-27 | Admin billing page: plan, usage, invoices, how to pay, change plan | must | **Done** |
| FR-28 | Platform console: customers, MRR, money to collect, record bKash or bank payments, suspend and reactivate | must | **Done** |
| FR-29 | Monthly SMS allowance per plan enforced | must | **Planned**: advertised, not yet counted |
| FR-30 | Online payment (SSLCommerz or bKash) with automatic receipts | should | **Planned** (M2) |
| FR-31 | Email verification at sign-up | should | **Planned** (M2) |
| FR-32 | Charging for mid-period upgrades | should | **Open decision** |
| FR-33 | VAT and printable invoices | should | **Open decision**: confirm with an accountant |

### Accounts and privacy

| ID | Requirement | Priority | Status |
| --- | --- | --- | --- |
| FR-34 | Edit profile (name, photo); change password (staff) | should | **Done** |
| FR-35 | Two-factor sign-in for staff (TOTP) and organisation single sign-on | must | **Planned** (M3) |
| FR-36 | Patients can export and erase their data | must | **Planned** (M3) |
| FR-37 | English and Bangla | must | **Planned** (M3) |

## 4. Quality requirements

| ID | Attribute | Scenario | Measure |
| --- | --- | --- | --- |
| QA-1 | Performance | The doctor taps Call next in a session with 60 waiting patients | Every open patient screen updates within 2 s (p95) |
| QA-2 | Reliability | The Worker crashes immediately after a patient is called | The notification is still delivered after restart, with no duplicates |
| QA-3 | Consistency | Doctor and assistant both tap Call next within 100 ms | Exactly one patient called; the second request gets 409 with the current state |
| QA-4 | Scalability | 500 patients try to book one popular session in a minute | No overbooking, no duplicate serials, p95 booking under 800 ms |
| QA-5 | Availability | One API replica or the database primary fails in chamber hours | Service back within 60 s; clients reconnect automatically |
| QA-6 | Security | A patient changes an ID in a URL to read someone else's serial | 404, attempt logged, no data returned |
| QA-7 | Privacy | A patient listens to every message for their session | No names, phone numbers or other identifying data of other patients |
| QA-8 | Accuracy | A normal session with 30+ patients | 80% of patients called within ±15 min of the time shown 30 min earlier |
| QA-9 | Modifiability | Adding WhatsApp as a channel | One new adapter class; no change to the domain or existing handlers |
| QA-10 | Usability | A first-time patient on a mid-range Android phone over 3G | Usable in under 3 s; app shell under 300 KB gzipped |

### Service level objectives (rolling 30 days)

| Indicator | Target |
| --- | --- |
| Successful API requests during chamber hours | 99.5% |
| Queue updates reaching connected clients within 2 s | 99% |
| "Called" notifications accepted by the push service or SMS gateway within 5 s | 99% |
| Outbox lag (time to process an event) | p99 under 3 s; alert at 10 s |
| Recovery | Data loss at most 5 minutes (RPO); back in service within 1 hour (RTO) |

### Capacity at launch

200 sessions at once, 40 waiting patients each, about 20,000 live connections, about 8,000 serials a day.

## 5. Security and privacy requirements

- **Standard:** OWASP ASVS level 2.
- **Sign-in:** one-time codes stored hashed, valid for 5 minutes, at most 5 attempts, rate-limited per phone and per IP. The response is the same whether or not a number is registered.
- **Access:**
  - Every record is checked against the user, their organisation and the resource.
  - Asking for something you can't access answers 404.
  - The organisation is always taken from the signed-in user, never from the request.
- **Browser:** same-origin HttpOnly cookies, an anti-forgery check on every change, a strict CSP and security headers.
- **Data:**
  - No clinical data is stored.
  - Phone numbers and names are encrypted at application level (planned, M3).
  - Push messages carry no medical details.
  - Logs mask phone numbers.
- **Abuse:** rate limits on sign-in and sign-up; a per-organisation SMS budget (planned).
- **Verification:**
  - Tests of who can access what, plus dependency audits in CI.
  - OWASP ZAP scans on staging.
  - An external penetration test before go-live and every year after.
- **Compliance:**
  - Meet Bangladesh personal-data-protection requirements; legal review confirms the applicable law before launch.
  - Before any customer signs: terms, privacy policy and a data processing agreement for hospitals.

## 6. Constraints

- .NET 10 LTS, PostgreSQL, Angular PWA. No native apps in v1.
- Prices in Bangladeshi taka. Payments recorded manually until a gateway is connected.
- Push needs HTTPS; on iPhone it needs the app added to the Home Screen.
