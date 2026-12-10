import { Component, computed, inject, output } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Auth } from '../core/auth';
import { Avatar } from './avatar';
import { Dropdown } from './dropdown';
import { Icon } from './icon';

@Component({
  selector: 'app-user-menu',
  imports: [Avatar, RouterLink, Icon],
  hostDirectives: [Dropdown],
  template: `
    <button class="user-button" type="button" (click)="menu.toggle()" [attr.aria-expanded]="menu.open()" aria-haspopup="menu">
      <app-avatar [name]="auth.session().name" [photoVersion]="auth.session().photoVersion" [size]="32" />
      <span class="who">{{ auth.session().name ?? 'My account' }}</span>
      <app-icon name="chevron" [size]="16" />
    </button>
    @if (menu.open()) {
      <div class="menu-panel" role="menu">
        <div class="menu-head user-head">
          <app-avatar [name]="auth.session().name" [photoVersion]="auth.session().photoVersion" [size]="44" />
          <div><b>{{ auth.session().name ?? 'My account' }}</b><br><span class="muted small">{{ role() }}</span></div>
        </div>
        @if (!auth.session().mustChangePassword) {
          @if (auth.isAdmin() && (auth.isDoctor() || auth.session().roles.includes('Assistant'))) {
            <a class="menu-item" role="menuitem" routerLink="/chamber" (click)="menu.close()"><app-icon name="stethoscope" [size]="18" /> Chamber console</a>
            <a class="menu-item" role="menuitem" routerLink="/admin" (click)="menu.close()"><app-icon name="building" [size]="18" /> Admin</a>
            <div class="menu-sep" role="separator"></div>
          }
          <a class="menu-item" role="menuitem" routerLink="/profile" (click)="menu.close()"><app-icon name="user" [size]="18" /> Edit profile</a>
        }
        @if (auth.session().canChangePassword) {
          <a class="menu-item" role="menuitem" routerLink="/account/password" (click)="menu.close()"><app-icon name="key" [size]="18" /> Change password</a>
        }
        <div class="menu-sep" role="separator"></div>
        <button class="menu-item danger-text" role="menuitem" type="button" (click)="menu.close(); signOut.emit()">
          <app-icon name="logout" [size]="18" /> Sign out
        </button>
      </div>
    }
  `,
})
export class UserMenu {
  readonly auth = inject(Auth);
  readonly menu = inject(Dropdown);
  readonly signOut = output<void>();
  readonly role = computed(() => {
    const roles = this.auth.session().roles;
    if (roles.includes('PlatformAdmin')) return 'ChamberQ operations';
    if (roles.includes('OrgAdmin') && roles.includes('Doctor')) return 'Doctor and admin';
    if (roles.includes('OrgAdmin')) return 'Organisation admin';
    if (roles.includes('Doctor')) return 'Doctor';
    if (roles.includes('Assistant')) return 'Chamber assistant';
    return 'Patient';
  });
}
