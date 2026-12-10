import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import {
  PersonOption, ScheduleRow, Weekday, CatalogueView, DoctorCard, DoctorProfile, DoctorSearch, MyDoctorProfile, PlanView, BillingOverview,
  PlatformOverview, PlatformInvoiceRow, SignUpRequest,
  ActivityRow, AdminOverview, AnalyticsReport, AssistantRow, CallNextOutcome, Page, PatientHistory, PatientReportRow, ReportFilter,
  SessionReportDetail, SessionReportRow, ChamberAssignment, ChamberRow, ChamberSessionSummary, CreatedStaff,
  DoctorRow, MySerial, NotificationFeed, OpenSessionSummary, ProfileDetails, SessionInfo, StaffQueueView,
} from './models';

export type DoctorProfileInput = Omit<MyDoctorProfile, 'fullName' | 'registrationNo'>;

export interface ChamberLocation { area: string | null; latitude: number | null; longitude: number | null; }

/** Every server call in one place: typed, promise-based, same-origin (cookies + XSRF header handled by Angular). */
@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);

  // Auth
  session = () => this.get<SessionInfo>('/api/auth/session');
  requestCode = (phone: string) => this.post<void>('/api/auth/otp', { phone });
  verifyCode = (phone: string, code: string) => this.post<SessionInfo>('/api/auth/otp/verify', { phone, code });
  staffLogin = (email: string, password: string) => this.post<SessionInfo>('/api/auth/staff/login', { email, password });
  logout = () => this.post<void>('/api/auth/logout', {});

  // Account
  profile = () => this.get<ProfileDetails>('/api/me/profile');
  updateProfile = (fullName: string) => this.put<SessionInfo>('/api/me/profile', { fullName });
  uploadPhoto = (photo: Blob) => {
    const form = new FormData();
    form.append('photo', photo, 'photo.jpg');
    return this.post<SessionInfo>('/api/me/photo', form);
  };
  deletePhoto = () => this.delete<SessionInfo>('/api/me/photo');
  changePassword = (currentPassword: string, newPassword: string) =>
    this.post<SessionInfo>('/api/me/password', { currentPassword, newPassword });
  notifications = () => this.get<NotificationFeed>('/api/me/notifications');
  markNotificationsRead = () => this.post<void>('/api/me/notifications/read', {});

  // Admin
  adminOverview = () => this.get<AdminOverview>('/api/admin/overview');
  adminActivity = () => this.get<ActivityRow[]>('/api/admin/activity');
  adminChambers = () => this.get<ChamberRow[]>('/api/admin/chambers');
  createChamber = (body: { name: string; address: string; requiresCheckIn: boolean } & ChamberLocation) => this.post<string>('/api/admin/chambers', body);
  setChamberLocation = (id: string, body: ChamberLocation) => this.put<void>(`/api/admin/chambers/${id}/location`, body);
  setChamberCheckInDefault = (chamberId: string, required: boolean) =>
    this.put<void>(`/api/admin/chambers/${chamberId}/check-in-default`, { required });
  adminDoctors = () => this.get<DoctorRow[]>('/api/admin/doctors');
  createDoctor = (body: { fullName: string; specialty: string; registrationNo: string; email: string; chamberIds: string[]; paceMinutes: number }) =>
    this.post<CreatedStaff>('/api/admin/doctors', body);
  adminAssistants = () => this.get<AssistantRow[]>('/api/admin/assistants');
  createAssistant = (body: { fullName: string; email: string; doctorId: string; chamberId: string }) =>
    this.post<CreatedStaff>('/api/admin/assistants', body);
  resetStaffPassword = (userId: string) => this.post<CreatedStaff>(`/api/admin/staff/${userId}/reset-password`, {});

  // Public
  plans = () => this.get<PlanView[]>('/api/plans');
  catalogue = () => this.get<CatalogueView>('/api/catalogue');
  signUp = (body: SignUpRequest) => this.post<SessionInfo>('/api/signup', body);

  // Doctors
  findDoctors = (s: DoctorSearch) => {
    const q = new URLSearchParams();
    for (const [k, v] of Object.entries(s)) if (v !== undefined && v !== null && v !== '') q.set(k, String(v));
    return this.get<DoctorCard[]>(`/api/patient/doctors?${q}`);
  };
  doctorProfile = (id: string, near?: { lat: number; lng: number } | null) =>
    this.get<DoctorProfile>(`/api/patient/doctors/${id}` + (near ? `?lat=${near.lat}&lng=${near.lng}` : ''));
  myDoctorProfile = () => this.get<MyDoctorProfile>('/api/doctor/profile');
  updateMyDoctorProfile = (body: DoctorProfileInput) => this.put<void>('/api/doctor/profile', body);
  doctorProfileForAdmin = (doctorId: string) => this.get<MyDoctorProfile>(`/api/admin/doctors/${doctorId}/profile`);
  updateDoctorProfileForAdmin = (doctorId: string, body: DoctorProfileInput) => this.put<void>(`/api/admin/doctors/${doctorId}/profile`, body);

  // Billing
  billing = () => this.get<BillingOverview>('/api/admin/billing');
  changePlan = (planKey: string, cycle: 'Monthly' | 'Annual') => this.put<void>('/api/admin/billing/plan', { planKey, cycle });

  // Platform
  platformOverview = () => this.get<PlatformOverview>('/api/platform/overview');
  platformInvoices = (status: string) => this.get<PlatformInvoiceRow[]>(`/api/platform/invoices?status=${status}`);
  recordPayment = (invoiceId: string, reference: string) => this.post<void>(`/api/platform/invoices/${invoiceId}/payment`, { reference });
  setTenantStatus = (orgId: string, action: 'Suspend' | 'Reactivate') => this.post<void>(`/api/platform/organizations/${orgId}/${action}`, {});
  runBilling = () => this.post<{ changes: number }>('/api/platform/billing/run', {});

  // Weekly schedules
  schedules = () => this.get<ScheduleRow[]>('/api/admin/schedules');
  createSchedule = (body: { doctorId: string; chamberId: string; days: Weekday[]; startTime: string; durationMinutes: number; maxPatients: number }) =>
    this.post<number>('/api/admin/schedules', body);
  removeSchedule = (id: string) => this.delete<void>(`/api/admin/schedules/${id}`);

  // Reports
  analytics = (f: ReportFilter) => this.get<AnalyticsReport>(`/api/admin/reports/analytics?${filterQuery(f)}`);
  sessionReports = (f: ReportFilter, page: number) => this.get<Page<SessionReportRow>>(`/api/admin/reports/sessions?${filterQuery(f)}&page=${page}`);
  sessionReport = (id: string) => this.get<SessionReportDetail>(`/api/admin/reports/sessions/${id}`);
  patientReports = (search: string, page: number) =>
    this.get<Page<PatientReportRow>>(`/api/admin/reports/patients?search=${encodeURIComponent(search)}&page=${page}`);
  patientHistory = (id: string) => this.get<PatientHistory>(`/api/admin/reports/patients/${id}`);
  /** A plain same-origin link: the browser downloads the CSV with the session cookie. */
  exportUrl = (kind: 'Doctors' | 'Chambers' | 'Sessions' | 'Patients' | 'Daily', f: ReportFilter) =>
    `/api/admin/reports/export/${kind}?${filterQuery(f)}`;

  // Patient
  saveProfile = (fullName: string) => this.put<void>('/api/patient/profile', { fullName });
  bookableSessions = () => this.get<OpenSessionSummary[]>('/api/patient/sessions');
  takeSerial = (sessionId: string, patientId: string | null) =>
    this.post<{ serialId: string; tokenNo: number }>(`/api/patient/sessions/${sessionId}/serials`, { patientId });
  people = () => this.get<PersonOption[]>('/api/patient/people');
  addFamilyMember = (fullName: string, relation: string) => this.post<PersonOption>('/api/patient/people', { fullName, relation });
  mySerials = () => this.get<MySerial[]>('/api/patient/serials');
  cancelSerial = (serialId: string) => this.delete<void>(`/api/patient/serials/${serialId}`);

  // Chamber
  assignments = () => this.get<ChamberAssignment[]>('/api/chamber/assignments');
  chamberSessions = () => this.get<ChamberSessionSummary[]>('/api/chamber/sessions');
  openSession = (body: { doctorId: string; chamberId: string; startsInMinutes: number; durationMinutes: number; maxPatients: number }) =>
    this.post<string>('/api/chamber/sessions', body);
  staffQueue = (sessionId: string) => this.get<StaffQueueView>(`/api/chamber/sessions/${sessionId}/queue`);
  sessionAction = (sessionId: string, action: 'start' | 'resume' | 'close') =>
    this.post<void>(`/api/chamber/sessions/${sessionId}/${action}`, {});
  pause = (sessionId: string, resumeInMinutes: number | null) =>
    this.post<void>(`/api/chamber/sessions/${sessionId}/pause`, { resumeInMinutes });
  callNext = (sessionId: string, expectedCurrentId: string | null) =>
    this.post<CallNextOutcome>(`/api/chamber/sessions/${sessionId}/call-next`, { expectedCurrentId });
  endCurrent = (sessionId: string, expectedCurrentId: string) =>
    this.post<void>(`/api/chamber/sessions/${sessionId}/end-current`, { expectedCurrentId });
  serialAction = (sessionId: string, serialId: string, action: 'skip' | 'recall' | 'check-in' | 'cancel') =>
    this.post<void>(`/api/chamber/sessions/${sessionId}/serials/${serialId}/${action}`, {});
  setCheckInPolicy = (sessionId: string, required: boolean) =>
    this.put<void>(`/api/chamber/sessions/${sessionId}/check-in-policy`, { required });
  addWalkIn = (sessionId: string, fullName: string) =>
    this.post<number>(`/api/chamber/sessions/${sessionId}/walk-ins`, { fullName, source: 'WalkIn' });

  // Push
  pushPublicKey = () => this.get<{ publicKey: string | null }>('/api/push/public-key');
  savePushSubscription = (body: { endpoint: string; keys: { p256dh: string; auth: string }; platform: string }) =>
    this.post<void>('/api/push/subscriptions', body);

  private get<T>(url: string) { return firstValueFrom(this.http.get<T>(url)); }
  private post<T>(url: string, body: unknown) { return this.send(() => this.http.post<T>(url, body)); }
  private put<T>(url: string, body: unknown) { return this.send(() => this.http.put<T>(url, body)); }
  private delete<T>(url: string) { return this.send(() => this.http.delete<T>(url)); }

  /**
   * A state-changing call. If the anti-forgery token was stale (another tab signed in as someone else,
   * or the cookie was cleared), fetch a fresh one from /api/auth/session and retry once.
   */
  private async send<T>(request: () => Observable<T>): Promise<T> {
    try {
      return await firstValueFrom(request());
    } catch (e) {
      if (problemCode(e) !== 'auth.xsrf_invalid') throw e;
      await firstValueFrom(this.http.get('/api/auth/session'));
      return firstValueFrom(request());
    }
  }
}

export function filterQuery(f: ReportFilter): string {
  const q = new URLSearchParams({ from: f.from, to: f.to });
  if (f.doctorId) q.set('doctorId', f.doctorId);
  if (f.chamberId) q.set('chamberId', f.chamberId);
  return q.toString();
}

/** Turns an API failure (RFC 9457 problem details) into a sentence for the screen. */
export function problemMessage(error: unknown): string {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) return 'Cannot reach the server. Check your connection and try again.';
    if (error.status === 429) return 'Too many attempts. Wait a few minutes and try again.';
    if (error.status === 413) return 'That file is too large.';
    if (error.status === 401) return 'Your sign-in has expired. Sign in again.';
    const problem = error.error as { title?: string; errors?: Record<string, string[]> } | null;
    if (problem?.errors) return Object.values(problem.errors).flat().join(' ');
    if (problem?.title) return problem.title;
  }
  return 'Something went wrong. Try again.';
}

export function problemCode(error: unknown): string | null {
  return error instanceof HttpErrorResponse ? ((error.error as { code?: string } | null)?.code ?? null) : null;
}
