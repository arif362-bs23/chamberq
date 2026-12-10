import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { Api, problemMessage } from '../core/api';
import { Auth } from '../core/auth';
import { PasswordReveal } from '../shell/password-reveal';

const MIN_LENGTH = 12; // matches the server's Identity password policy

@Component({
  selector: 'app-change-password',
  imports: [FormsModule, PasswordReveal],
  template: `
    <form class="card narrow stack" (ngSubmit)="save()">
      <div>
        <h1>{{ forced() ? 'Choose your password' : 'Change password' }}</h1>
        <p class="muted">Use at least {{ min }} characters, with upper- and lower-case letters, a number and a symbol.</p>
      </div>
      @if (forced()) {
        <p class="notice warn">Your administrator gave you a temporary password. Choose your own to continue; only you will know it.</p>
      }
      <div class="field">
        <label for="current">{{ forced() ? 'Temporary password' : 'Current password' }}</label>
        <input id="current" name="current" type="password" autocomplete="current-password" [(ngModel)]="current" required>
      </div>
      <div class="field">
        <label for="next">New password</label>
        <input id="next" name="next" type="password" autocomplete="new-password" [(ngModel)]="next" required [minlength]="min">
      </div>
      <div class="field">
        <label for="confirm">Confirm new password</label>
        <input id="confirm" name="confirm" type="password" autocomplete="new-password" [(ngModel)]="confirm" required>
        <span class="hint">Other devices are signed out within 5 minutes; this one stays signed in.</span>
      </div>
      <button class="primary" type="submit" [disabled]="busy()">{{ forced() ? 'Save and continue' : 'Change password' }}</button>
      @if (message()) { <p class="ok-text" role="status">{{ message() }}</p> }
      @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
    </form>
  `,
})
export class ChangePasswordPage {
  private readonly api = inject(Api);
  private readonly router = inject(Router);
  private readonly auth = inject(Auth);
  readonly min = MIN_LENGTH;
  readonly busy = signal(false);
  readonly message = signal<string | null>(null);
  readonly error = signal<string | null>(null);
  readonly forced = () => this.auth.session().mustChangePassword;
  current = '';
  next = '';
  confirm = '';

  async save() {
    this.message.set(null);
    this.error.set(null);
    if (this.next.length < MIN_LENGTH) { this.error.set(`The new password must be at least ${MIN_LENGTH} characters.`); return; }
    if (this.next !== this.confirm) { this.error.set("The new passwords don't match."); return; }
    if (this.next === this.current) { this.error.set('Choose a password different from your current one.'); return; }
    this.busy.set(true);
    try {
      const wasForced = this.forced();
      this.auth.set(await this.api.changePassword(this.current, this.next));
      this.current = this.next = this.confirm = '';
      this.message.set('Password changed.');
      if (wasForced) await this.router.navigateByUrl(this.auth.homeFor());
    } catch (e) {
      this.error.set(problemMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
