// Mirrors the API's JSON contracts. Generated from OpenAPI in a later milestone (ADR: single source of truth).

export interface SessionInfo {
  authenticated: boolean;
  userId: string | null;
  name: string | null;
  roles: string[];
  needsProfile: boolean;
  /** Changes whenever the photo changes; null when there is no photo. */
  photoVersion: string | null;
  canChangePassword: boolean;
  /** Set for accounts created or reset by an admin: nothing else works until the password is changed. */
  mustChangePassword: boolean;
}

export interface ProfileDetails {
  name: string | null;
  phone: string | null;
  email: string | null;
  photoVersion: string | null;
  canChangePassword: boolean;
}

export interface NotificationItem {
  id: string;
  type: InAppNotification['type'];
  title: string;
  body: string;
  serialId: string | null;
  urgent: boolean;
  at: string;
  read: boolean;
}

export interface NotificationFeed {
  unread: number;
  items: NotificationItem[];
}

export interface OpenSessionSummary {
  sessionId: string;
  doctorName: string;
  specialty: string;
  chamberName: string;
  chamberAddress: string;
  scheduledStart: string;
  scheduledEnd: string;
  status: SessionStatus;
  booked: number;
  maxPatients: number;
  nowServing: number | null;
}

export type SessionStatus = 'Scheduled' | 'Open' | 'InProgress' | 'Paused' | 'Closed' | 'Cancelled';
export type EntryStatus = 'Booked' | 'CheckedIn' | 'Called' | 'Completed' | 'Skipped' | 'Cancelled' | 'NoShow';

export interface MySerial {
  serialId: string;
  sessionId: string;
  patientId: string;
  tokenNo: number;
  status: EntryStatus;
  patientName: string;
  doctorName: string;
  chamberName: string;
  scheduledStart: string;
  sessionStatus: SessionStatus;
  nowServing: number | null;
  ahead: number | null;
  eta: string | null;
  requiresCheckIn: boolean;
  chamberAddress: string;
  chamberLatitude: number | null;
  chamberLongitude: number | null;
}

export interface WaitingSlot {
  tokenNo: number;
  ahead: number;
  eta: string;
  arrived: boolean;
}

export interface PublicQueueView {
  sessionId: string;
  queueVersion: number;
  status: SessionStatus;
  nowServing: number | null;
  paceSeconds: number;
  resumeExpectedAt: string | null;
  requiresCheckIn: boolean;
  waiting: WaitingSlot[];
  computedAt: string;
}

export interface StaffEntry {
  id: string;
  tokenNo: number;
  patientName: string;
  status: EntryStatus;
  source: 'App' | 'WalkIn' | 'Phone';
  eta: string | null;
  calledAt: string | null;
  completedAt: string | null;
}

export interface StaffQueueView {
  sessionId: string;
  queueVersion: number;
  status: SessionStatus;
  doctorName: string;
  chamberName: string;
  scheduledStart: string;
  scheduledEnd: string;
  paceSeconds: number;
  maxPatients: number;
  resumeExpectedAt: string | null;
  requiresCheckIn: boolean;
  current: StaffEntry | null;
  /** In call order: with check-in required, arrived patients come first. */
  waiting: StaffEntry[];
  skipped: StaffEntry[];
  done: StaffEntry[];
}

export interface ChamberAssignment {
  doctorId: string;
  doctorName: string;
  chamberId: string;
  chamberName: string;
}

export interface ChamberSessionSummary {
  sessionId: string;
  doctorName: string;
  chamberName: string;
  scheduledStart: string;
  scheduledEnd: string;
  status: SessionStatus;
  booked: number;
  maxPatients: number;
  nowServing: number | null;
}

export interface InAppNotification {
  id: string;
  type: 'SerialConfirmed' | 'SessionStarted' | 'NearTurn' | 'Called' | 'ThankYou' | 'SessionPaused';
  title: string;
  body: string;
  serialId: string | null;
  urgent: boolean;
  at: string;
}

export interface CallNextOutcome {
  endedEntryId: string | null;
  calledEntryId: string | null;
}

// ---------- Admin ----------

export interface DailyCount { day: string; seen: number; }

export interface DoctorToday { doctorId: string; name: string; specialty: string; sessions: number; seen: number; waiting: number; live: boolean; }

