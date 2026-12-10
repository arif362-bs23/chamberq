import { Component, computed, input } from '@angular/core';

/** The user's photo, or their initials when there is none. */
@Component({
  selector: 'app-avatar',
  template: `
    @if (url(); as u) {
      <img class="avatar" [style.width.px]="size()" [style.height.px]="size()" [src]="u" alt="">
    } @else {
      <span class="avatar initials" [style.width.px]="size()" [style.height.px]="size()" [style.font-size.px]="size() * 0.4"
            aria-hidden="true">{{ initials() }}</span>
    }
  `,
})
export class Avatar {
  readonly name = input<string | null>(null);
  readonly photoVersion = input<string | null>(null);
  /** Someone else's photo (a doctor's); otherwise the signed-in user's own when photoVersion is set. */
  readonly src = input<string | null>(null);
  readonly size = input(32);
  readonly url = computed(() => this.src() ?? (this.photoVersion() ? `/api/me/photo?v=${this.photoVersion()}` : null));
  readonly initials = computed(() => {
    const words = (this.name() ?? '').replace(/^Dr\.?\s+/i, '').split(/\s+/).filter(Boolean);
    return ((words[0]?.[0] ?? '?') + (words.length > 1 ? words[words.length - 1][0] : '')).toUpperCase();
  });
}
