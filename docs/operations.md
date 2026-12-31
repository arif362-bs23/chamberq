# Running ChamberQ as a subscription product

How to keep ChamberQ healthy once doctors and hospitals pay for it. Covers what must be done before the
first paying customer, the routine maintenance calendar, releases, and billing operations.

Last reviewed: 2 December 2026.

## 1. Before the first paying customer

Each **blocker** stops a paying launch. Each **should** can wait until a pilot customer, but no longer.

| # | Item | Why | Level |
| --- | --- | --- | --- |
| 1 | Put the code under git with a private remote (GitHub), and protect `main` | The repository has no version history, so a disk failure loses everything and CI (`.github/workflows/ci.yml`) never runs | blocker |
| 2 | Connect a real SMS gateway (implement `ISmsSender`; keep `DevSmsSender` for Development only) | Outside Development every SMS fails. Patients sign in with an SMS code, so **no patient can sign in in production**, and "called" SMS escalation doesn't work | blocker |
| 3 | A container image and a deployment (managed PostgreSQL with point-in-time recovery, HTTPS, the API and Worker) | No Dockerfile or infrastructure exists yet. Architecture §14 has the target | blocker |
| 4 | Automated daily database backups, plus a restore actually tested | The RPO is 5 minutes and the RTO 1 hour (architecture §2); an untested backup isn't a backup | blocker |
| 5 | Terms of Service, privacy policy, and a data processing agreement for hospitals | Hospitals will ask for these in procurement. ChamberQ holds patients' names and phone numbers | blocker |
| 5a | Verify doctors before they appear in search: approve each self-signed-up doctor's BMDC registration in the platform console | Sign-up accepts any name and BMDC number, and the doctor is listed straight away. Someone could pose as a real doctor, take bookings, and block the real doctor from signing up with their own number | blocker |
| 5b | Production settings: `ReverseProxy:KnownProxies` or `KnownNetworks` for your load balancer, and `AllowedHosts` set to your domain | Without the proxy setting, per-IP sign-in limits apply to everyone at once. See the README's production configuration | blocker |
| 6 | Enforce each plan's monthly SMS allowance (`SmsPerMonth`) | Plans advertise the limit but nothing counts SMS per organisation. Each SMS costs money, and OTP pumping is a known abuse | should |
| 7 | Email verification at sign-up | Anyone can start unlimited 30-day trials with made-up emails (solo doctors are limited by the BMDC number; clinics aren't) | should |
| 8 | Decide how mid-period upgrades are charged | A plan change takes effect on limits immediately but on price only at the next invoice. An annual customer can upgrade to Hospital and use 50 doctors for the rest of the year at the Solo price | should |
| 9 | Tax and invoice format: VAT, a business identification number and a downloadable or printable invoice | Confirm with an accountant what a software subscription invoice must show in Bangladesh | should |
| 10 | Monitoring and alerts: uptime check on `/health/ready`, error-rate alert, outbox lag | Without them, customers will notice an outage before you do | should |
| 11 | Staff two-factor sign-in | Hospital IT departments commonly require it | should |

Already in place: tenant isolation, plan limits, trial → invoice → grace → suspension, a platform console for
recording payments, an audit log, rate limits on sign-in and sign-up, and the security headers and checks
listed in the README.

## 2. Maintenance calendar

| When | Task | How |
| --- | --- | --- |
| Every change | CI green: build (warnings are errors), all tests, vulnerable-package check, migrations in step with the model, PWA build, npm audit | `.github/workflows/ci.yml` runs on every push and pull request |
| Weekly | Merge dependency updates | Dependabot (`.github/dependabot.yml`) opens grouped PRs for NuGet, npm and GitHub Actions. Merge when CI is green |
| Weekly | Check the platform console: past-due and suspended customers, open invoices | `/platform` |
| Monthly | Patch the runtime: the latest .NET 10 servicing release and Node 24 LTS | Update `global.json` and the `10.0.x` versions in `Directory.Packages.props` together |
| Monthly | Review SMS spend per organisation against plan allowances | Until item 6 is built, compare the SMS rows in `notifications` per tenant against `SmsPerMonth` |
| Quarterly | Restore a backup into a scratch database and run the app against it | Record the time taken against the 1-hour RTO |
| Quarterly | Security pass: OWASP ZAP baseline against staging, review the dependency audit, rotate the VAPID and hashing secrets if staff have left | Architecture §12 and §15 |
| Yearly | Review plan prices and limits | `Billing:Plans` in configuration; no release needed |
| Before November 2028 | Plan the move from .NET 10 to the next LTS release | .NET 10 LTS support ends in November 2028 |

## 3. Releases

- One change per pull request into `main`. CI must pass before merging.
- Database migrations must work with both the old and the new version of the app (expand, then contract): add
  columns as nullable or with defaults first, and drop old columns only in a later release.
- Release notes list customer-visible changes. Tell customers about anything that changes how doctors work
  at least a week before it ships.
- Deploy outside chamber hours (in Bangladesh, mornings before 9 AM are quietest), and watch errors and
  outbox lag for 30 minutes after deploying.

## 4. Billing operations

The billing run executes every hour in the Worker. It can be triggered from the platform console (`POST /api/platform/billing/run`).

| Day | What happens |
| --- | --- |
| 0 | Sign-up starts a 30-day trial of the chosen plan |
| 30 | First invoice issued, due in 7 days; the subscription is **past due** but everything still works |
| 37 + 7 | Still unpaid after 7 days' grace: **suspended**. Doctors leave search and new serials and sessions are refused. Nothing is deleted |
| Paid | Record the payment in the platform console with the bKash or bank reference. The subscription becomes **active** for the invoice's period |
| Period end − 7 | Renewal invoice issued, due on the last day of the period |

- **Recording a payment:** platform console → Invoices → Record payment. Always enter the bKash transaction ID
  or bank reference, which is kept in the audit log.
- **Payment arrangement:** Reactivate the customer. Their open invoices get a fresh due date (today), then the
  usual 7 days' grace.
- **Late payment for a period that has already ended:** the subscription becomes active, and the next run
  issues the renewal invoice with a week to pay rather than suspending the customer again. `BillingRunTests`
  covers this.
- **Prices:** set `Billing:Plans` and `Billing:PaymentInstructions` (your bKash merchant and bank account
  numbers) in production configuration. Existing invoices keep the price they were issued at.
