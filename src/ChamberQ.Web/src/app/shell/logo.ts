import { Component, input } from '@angular/core';

/** The ChamberQ mark (a Q whose bowl is a clock: time in the queue) with an optional wordmark. */
@Component({
  selector: 'app-logo',
  template: `
    <svg class="logo-mark" [attr.width]="size()" [attr.height]="size()" viewBox="0 0 64 64" aria-hidden="true">
      <rect width="64" height="64" rx="15" fill="var(--brand)"/>
      <circle cx="30.5" cy="30.5" r="15.5" fill="none" stroke="var(--brand-ink)" stroke-width="5.5"/>
      <path d="M37 37 48.5 48.5" stroke="var(--brand-ink)" stroke-width="6" stroke-linecap="round"/>
      <path d="M30.5 30.5V22M30.5 30.5 24.5 27" stroke="var(--brand-ink)" stroke-width="3.4" stroke-linecap="round" fill="none"/>
      <circle cx="30.5" cy="30.5" r="2.4" fill="var(--brand-ink)"/>
    </svg>
    @if (wordmark()) { <span class="logo-word">Chamber<b>Q</b></span> }
  `,
  host: { class: 'logo', '[attr.aria-label]': '"ChamberQ"', role: 'img' },
})
export class Logo {
  readonly size = input(32);
  readonly wordmark = input(true);
}
