import { Component, OnInit, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from '../core/api';
import { PlanView } from '../core/models';
import { Icon } from '../shell/icon';
import { PlanCard } from '../shell/plan-card';

/** Public pricing: plans for solo doctors and for clinics/hospitals, monthly or yearly. */
@Component({
  selector: 'app-pricing',
  imports: [RouterLink, Icon, PlanCard],
  template: `
    <section class="pricing">
      <div class="pricing-head">
        <p class="eyebrow">Pricing</p>
        <h1>Simple plans for chambers of every size</h1>
        <p class="lede">Every plan starts with a <b>30-day free trial</b>. No card needed. Patients always use ChamberQ free.</p>
        <div class="segmented" role="group" aria-label="Billing cycle">
          <button type="button" [class.active]="cycle() === 'Monthly'" [attr.aria-pressed]="cycle() === 'Monthly'" (click)="cycle.set('Monthly')">Monthly</button>
          <button type="button" [class.active]="cycle() === 'Annual'" [attr.aria-pressed]="cycle() === 'Annual'" (click)="cycle.set('Annual')">Yearly · 2 months free</button>
        </div>
      </div>

      <div class="plan-grid">
        @for (p of plans(); track p.key) {
          <app-plan-card [plan]="p" [cycle]="cycle()" [featured]="p.key === 'clinic'">
            <a class="btn block" [class.primary]="p.key === 'clinic'" [routerLink]="['/signup']" [queryParams]="{ plan: p.key, cycle: cycle() }">Start free trial</a>
          </app-plan-card>
        }
      </div>

      <div class="grid-3 pricing-points">
        <div class="card"><app-icon name="clock" /><h3>Live queue for patients</h3><p class="muted">Serial from home, expected call time that updates after every patient, and a notification when it's their turn.</p></div>
        <div class="card"><app-icon name="activity" /><h3>Reports for owners</h3><p class="muted">Waiting times, no-shows, doctor punctuality and busiest hours, per chamber and per doctor.</p></div>
        <div class="card"><app-icon name="shield" /><h3>Secure by design</h3><p class="muted">Each organisation's data is kept apart, every change is audited, and patients only ever see serial numbers.</p></div>
      </div>

      <section class="card faq">
        <h2>Questions</h2>
        <details><summary>What happens when the trial ends?</summary><p>We send an invoice for the plan you chose. Pay by bKash or bank transfer; you have 7 days after the due date before service pauses.</p></details>
        <details><summary>Can I change plan later?</summary><p>Yes, any time from Plan and billing. The new price applies from your next invoice.</p></details>
        <details><summary>Do patients pay anything?</summary><p>No. Patients take serials, see their waiting time and get called free of charge.</p></details>
        <details><summary>We have more than 50 doctors.</summary><p>Contact us for an enterprise agreement with single sign-on and a dedicated support line.</p></details>
      </section>
    </section>
  `,
})
export class PricingPage implements OnInit {
  private readonly api = inject(Api);
  readonly all = signal<PlanView[]>([]);
  readonly cycle = signal<'Monthly' | 'Annual'>('Monthly');
  readonly plans = computed(() => [...this.all()].sort((a, b) => a.monthlyPriceBdt - b.monthlyPriceBdt));

  async ngOnInit() { this.all.set(await this.api.plans().catch(() => [])); }
}
