import { DecimalPipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { PlanView } from '../core/models';
import { Icon } from './icon';

/** One subscription plan: price for the chosen cycle, limits and features. Projects an action button. */
@Component({
  selector: 'app-plan-card',
  imports: [DecimalPipe, Icon],
  host: { class: 'plan-card', '[class.featured]': 'featured()', '[class.current]': 'current()' },
  template: `
    @if (current()) { <span class="chip brand plan-flag">Your plan</span> } @else if (featured()) { <span class="chip ok plan-flag">Most popular</span> }
    <p class="eyebrow">For {{ plan().audience === 'Doctor' ? 'doctors' : 'clinics and hospitals' }}</p>
    <h3>{{ plan().name }}</h3>
    <p class="muted small">{{ plan().tagline }}</p>
    <p class="plan-price"><b>৳{{ price() | number }}</b><span>/{{ cycle() === 'Annual' ? 'year' : 'month' }}</span></p>
    <p class="small muted plan-sub">{{ cycle() === 'Annual' ? 'Two months free: ৳' + (perMonth() | number) + ' a month' : 'Billed monthly. Cancel any time.' }}</p>
    <ul class="plan-features">
      <li><app-icon name="stethoscope" [size]="16" /> {{ plan().maxDoctors === 1 ? '1 doctor' : 'Up to ' + plan().maxDoctors + ' doctors' }}</li>
      <li><app-icon name="building" [size]="16" /> Up to {{ plan().maxChambers }} chambers</li>
      <li><app-icon name="phone" [size]="16" /> {{ plan().smsPerMonth | number }} SMS a month</li>
      @for (f of plan().features; track f) { <li><app-icon name="check" [size]="16" /> {{ f }}</li> }
      <li><app-icon name="users" [size]="16" /> {{ plan().support }}</li>
    </ul>
    <div class="plan-action"><ng-content /></div>
  `,
})
export class PlanCard {
  readonly plan = input.required<PlanView>();
  readonly cycle = input<'Monthly' | 'Annual'>('Monthly');
  readonly featured = input(false);
  readonly current = input(false);
  readonly price = computed(() => (this.cycle() === 'Annual' ? this.plan().annualPriceBdt : this.plan().monthlyPriceBdt));
  readonly perMonth = computed(() => Math.round(this.plan().annualPriceBdt / 12));
}
