import { Component, DestroyRef, Directive, ElementRef, OnInit, Renderer2, ViewContainerRef, inject, input, signal } from '@angular/core';
import { Icon } from './icon';

/** The eye button shown inside a password box. */
@Component({
  selector: 'app-password-toggle',
  imports: [Icon],
  host: { class: 'pw-toggle' },
  template: `
    <button type="button" class="ghost" [attr.aria-label]="shown() ? 'Hide password' : 'Show password'" [attr.aria-pressed]="shown()"
            [attr.aria-controls]="target().id || null" [title]="shown() ? 'Hide password' : 'Show password'"
            (mousedown)="$event.preventDefault()" (click)="toggle()">
      <app-icon [name]="shown() ? 'eyeOff' : 'eye'" [size]="18" />
    </button>
  `,
})
export class PasswordToggle {
  readonly target = input.required<HTMLInputElement>();
  readonly shown = signal(false);

  toggle() { this.set(!this.shown()); }

  hide() { this.set(false); }

  private set(show: boolean) {
    this.shown.set(show);
    this.target().type = show ? 'text' : 'password';
  }
}

/**
 * Adds a show/hide eye to every password box: matching on the element itself means any password
 * field, now or later, gets it once this directive is imported. The password is hidden again when its
 * form is submitted, so it isn't left on screen and password managers still see a password field.
 */
@Directive({ selector: 'input[type=password]', host: { class: 'has-reveal' } })
export class PasswordReveal implements OnInit {
  private readonly input = inject<ElementRef<HTMLInputElement>>(ElementRef).nativeElement;
  private readonly view = inject(ViewContainerRef);
  private readonly renderer = inject(Renderer2);
  private readonly destroyRef = inject(DestroyRef);

  ngOnInit() {
    const toggle = this.view.createComponent(PasswordToggle);
    toggle.setInput('target', this.input);
    if (this.input.form) {
      const stop = this.renderer.listen(this.input.form, 'submit', () => toggle.instance.hide());
      this.destroyRef.onDestroy(stop);
    }
  }
}
