import { Component, inject, isDevMode, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { Api, problemMessage } from '../core/api';
import { Auth } from '../core/auth';
import { SessionInfo } from '../core/models';
import { Icon } from '../shell/icon';
import { PasswordReveal } from '../shell/password-reveal';

@Component({
  selector: 'app-login',
  imports: [FormsModule, Icon, PasswordReveal],
  template: `
    <div class="auth">
      <section class="auth-hero">
        <div class="stack">
          <h1>Your turn, on time.</h1>
          <p>Take a serial from home, see when the doctor will call you, and get a notification when it's your turn.</p>
        </div>
        <ul class="auth-points">
          <li><app-icon name="clock" /> <span><b>Live waiting time</b><br>Updates after every consultation.</span></li>
          <li><app-icon name="bell" /> <span><b>Called on your phone</b><br>A notification, with an SMS if you miss it.</span></li>
          <li><app-icon name="shield" /> <span><b>Private by design</b><br>Other patients only ever see serial numbers.</span></li>
        </ul>
      </section>

      <section class="auth-form">
        <div class="segmented" role="tablist" aria-label="Who is signing in">
          <button role="tab" type="button" [class.active]="mode() === 'patient'" [attr.aria-selected]="mode() === 'patient'" (click)="switchTo('patient')">Patient</button>
          <button role="tab" type="button" [class.active]="mode() === 'staff'" [attr.aria-selected]="mode() === 'staff'" (click)="switchTo('staff')">Chamber staff</button>
        </div>

        @if (mode() === 'patient') {
          @if (!codeSent()) {
            <form (ngSubmit)="sendCode()" class="stack">
              <div><h2>Sign in with your phone</h2><p class="muted">We'll text you a 6-digit code. No password needed.</p></div>
              <div class="field">
                <label for="phone">Mobile number</label>
                <input id="phone" name="phone" type="tel" inputmode="tel" autocomplete="tel" placeholder="01712 345678" [(ngModel)]="phone" required>
              </div>
              <button class="primary block" type="submit" [disabled]="busy()">Send code <app-icon name="arrowRight" [size]="18" /></button>
            </form>
          } @else {
            <form (ngSubmit)="verify()" class="stack">
              <div><h2>Enter your code</h2><p class="muted">Sent to {{ phone }}. It expires in 5 minutes.</p></div>
              @if (dev) { <p class="notice info small">Development: the code is printed in the API console.</p> }
              <div class="field">
                <label for="code">6-digit code</label>
                <input id="code" name="code" inputmode="numeric" autocomplete="one-time-code" maxlength="6" [(ngModel)]="code" required class="code-input">
              </div>
              <button class="primary block" type="submit" [disabled]="busy()">Sign in</button>
              <button type="button" class="link" (click)="codeSent.set(false)">Use a different number</button>
            </form>
          }
        } @else {
          <form (ngSubmit)="staffLogin()" class="stack">
            <div><h2>Chamber staff sign-in</h2><p class="muted">For doctors, assistants and organisation admins.</p></div>
            <div class="field">
              <label for="email">Email</label>
              <input id="email" name="email" type="email" autocomplete="username" [(ngModel)]="email" required>
            </div>
            <div class="field">
              <label for="password">Password</label>
              <input id="password" name="password" type="password" autocomplete="current-password" [(ngModel)]="password" required>
            </div>
            <button class="primary block" type="submit" [disabled]="busy()">Sign in</button>
          </form>
        }

        @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
      </section>
    </div>
  `,
})
export class LoginPage {
  private readonly api = inject(Api);
  private readonly auth = inject(Auth);
  private readonly router = inject(Router);
  readonly dev = isDevMode();
  readonly mode = signal<'patient' | 'staff'>('patient');
  readonly codeSent = signal(false);
  readonly busy = signal(false);
  readonly error = signal<string | null>(null);
  phone = '';
  code = '';
  email = '';
  password = '';

  switchTo(mode: 'patient' | 'staff') { this.mode.set(mode); this.error.set(null); }

  sendCode() { return this.run(async () => { await this.api.requestCode(this.phone); this.codeSent.set(true); }); }

  verify() { return this.run(async () => this.done(await this.api.verifyCode(this.phone, this.code.trim()))); }

  staffLogin() { return this.run(async () => this.done(await this.api.staffLogin(this.email, this.password))); }

  private async done(info: SessionInfo) {
    this.auth.set(info);
    this.password = '';
    await this.router.navigateByUrl(this.auth.homeFor(info));
  }

  private async run(action: () => Promise<void>) {
    this.busy.set(true);
    this.error.set(null);
    try { await action(); } catch (e) { this.error.set(problemMessage(e)); } finally { this.busy.set(false); }
  }
}
