import { Routes } from '@angular/router';
import { adminGuard, homeRedirect, passwordGuard, patientGuard, platformGuard, signedInGuard, signedOutGuard, staffGuard } from './core/auth';

export const routes: Routes = [
  { path: '', pathMatch: 'full', canActivate: [homeRedirect], children: [] },
  { path: 'login', loadComponent: () => import('./pages/login').then((m) => m.LoginPage), title: 'Sign in · ChamberQ' },
  { path: 'pricing', loadComponent: () => import('./pages/pricing').then((m) => m.PricingPage), title: 'Pricing · ChamberQ' },
  { path: 'signup', canActivate: [signedOutGuard], loadComponent: () => import('./pages/signup').then((m) => m.SignUpPage), title: 'Start free trial · ChamberQ' },
  { path: 'patient', canActivate: [patientGuard], loadComponent: () => import('./pages/patient').then((m) => m.PatientPage), title: 'My serials · ChamberQ' },
  { path: 'patient/doctors/:id', canActivate: [patientGuard], loadComponent: () => import('./pages/doctor-profile').then((m) => m.DoctorProfilePage), title: 'Doctor · ChamberQ' },
  { path: 'platform', canActivate: [platformGuard], loadComponent: () => import('./pages/platform').then((m) => m.PlatformPage), title: 'Platform console · ChamberQ' },
  { path: 'chamber', canActivate: [staffGuard], loadComponent: () => import('./pages/chamber').then((m) => m.ChamberPage), title: 'Chamber · ChamberQ' },
  {
    path: 'admin',
    canActivate: [adminGuard],
    loadComponent: () => import('./admin/admin-shell').then((m) => m.AdminShell),
    children: [
      { path: '', loadComponent: () => import('./admin/overview').then((m) => m.AdminOverviewPage), title: 'Overview · ChamberQ admin' },
      { path: 'reports', loadComponent: () => import('./admin/reports').then((m) => m.AdminReportsPage), title: 'Reports · ChamberQ admin' },
      { path: 'sessions', loadComponent: () => import('./admin/sessions').then((m) => m.AdminSessionsPage), title: 'Sessions · ChamberQ admin' },
      { path: 'sessions/:id', loadComponent: () => import('./admin/session-detail').then((m) => m.AdminSessionDetailPage), title: 'Session · ChamberQ admin' },
      { path: 'patients', loadComponent: () => import('./admin/patients').then((m) => m.AdminPatientsPage), title: 'Patients · ChamberQ admin' },
      { path: 'patients/:id', loadComponent: () => import('./admin/patient-detail').then((m) => m.AdminPatientDetailPage), title: 'Patient · ChamberQ admin' },
      { path: 'doctors', loadComponent: () => import('./admin/doctors').then((m) => m.AdminDoctorsPage), title: 'Doctors · ChamberQ admin' },
      { path: 'schedules', loadComponent: () => import('./admin/schedules').then((m) => m.AdminSchedulesPage), title: 'Schedules · ChamberQ admin' },
      { path: 'assistants', loadComponent: () => import('./admin/assistants').then((m) => m.AdminAssistantsPage), title: 'Assistants · ChamberQ admin' },
      { path: 'chambers', loadComponent: () => import('./admin/chambers').then((m) => m.AdminChambersPage), title: 'Chambers · ChamberQ admin' },
      { path: 'billing', loadComponent: () => import('./admin/billing').then((m) => m.AdminBillingPage), title: 'Plan and billing · ChamberQ admin' },
      { path: 'activity', loadComponent: () => import('./admin/activity').then((m) => m.AdminActivityPage), title: 'Audit log · ChamberQ admin' },
    ],
  },
  { path: 'profile', canActivate: [signedInGuard], loadComponent: () => import('./pages/profile').then((m) => m.ProfilePage), title: 'Edit profile · ChamberQ' },
  { path: 'account/password', canActivate: [passwordGuard], loadComponent: () => import('./pages/change-password').then((m) => m.ChangePasswordPage), title: 'Change password · ChamberQ' },
  { path: '**', redirectTo: '' },
];