export interface AdminOverview {
  organization: string;
  doctors: number;
  assistants: number;
  chambers: number;
  sessionsToday: number;
  liveSessions: number;
  patientsToday: number;
  seenToday: number;
  waitingNow: number;
  noShowsToday: number;
  averageWaitMinutes: number | null;
  averageConsultMinutes: number | null;
  lastSevenDays: DailyCount[];
  doctorsToday: DoctorToday[];
}

export interface ChamberRow { id: string; name: string; address: string; timeZone: string; requiresCheckIn: boolean; doctors: number; assistants: number;
  area: string | null; latitude: number | null; longitude: number | null; }

export interface StaffChamber { chamberId: string; chamberName: string; }

export interface DoctorRow {
  doctorId: string; userId: string; name: string; specialty: string; registrationNo: string; email: string | null;
  paceMinutes: number; chambers: StaffChamber[]; mustChangePassword: boolean; lockedOut: boolean;
}

export interface AssistantRow { userId: string; name: string; email: string | null; doctorName: string; chamberName: string; mustChangePassword: boolean; lockedOut: boolean; }

/** Returned once when an admin creates or resets a staff account. Never stored by the app. */
export interface CreatedStaff { userId: string; name: string; email: string; temporaryPassword: string; }

export interface ActivityRow { id: number; at: string; actor: string; action: string; summary: string; }

// ---------- Reports ----------

export interface Distribution { average: number | null; median: number | null; p90: number | null; }
export interface DayPoint { day: string; serials: number; seen: number; noShows: number; }
export interface HourPoint { hour: number; called: number; }
export interface DoctorPerformance {
  doctorId: string; name: string; specialty: string; sessions: number; serials: number; seen: number; noShows: number;
  noShowRate: number | null; averageConsultMinutes: number | null; averageWaitMinutes: number | null; averageStartDelayMinutes: number | null;
}
export interface ChamberPerformance {
  chamberId: string; name: string; sessions: number; serials: number; seen: number; noShows: number;
  noShowRate: number | null; averageWaitMinutes: number | null; utilisation: number | null;
}
export interface AnalyticsReport {
  from: string; to: string; sessions: number; serials: number; seen: number; noShows: number; cancelled: number; noShowRate: number | null;
  bookedInApp: number; walkIns: number; phoneBookings: number; uniquePatients: number; newPatients: number; returningPatients: number;
  waitMinutes: Distribution; consultMinutes: Distribution; averageStartDelayMinutes: number | null;
  daily: DayPoint[]; peakHours: HourPoint[]; doctors: DoctorPerformance[]; chambers: ChamberPerformance[];
}
export interface SessionReportRow {
  sessionId: string; scheduledStart: string; doctor: string; chamber: string; status: string; serials: number; seen: number; noShows: number;
  startDelayMinutes: number | null; durationMinutes: number | null; averageWaitMinutes: number | null;
}
export interface Page<T> { total: number; page: number; pageSize: number; rows: T[]; }
export interface SessionPatientRow {
  entryId: string; tokenNo: number; patientName: string; source: string; status: string; bookedAt: string; checkedInAt: string | null;
  calledAt: string | null; completedAt: string | null; waitMinutes: number | null; consultMinutes: number | null;
}
export interface ActivityItem { at: string; type: string; actor: string; tokenNo: number | null; }
export interface SessionReportDetail {
  sessionId: string; doctor: string; chamber: string; status: string; scheduledStart: string; scheduledEnd: string; startedAt: string | null;
  closedAt: string | null; paceSeconds: number; requiresCheckIn: boolean; patients: SessionPatientRow[]; activity: ActivityItem[];
}
export interface PatientReportRow {
  patientId: string; name: string; phone: string | null; kind: string; visits: number; seen: number; noShows: number; firstVisit: string; lastVisit: string;
}
export interface PatientVisit {
  sessionId: string; scheduledStart: string; doctor: string; chamber: string; tokenNo: number; status: string; source: string;
  calledAt: string | null; waitMinutes: number | null; consultMinutes: number | null;
}
export interface PatientHistory {
  patientId: string; name: string; phone: string | null; kind: string; visits: number; seen: number; noShows: number; noShowRate: number | null;
  visitList: PatientVisit[];
}
export interface ReportFilter { from: string; to: string; doctorId: string | null; chamberId: string | null; }

