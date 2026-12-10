import { Component, input, output, signal } from '@angular/core';
import { CreatedStaff } from '../core/models';
import { Icon } from '../shell/icon';

/** Shows a temporary password exactly once. It is not stored anywhere in the app after this panel closes. */
@Component({
  selector: 'app-one-time-password',
  imports: [Icon],
  template: `
    <div class="stack">
      <div class="notice ok"><app-icon name="check" [size]="20" />
        <span><b>{{ heading() }}</b><br>Give {{ staff().name }} these sign-in details. They'll choose their own password the first time they sign in.</span></div>
      <div class="field"><span class="label">Email</span><div class="secret"><code>{{ staff().email }}</code></div></div>
      <div class="field"><span class="label">Temporary password</span>
        <div class="secret"><code>{{ staff().temporaryPassword }}</code>
          <button type="button" class="ghost" (click)="copy()"><app-icon name="copy" [size]="16" /> {{ copied() ? 'Copied' : 'Copy' }}</button></div>
        <span class="hint">This password is shown only once. If it's lost, reset it from the list.</span></div>
      <div class="dialog-actions"><button class="primary" type="button" (click)="done.emit()">Done</button></div>
    </div>
  `,
})
export class OneTimePassword {
  readonly staff = input.required<CreatedStaff>();
  readonly heading = input('Account created');
  readonly done = output<void>();
  readonly copied = signal(false);

  async copy() {
    await navigator.clipboard.writeText(this.staff().temporaryPassword).catch(() => undefined);
    this.copied.set(true);
  }
}
