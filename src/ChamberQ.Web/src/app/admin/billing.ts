import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { Api, problemMessage } from '../core/api';
import { BillingOverview } from '../core/models';
import { Icon } from '../shell/icon';
import { PlanCard } from '../shell/plan-card';

const STATUS: Record<string, { label: string; tone: string }> = {
  Trialing: { label: 'Free trial', tone: 'brand' }, Active: { label: 'Active', tone: 'ok' }, PastDue: { label: 'Payment due', tone: 'warn' },
  Suspended: { label: 'Suspended', tone: 'danger' }, Cancelled: { label: 'Cancelled', tone: 'danger' },
};

/** The organisation's subscription: plan, usage against limits, invoices and how to pay. */
@Component({
  selector: 'app-admin-billing',
  imports: [DatePipe, DecimalPipe, Icon, PlanCard],
  template: `
    <div class="page-head"><div><h1>Plan and billing</h1><p>Your ChamberQ subscription, usage and invoices.</p></div></div>
    @if (b(); as b) {
      @switch (b.status) {
        @case ('Trialing') { <p class="notice info">Free trial until <b>{{ b.trialEndsAt | date: 'd MMM y' }}</b> ({{ daysLeft() }} days left). Your first invoice is issued then.</p> }
        @case ('PastDue') { <p class="notice warn"><b>Payment due.</b> Pay the open invoice below to keep taking serials. Service pauses 7 days after the due date.</p> }
        @case ('Suspended') { <p class="notice danger"><b>Service paused.</b> Patients can't take new serials. Pay the open invoice and we'll turn it back on straight away.</p> }
        @default {}
      }

      <div class="tiles">
        <div class="tile"><span class="tile-label"><app-icon name="award" [size]="16" /> Plan</span><span class="tile-value tile-text">{{ b.plan.name }}</span>
          <span class="tile-note"><span [class]="'chip ' + status(b.status).tone">{{ status(b.status).label }}</span> · {{ b.cycle === 'Annual' ? 'yearly' : 'monthly' }}</span></div>
        <div class="tile"><span class="tile-label"><app-icon name="stethoscope" [size]="16" /> Doctors</span>
          <span class="tile-value">{{ b.doctorsUsed }}<small>of {{ b.plan.maxDoctors }}</small></span>
          <div class="capacity" aria-hidden="true"><i [style.width.%]="usage(b.doctorsUsed, b.plan.maxDoctors)"></i></div></div>
        <div class="tile"><span class="tile-label"><app-icon name="building" [size]="16" /> Chambers</span>
          <span class="tile-value">{{ b.chambersUsed }}<small>of {{ b.plan.maxChambers }}</small></span>
          <div class="capacity" aria-hidden="true"><i [style.width.%]="usage(b.chambersUsed, b.plan.maxChambers)"></i></div></div>
        <div class="tile"><span class="tile-label"><app-icon name="calendar" [size]="16" /> {{ b.status === 'Trialing' ? 'Trial ends' : 'Renews' }}</span>
          <span class="tile-value tile-text">{{ (b.status === 'Trialing' ? b.trialEndsAt : b.currentPeriodEnd) | date: 'd MMM y' }}</span></div>
      </div>

      <section class="card stack">
        <div class="card-head-row"><div><h2>Change plan</h2><p class="muted small">Takes effect from your next invoice. You can't move to a plan smaller than what you use.</p></div>
          <div class="segmented" role="group" aria-label="Billing cycle">
            <button type="button" [class.active]="cycle() === 'Monthly'" (click)="cycle.set('Monthly')">Monthly</button>
            <button type="button" [class.active]="cycle() === 'Annual'" (click)="cycle.set('Annual')">Yearly · 2 months free</button>
          </div></div>
        <div class="plan-grid">
          @for (p of b.availablePlans; track p.key) {
            <app-plan-card [plan]="p" [cycle]="cycle()" [current]="p.key === b.plan.key && cycle() === b.cycle">
              @if (p.key === b.plan.key && cycle() === b.cycle) { <button type="button" disabled>Current plan</button> }
              @else { <button class="primary" type="button" [disabled]="busy()" (click)="change(p.key)">Switch to {{ p.name }}</button> }
            </app-plan-card>
          }
        </div>
        @if (message()) { <p class="ok-text" role="status">{{ message() }}</p> }
      </section>

      <section class="card stack">
        <h2>Invoices</h2>
        <div class="table-wrap"><table>
          <thead><tr><th>Invoice</th><th>Period</th><th class="num">Amount</th><th>Due</th><th>Status</th></tr></thead>
          <tbody>
            @for (i of b.invoices; track i.id) {
              <tr><td><b>{{ i.number }}</b><br><span class="small muted">{{ i.plan }} · {{ i.cycle === 'Annual' ? 'yearly' : 'monthly' }}</span></td>
                <td>{{ i.periodStart | date: 'd MMM' }} – {{ i.periodEnd | date: 'd MMM y' }}</td>
                <td class="num">৳{{ i.amountBdt | number }}</td><td>{{ i.dueAt | date: 'd MMM y' }}</td>
                <td>@if (i.status === 'Paid') { <span class="chip ok">Paid {{ i.paidAt | date: 'd MMM' }}</span> }
                  @else if (i.status === 'Open') { <span class="chip warn">Open</span> } @else { <span class="chip">Void</span> }</td></tr>
            } @empty { <tr><td colspan="5" class="muted">No invoices yet.</td></tr> }
          </tbody>
        </table></div>
        <div class="notice plain"><b>How to pay</b><br>{{ b.paymentInstructions }}</div>
      </section>
    }
    @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
  `,
})
export class AdminBillingPage implements OnInit {
  private readonly api = inject(Api);
  readonly b = signal<BillingOverview | null>(null);
  readonly cycle = signal<'Monthly' | 'Annual'>('Monthly');
  readonly busy = signal(false);
  readonly message = signal<string | null>(null);
  readonly error = signal<string | null>(null);
  readonly daysLeft = computed(() => {
    const end = this.b()?.trialEndsAt;
    return end ? Math.max(0, Math.ceil((new Date(end).getTime() - Date.now()) / 86_400_000)) : 0;
  });

  status = (s: string) => STATUS[s] ?? { label: s, tone: '' };
  usage = (used: number, max: number) => Math.min(100, (100 * used) / Math.max(1, max));

  async ngOnInit() {
    await this.load();
    this.cycle.set(this.b()?.cycle ?? 'Monthly');
  }

  async change(planKey: string) {
    this.busy.set(true);
    this.error.set(null);
    this.message.set(null);
    try {
      await this.api.changePlan(planKey, this.cycle());
      await this.load();
      this.message.set(`You're now on ${this.b()?.plan.name}.`);
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  private async load() {
    try { this.b.set(await this.api.billing()); } catch (e) { this.error.set(problemMessage(e)); }
  }
}