export interface PersonOption { patientId: string; name: string; relation: string; }
export type Weekday = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';
export interface ScheduleRow { id: string; doctorId: string; doctor: string; chamberId: string; chamber: string; day: Weekday; startTime: string; durationMinutes: number; maxPatients: number; }

// ---------- Doctors (discovery) ----------
export interface SpecialtyView { key: string; name: string; category: string; icon: string; conditions: string[]; doctors: number; }
export interface CatalogueView { categories: string[]; specialties: SpecialtyView[]; areas: string[]; }
export interface ChamberInfo { id: string; name: string; address: string; area: string | null; latitude: number | null; longitude: number | null; distanceKm: number | null; }
export interface UpcomingSession { sessionId: string; start: string; end: string; chamberId: string; chamber: string; area: string | null; status: SessionStatus; booked: number; maxPatients: number; nowServing: number | null; }
export interface DoctorCard {
  doctorId: string; name: string; qualifications: string | null; specialtyKey: string; specialty: string; experienceYears: number | null;
  gender: string | null; fee: number | null; languages: string | null; photoUrl: string | null; chambers: ChamberInfo[];
  nextSession: UpcomingSession | null; upcomingSessions: number;
}
export interface DoctorProfile {
  doctorId: string; name: string; qualifications: string | null; specialtyKey: string; specialty: string; category: string; experienceYears: number | null;
  gender: string | null; fee: number | null; languages: string | null; bio: string | null; registrationNo: string; photoUrl: string | null;
  treatsConditions: string[]; chambers: ChamberInfo[]; sessions: UpcomingSession[]; weeklySittings: WeeklySitting[];
}
/** A regular weekly sitting in the chamber's local time; day is the .NET DayOfWeek name. */
export interface WeeklySitting { chamberId: string; day: string; start: string; end: string; }
export interface DoctorSearch { q?: string; specialty?: string; category?: string; gender?: string; when?: string; maxFee?: number | null;
  area?: string; lat?: number; lng?: number; sort?: 'soonest' | 'nearest'; }
export interface MyDoctorProfile {
  fullName: string; specialtyKey: string; qualifications: string | null; practiceSinceYear: number | null; bio: string | null;
  languages: string | null; consultationFee: number | null; gender: string | null; registrationNo: string;
}

// ---------- Billing ----------
export interface PlanView {
  key: string; name: string; audience: 'Doctor' | 'Hospital'; tagline: string; monthlyPriceBdt: number; annualPriceBdt: number;
  maxDoctors: number; maxChambers: number; smsPerMonth: number; support: string; features: string[];
}
export interface InvoiceView {
  id: string; number: string; plan: string; cycle: string; periodStart: string; periodEnd: string; amountBdt: number; status: 'Open' | 'Paid' | 'Void';
  issuedAt: string; dueAt: string; paidAt: string | null; paymentReference: string | null;
}
export interface BillingOverview {
  status: 'Trialing' | 'Active' | 'PastDue' | 'Suspended' | 'Cancelled'; plan: PlanView; cycle: 'Monthly' | 'Annual'; trialEndsAt: string | null;
  currentPeriodEnd: string | null; doctorsUsed: number; chambersUsed: number; invoices: InvoiceView[]; paymentInstructions: string; availablePlans: PlanView[];
}
export interface TenantRow {
  organizationId: string; name: string; kind: string; plan: string; cycle: string; status: string; trialEndsAt: string | null; currentPeriodEnd: string | null;
  doctors: number; chambers: number; serialsLast30Days: number; openInvoicesBdt: number; monthlyValueBdt: number; since: string | null;
}
export interface PlatformOverview {
  customers: number; trialing: number; active: number; pastDue: number; suspended: number; monthlyRecurringRevenueBdt: number;
  openInvoicesBdt: number; serialsLast30Days: number; tenants: TenantRow[];
}
export interface PlatformInvoiceRow { invoice: InvoiceView; organizationId: string; organization: string; }
export interface SignUpRequest {
  kind: 'Doctor' | 'Hospital'; planKey: string; cycle: 'Monthly' | 'Annual'; organizationName: string; fullName: string; email: string; password: string;
  specialtyKey: string | null; registrationNo: string | null; chamberName: string | null; chamberAddress: string | null;
}
