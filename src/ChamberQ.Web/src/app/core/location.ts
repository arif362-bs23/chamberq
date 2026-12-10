import { Injectable, signal } from '@angular/core';

export type LocationState = 'off' | 'asking' | 'on' | 'denied' | 'unsupported';

/**
 * The patient's approximate position, only when they ask for "nearest first". Rounded to about 1 km
 * before it leaves the device, kept in memory for this visit only, and never stored by the server.
 */
@Injectable({ providedIn: 'root' })
export class PatientLocation {
  readonly state = signal<LocationState>(typeof navigator !== 'undefined' && 'geolocation' in navigator ? 'off' : 'unsupported');
  readonly position = signal<{ lat: number; lng: number } | null>(null);

  request(): Promise<boolean> {
    if (this.position()) return Promise.resolve(true);
    if (this.state() === 'unsupported') return Promise.resolve(false);
    this.state.set('asking');
    return new Promise((resolve) => navigator.geolocation.getCurrentPosition(
      (p) => {
        const round = (n: number) => Math.round(n * 100) / 100;
        this.position.set({ lat: round(p.coords.latitude), lng: round(p.coords.longitude) });
        this.state.set('on');
        resolve(true);
      },
      () => { this.state.set('denied'); resolve(false); },
      { enableHighAccuracy: false, timeout: 10_000, maximumAge: 600_000 },
    ));
  }
}

/** Google Maps directions to a chamber: by map point when known, otherwise by address. */
export function directionsUrl(c: { name: string; address: string; latitude: number | null; longitude: number | null }): string {
  const destination = c.latitude !== null && c.longitude !== null ? `${c.latitude},${c.longitude}` : `${c.name}, ${c.address}`;
  return `https://www.google.com/maps/dir/?api=1&destination=${encodeURIComponent(destination)}`;
}

/** "850 m" or "4.2 km". */
export function distanceLabel(km: number | null): string {
  if (km === null) return '';
  return km < 1 ? `${Math.max(100, Math.round(km * 10) * 100)} m` : `${km.toFixed(1)} km`;
}
