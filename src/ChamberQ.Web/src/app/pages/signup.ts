import { DecimalPipe } from '@angular/common';
import { Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { Api, problemMessage } from '../core/api';
import { Auth } from '../core/auth';
import { CatalogueView, PlanView, SignUpRequest } from '../core/models';
import { Icon } from '../shell/icon';
import { PasswordReveal } from '../shell/password-reveal';

/**
 * Self-service sign-up: a solo doctor (gets their own chamber and is set up to take serials straight
 * away) or a clinic/hospital (adds chambers and doctors next). Everyone starts on a 30-day trial.
 */
@Component({
  selector: 'app-signup',
  imports: [DecimalPipe, FormsModule, RouterLink, Icon, PasswordReveal],
  template: `
    <div class="auth">
      <section class="auth-hero">
        <div class="stack">
          <h1>Start your free trial</h1>
          <p>Set up in five minutes. 30 days free, no card needed. Your patients can take serials today.</p>
        </div>
        @if (plan(); as p) {
          <div class="trial-summary">
            <p class="eyebrow">Your plan</p>
            <b>{{ p.name }}</b>
            <span>৳{{ (form.cycle === 'Annual' ? p.annualPriceBdt : p.monthlyPriceBdt) | number }}/{{ form.cycle === 'Annual' ? 'year' : 'month' }} after the trial</span>
            <span>{{ p.maxDoctors === 1 ? '1 doctor' : 'Up to ' + p.maxDoctors + ' doctors' }} · up to {{ p.maxChambers }} chambers</span>
            <a routerLink="/pricing">Compare plans</a>
          </div>
        }
        <ul class="auth-points">
          <li><app-icon name="check" /> <span><b>Cancel any time</b><br>No contract during the trial.</span></li>
          <li><app-icon name="shield" /> <span><b>Your data stays yours</b><br>Kept apart from every other clinic.</span></li>
        </ul>
      </section>

      <form class="auth-form signup-form" (ngSubmit)="submit()">
        <div class="segmented" role="tablist" aria-label="Who is signing up">
          <button role="tab" type="button" [class.active]="form.kind === 'Doctor'" [attr.aria-selected]="form.kind === 'Doctor'" (click)="setKind('Doctor')">I'm a doctor</button>
          <button role="tab" type="button" [class.active]="form.kind === 'Hospital'" [attr.aria-selected]="form.kind === 'Hospital'" (click)="setKind('Hospital')">Clinic or hospital</button>
        </div>

        <div class="form-grid">
          <div class="field"><label for="s-plan">Plan</label>
            <select id="s-plan" name="plan" [(ngModel)]="form.planKey" required>
              @for (p of plansForKind(); track p.key) { <option [value]="p.key">{{ p.name }}</option> }
            </select></div>
          <div class="field"><label for="s-cycle">Billing</label>
            <select id="s-cycle" name="cycle" [(ngModel)]="form.cycle"><option value="Monthly">Monthly</option><option value="Annual">Yearly (2 months free)</option></select></div>
        </div>

        <div class="field"><label for="s-org">{{ form.kind === 'Doctor' ? 'Practice name' : 'Clinic or hospital name' }}</label>
          <input id="s-org" name="org" [(ngModel)]="form.organizationName" maxlength="150" required
                 [placeholder]="form.kind === 'Doctor' ? 'Dr. Rahman\\'s Chamber' : 'Green Life Hospital'"></div>
        <div class="field"><label for="s-name">{{ form.kind === 'Doctor' ? 'Your full name' : 'Admin\\'s full name' }}</label>
          <input id="s-name" name="name" autocomplete="name" [(ngModel)]="form.fullName" maxlength="120" required
                 [placeholder]="form.kind === 'Doctor' ? 'Dr. Ayesha Rahman' : 'Your name'"></div>

        @if (form.kind === 'Doctor') {
          <div class="form-grid">
            <div class="field"><label for="s-spec">Specialty</label>
              <select id="s-spec" name="spec" [(ngModel)]="form.specialtyKey" required>
                @for (g of groups(); track g.category) {
                  <optgroup [label]="g.category">@for (s of g.items; track s.key) { <option [value]="s.key">{{ s.name }}</option> }</optgroup>
                }
              </select></div>
            <div class="field"><label for="s-reg">BMDC registration no.</label>
              <input id="s-reg" name="reg" [(ngModel)]="form.registrationNo" maxlength="40" required placeholder="A-12345"></div>
          </div>
          <div class="field"><label for="s-chamber">Chamber name</label>
            <input id="s-chamber" name="chamber" [(ngModel)]="form.chamberName" maxlength="150" required placeholder="Popular Diagnostic, Dhanmondi"></div>
          <div class="field"><label for="s-addr">Chamber address</label>
            <input id="s-addr" name="addr" [(ngModel)]="form.chamberAddress" maxlength="300" required placeholder="House 16, Road 2, Dhanmondi, Dhaka">
            <span class="hint">You can add more chambers and their map location later.</span></div>
        }

        <div class="field"><label for="s-email">Work email</label>
          <input id="s-email" name="email" type="email" autocomplete="username" [(ngModel)]="form.email" maxlength="200" required></div>
        <div class="field"><label for="s-pass">Password</label>
          <input id="s-pass" name="pass" type="password" autocomplete="new-password" minlength="12" [(ngModel)]="form.password" required>
          <span class="hint">At least 12 characters, with upper and lower case letters, a number and a symbol.</span></div>

        @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
        <button class="primary block" type="submit" [disabled]="busy()">Start 30-day free trial <app-icon name="arrowRight" [size]="18" /></button>
        <p class="small muted">Already using ChamberQ? <a routerLink="/login">Sign in</a></p>
      </form>
    </div>
  `,
})
export class SignUpPage implements OnInit {
  private readonly api = inject(Api);
  private readonly auth = inject(Auth);
  private readonly router = inject(Router);
  /** Query parameters from the pricing page (component input binding). */
  readonly planParam = input<string | undefined>(undefined, { alias: 'plan' });
  readonly cycleParam = input<string | undefined>(undefined, { alias: 'cycle' });

  readonly plans = signal<PlanView[]>([]);
  readonly catalogue = signal<CatalogueView | null>(null);
  readonly kind = signal<'Doctor' | 'Hospital'>('Doctor');
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  readonly plansForKind = computed(() => this.plans().filter((p) => p.audience === this.kind()));
  readonly groups = computed(() => {
    const c = this.catalogue();
    return c ? c.categories.map((category) => ({ category, items: c.specialties.filter((s) => s.category === category) })) : [];
  });
  form: SignUpRequest = {
    kind: 'Doctor', planKey: '', cycle: 'Monthly', organizationName: '', fullName: '', email: '', password: '',
    specialtyKey: 'medicine', registrationNo: '', chamberName: '', chamberAddress: '',
  };

  /** Re-read on every change detection so the summary follows the select. */
  plan = () => this.plans().find((p) => p.key === this.form.planKey) ?? null;

  async ngOnInit() {
    const [plans, catalogue] = await Promise.all([this.api.plans().catch(() => []), this.api.catalogue().catch(() => null)]);
    this.plans.set(plans);
    this.catalogue.set(catalogue);
    const wanted = plans.find((p) => p.key === this.planParam());
    this.form.cycle = this.cycleParam() === 'Annual' ? 'Annual' : 'Monthly';
    this.setKind(wanted?.audience ?? 'Doctor', wanted?.key);
  }

  setKind(kind: 'Doctor' | 'Hospital', planKey?: string) {
    this.kind.set(kind);
    this.form.kind = kind;
    this.form.planKey = planKey ?? this.plansForKind()[0]?.key ?? '';
  }

  async submit() {
    this.busy.set(true);
    this.error.set(null);
    const doctor = this.form.kind === 'Doctor';
    const body: SignUpRequest = {
      ...this.form,
      organizationName: this.form.organizationName.trim(), fullName: this.form.fullName.trim(), email: this.form.email.trim(),
      specialtyKey: doctor ? this.form.specialtyKey : null, registrationNo: doctor ? this.form.registrationNo?.trim() || null : null,
      chamberName: doctor ? this.form.chamberName?.trim() || null : null, chamberAddress: doctor ? this.form.chamberAddress?.trim() || null : null,
    };
    try {
      const info = await this.api.signUp(body);
      this.auth.set(info);
      // A new clinic sets up chambers and doctors first; a solo doctor's chamber is ready, so billing shows their trial.
      await this.router.navigateByUrl(doctor ? '/chamber' : '/admin/chambers');
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
