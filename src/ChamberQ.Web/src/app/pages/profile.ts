import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Api, problemMessage } from '../core/api';
import { Auth } from '../core/auth';
import { ProfileDetails } from '../core/models';
import { DoctorProfessionalForm } from './doctor-professional';
import { Avatar } from '../shell/avatar';

const PHOTO_SIZE = 256;

@Component({
  selector: 'app-profile',
  imports: [FormsModule, Avatar, DoctorProfessionalForm],
  template: `
    <section class="card narrow stack">
      <h1>Edit profile</h1>

      <div class="photo-row">
        @if (preview(); as src) {
          <img class="avatar" width="96" height="96" [src]="src" alt="New profile photo preview">
        } @else {
          <app-avatar [name]="auth.session().name" [photoVersion]="auth.session().photoVersion" [size]="96" />
        }
        <div class="stack">
          <label class="button-like" for="photo">{{ auth.session().photoVersion ? 'Change photo' : 'Add photo' }}</label>
          <input id="photo" class="sr-only" type="file" accept="image/jpeg,image/png,image/webp" (change)="choose($event)">
          @if (pendingPhoto()) {
            <button class="primary" type="button" (click)="savePhoto()" [disabled]="busy()">Save photo</button>
            <button class="link" type="button" (click)="cancelPhoto()">Cancel</button>
          } @else if (auth.session().photoVersion) {
            <button class="link danger-text" type="button" (click)="removePhoto()" [disabled]="busy()">Remove photo</button>
          }
          <span class="muted small">JPEG, PNG or WebP. We crop it to a square.</span>
        </div>
      </div>

      <form class="stack" (ngSubmit)="saveName()">
        <label for="fullName">Full name</label>
        <input id="fullName" name="fullName" autocomplete="name" [(ngModel)]="fullName" required minlength="2" maxlength="100">
        @if (details()?.phone) {
          <label for="phone">Mobile number</label>
          <input id="phone" [value]="details()!.phone" disabled>
          <span class="muted small">You sign in with this number, so it can't be changed here.</span>
        }
        @if (details()?.email) {
          <label for="email">Email</label>
          <input id="email" [value]="details()!.email" disabled>
        }
        <button class="primary" type="submit" [disabled]="busy()">Save name</button>
      </form>

      @if (message()) { <p class="ok" role="status">{{ message() }}</p> }
      @if (error()) { <p class="error" role="alert">{{ error() }}</p> }
    </section>
    @if (auth.isDoctor()) { <app-doctor-professional /> }
  `,
})
export class ProfilePage implements OnInit {
  private readonly api = inject(Api);
  readonly auth = inject(Auth);
  readonly details = signal<ProfileDetails | null>(null);
  readonly preview = signal<string | null>(null);
  readonly pendingPhoto = signal<Blob | null>(null);
  readonly busy = signal(false);
  readonly message = signal<string | null>(null);
  readonly error = signal<string | null>(null);
  fullName = '';

  async ngOnInit() {
    const details = await this.api.profile();
    this.details.set(details);
    this.fullName = details.name ?? '';
  }

  /** Crops to a centred square and re-encodes as JPEG in the browser: small upload, no location metadata. */
  async choose(event: Event) {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    this.error.set(null);
    if (!file) return;
    if (!/^image\/(jpeg|png|webp)$/.test(file.type) || file.size > 15 * 1024 * 1024) {
      this.error.set('Choose a JPEG, PNG or WebP image under 15 MB.');
      return;
    }
    try {
      const bitmap = await createImageBitmap(file);
      const side = Math.min(bitmap.width, bitmap.height);
      const canvas = document.createElement('canvas');
      canvas.width = canvas.height = PHOTO_SIZE;
      canvas.getContext('2d')!.drawImage(bitmap, (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, PHOTO_SIZE, PHOTO_SIZE);
      bitmap.close();
      const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', 0.85));
      if (!blob) throw new Error('encode failed');
      this.pendingPhoto.set(blob);
      this.preview.set(canvas.toDataURL('image/jpeg', 0.85));
    } catch {
      this.error.set("That image couldn't be read. Try another photo.");
    }
  }

  cancelPhoto() { this.pendingPhoto.set(null); this.preview.set(null); }

  savePhoto() {
    return this.run(async () => {
      this.auth.set(await this.api.uploadPhoto(this.pendingPhoto()!));
      this.cancelPhoto();
      return 'Photo saved.';
    });
  }

  removePhoto() { return this.run(async () => { this.auth.set(await this.api.deletePhoto()); return 'Photo removed.'; }); }

  saveName() {
    return this.run(async () => {
      this.auth.set(await this.api.updateProfile(this.fullName.trim()));
      return 'Name saved.';
    });
  }

  private async run(action: () => Promise<string>) {
    this.busy.set(true);
    this.message.set(null);
    this.error.set(null);
    try { this.message.set(await action()); } catch (e) { this.error.set(problemMessage(e)); } finally { this.busy.set(false); }
  }
}
