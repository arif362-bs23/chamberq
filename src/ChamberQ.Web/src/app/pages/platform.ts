import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, ElementRef, OnInit, computed, inject, signal, viewChild } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, problemMessage } from '../core/api';
import { PlatformInvoiceRow, PlatformOverview, TenantRow } from '../core/models';
import { Icon } from '../shell/icon';

const TONE: Record<string, string> = { Trialing: 'brand', Active: 'ok', PastDue: 'warn', Suspended: 'danger', Cancelled: 'danger' };
const LABEL: Record<string, string> = { Trialing: 'Trial', Active: 'Active', PastDue: 'Payment due', Suspended: 'Suspended', Cancelled: 'Cancelled', None: 'No plan' };

/**
 * The ChamberQ operator's console: every customer's plan and status, recurring revenue, invoices to
 * collect, payments received and suspensions. Platform admins belong to no organisation.
 */
@Component({
  selector: 'app-platform',
  imports: [DatePipe, DecimalPipe, FormsModule, Icon],
  template: `
    <div class="page-head">
      <div><h1>Platform console</h1><p>Customers, subscriptions and payments across ChamberQ.</p></div>
      <button type="button" [disabled]="busy()" (click)="runBilling()"><app-icon name="refresh" [size]="16" /> Run billing now</button>
    </div>
    @if (o(); as o) {
      <div class="tiles">
        <div class="tile"><span class="tile-label"><app-icon name="building" [size]="16" /> Customers</span><span class="tile-value">{{ o.customers }}</span>
          <span class="tile-note">{{ o.active }} active · {{ o.trialing }} on trial</span></div>
        <div class="tile"><span class="tile-label"><app-icon name="wallet" [size]="16" /> Monthly recurring revenue</span>
          <span class="tile-value">৳{{ o.monthlyRecurringRevenueBdt | number }}</span><span class="tile-note">Paying customers, yearly plans counted per month</span></div>
        <div class="tile"><span class="tile-label"><app-icon name="clock" [size]="16" /> To collect</span>
          <span class="tile-value">৳{{ o.openInvoicesBdt | number }}</span><span class="tile-note">{{ o.pastDue }} payment due · {{ o.suspended }} suspended</span></div>
        <div class="tile"><span class="tile-label"><app-icon name="activity" [size]="16" /> Serials, last 30 days</span>
          <span class="tile-value">{{ o.serialsLast30Days | number }}</span><span class="tile-note">Across all customers</span></div>
      </div>

      <section class="card stack">
        <div class="card-head-row"><h2>Customers</h2>
          <input type="search" class="compact" aria-label="Filter customers" placeholder="Filter by name, plan or status" [value]="filter()" (input)="filter.set($any($event.target).value)"></div>
        <div class="table-wrap"><table>
          <thead><tr><th>Customer</th><th>Plan</th><th>Status</th><th class="num">Doctors</th><th class="num">Chambers</th><th class="num">Serials (30d)</th>
            <th class="num">Value / month</th><th class="num">Open</th><th></th></tr></thead>
          <tbody>
            @for (t of tenants(); track t.organizationId) {
              <tr>
                <td><b>{{ t.name }}</b><br><span class="small muted">{{ t.kind === 'Doctor' ? 'Solo doctor' : 'Clinic / hospital' }} · since {{ t.since | date: 'MMM y' }}</span></td>
                <td>{{ t.plan }}<br><span class="small muted">{{ t.cycle === 'Annual' ? 'yearly' : 'monthly' }}</span></td>
                <td><span [class]="'chip ' + tone(t.status)">{{ label(t.status) }}</span>
                  @if (t.status === 'Trialing' && t.trialEndsAt) { <br><span class="small muted">ends {{ t.trialEndsAt | date: 'd MMM' }}</span> }
                  @else if (t.currentPeriodEnd) { <br><span class="small muted">renews {{ t.currentPeriodEnd | date: 'd MMM' }}</span> }</td>
                <td class="num">{{ t.doctors }}</td><td class="num">{{ t.chambers }}</td><td class="num">{{ t.serialsLast30Days | number }}</td>
                <td class="num">৳{{ t.monthlyValueBdt | number }}</td>
                <td class="num">{{ t.openInvoicesBdt ? '৳' + (t.openInvoicesBdt | number) : '—' }}</td>
                <td class="row-actions">
                  @if (t.status === 'Suspended') { <button class="link" type="button" (click)="setStatus(t, 'Reactivate')">Reactivate</button> }
                  @else if (t.status !== 'None') { <button class="link danger-text" type="button" (click)="setStatus(t, 'Suspend')">Suspend</button> }
                </td>
              </tr>
            } @empty { <tr><td colspan="9" class="muted">No customers match.</td></tr> }
          </tbody>
        </table></div>
      </section>

      <section class="card stack">
        <div class="card-head-row"><h2>Invoices</h2>
          <div class="segmented three" role="group" aria-label="Invoice status">
            @for (s of ['Open', 'Paid', 'All']; track s) { <button type="button" [class.active]="invoiceStatus() === s" (click)="loadInvoices(s)">{{ s }}</button> }
          </div></div>
        <div class="table-wrap"><table>
          <thead><tr><th>Invoice</th><th>Customer</th><th>Period</th><th class="num">Amount</th><th>Due</th><th>Status</th><th></th></tr></thead>
          <tbody>
            @for (r of invoices(); track r.invoice.id) {
              <tr>
                <td><b>{{ r.invoice.number }}</b><br><span class="small muted">{{ r.invoice.plan }}</span></td>
                <td>{{ r.organization }}</td>
                <td>{{ r.invoice.periodStart | date: 'd MMM' }} – {{ r.invoice.periodEnd | date: 'd MMM y' }}</td>
                <td class="num">৳{{ r.invoice.amountBdt | number }}</td>
                <td>{{ r.invoice.dueAt | date: 'd MMM y' }}</td>
                <td>@if (r.invoice.status === 'Paid') { <span class="chip ok">Paid</span><br><span class="small muted">{{ r.invoice.paymentReference }}</span> }
                  @else { <span [class]="'chip ' + (overdue(r) ? 'danger' : 'warn')">{{ overdue(r) ? 'Overdue' : r.invoice.status }}</span> }</td>
                <td class="row-actions">@if (r.invoice.status === 'Open') { <button class="link" type="button" (click)="openPayment(r)">Record payment</button> }</td>
              </tr>
            } @empty { <tr><td colspan="7" class="muted">No invoices.</td></tr> }
          </tbody>
        </table></div>
      </section>
    }
    @if (message()) { <p class="ok-text" role="status">{{ message() }}</p> }
    @if (error()) { <p class="error" role="alert">{{ error() }}</p> }

    <dialog #payDialog aria-labelledby="pay-title">
      <form class="dialog-body" (ngSubmit)="recordPayment()">
        <div class="dialog-head"><h2 id="pay-title">Record payment</h2>
          <button class="ghost" type="button" (click)="payDialog.close()" aria-label="Close"><app-icon name="x" [size]="18" /></button></div>
        @if (paying(); as r) {
          <p>{{ r.organization }} · <b>{{ r.invoice.number }}</b> · ৳{{ r.invoice.amountBdt | number }}</p>
          <div class="field"><label for="pay-ref">Payment reference</label>
            <input id="pay-ref" name="ref" [(ngModel)]="reference" maxlength="100" placeholder="bKash TrxID or bank reference" required>
            <span class="hint">Marks the invoice paid and reactivates the customer if they were paused.</span></div>
        }
        <div class="dialog-actions"><button type="button" (click)="payDialog.close()">Cancel</button><button class="primary" type="submit" [disabled]="busy()">Mark as paid</button></div>
      </form>
    </dialog>
  `,
})
export class PlatformPage implements OnInit {
  private readonly api = inject(Api);
  private readonly payDialog = viewChild.required<ElementRef<HTMLDialogElement>>('payDialog');
  readonly o = signal<PlatformOverview | null>(null);
  readonly invoices = signal<PlatformInvoiceRow[]>([]);
  readonly invoiceStatus = signal('Open');
  readonly filter = signal('');
  readonly paying = signal<PlatformInvoiceRow | null>(null);
  readonly busy = signal(false);
  readonly message = signal<string | null>(null);
  readonly error = signal<string | null>(null);
  readonly tenants = computed(() => {
    const q = this.filter().trim().toLowerCase();
    const all = this.o()?.tenants ?? [];
    return q ? all.filter((t) => `${t.name} ${t.plan} ${this.label(t.status)}`.toLowerCase().includes(q)) : all;
  });
  reference = '';

