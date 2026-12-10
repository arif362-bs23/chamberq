import { Directive, ElementRef, HostListener, inject, signal } from '@angular/core';

/** Open/close state for a menu: closes on an outside click or Escape. Shared by the bell and the user menu. */
@Directive({ selector: '[appDropdown]', exportAs: 'dropdown' })
export class Dropdown {
  private readonly host = inject(ElementRef<HTMLElement>);
  readonly open = signal(false);

  toggle() { this.open.update((o) => !o); }

  close() { this.open.set(false); }

  @HostListener('document:click', ['$event'])
  onDocumentClick(event: MouseEvent) {
    if (this.open() && !this.host.nativeElement.contains(event.target as Node)) this.close();
  }

  @HostListener('document:keydown.escape')
  onEscape() { this.close(); }
}
