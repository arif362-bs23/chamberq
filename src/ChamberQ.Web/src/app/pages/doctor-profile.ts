import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Icon } from '../shell/icon';
import { DoctorDetails } from './doctor-details';

/** Shareable page for one doctor; the patient page shows the same details in a popup. */
@Component({
  selector: 'app-doctor-profile',
  imports: [RouterLink, Icon, DoctorDetails],
  template: `
    <div class="patient">
      <a class="back-link" routerLink="/patient"><app-icon name="arrowLeft" [size]="16" /> Take a serial</a>
      <app-doctor-details [doctorId]="id()" />
    </div>
  `,
})
export class DoctorProfilePage {
  /** Route parameter (component input binding). */
  readonly id = input.required<string>();
}