  tone = (s: string) => TONE[s] ?? '';
  label = (s: string) => LABEL[s] ?? s;
  overdue = (r: PlatformInvoiceRow) => r.invoice.status === 'Open' && new Date(r.invoice.dueAt).getTime() < Date.now();

  async ngOnInit() { await Promise.all([this.load(), this.loadInvoices('Open')]); }

  async loadInvoices(status: string) {
    this.invoiceStatus.set(status);
    try { this.invoices.set(await this.api.platformInvoices(status === 'All' ? '' : status)); } catch (e) { this.error.set(problemMessage(e)); }
  }

  openPayment(r: PlatformInvoiceRow) {
    this.paying.set(r);
    this.reference = '';
    this.payDialog().nativeElement.showModal();
  }

  async recordPayment() {
    const r = this.paying();
    if (!r) return;
    await this.run(async () => {
      await this.api.recordPayment(r.invoice.id, this.reference.trim());
      this.payDialog().nativeElement.close();
      return `Recorded payment for ${r.invoice.number}.`;
    });
  }

  setStatus(t: TenantRow, action: 'Suspend' | 'Reactivate') {
    return this.run(async () => {
      await this.api.setTenantStatus(t.organizationId, action);
      return `${t.name} ${action === 'Suspend' ? 'suspended' : 'reactivated'}.`;
    });
  }

  runBilling() {
    return this.run(async () => `Billing run finished: ${(await this.api.runBilling()).changes} changes.`);
  }

  private async run(action: () => Promise<string>) {
    this.busy.set(true);
    this.error.set(null);
    this.message.set(null);
    try {
      this.message.set(await action());
      await Promise.all([this.load(), this.loadInvoices(this.invoiceStatus())]);
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  private async load() {
    try { this.o.set(await this.api.platformOverview()); } catch (e) { this.error.set(problemMessage(e)); }
  }
}
