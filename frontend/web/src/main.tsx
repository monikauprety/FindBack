import { StrictMode, Suspense, lazy, type ReactElement } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { ApiError } from './lib/api';
import { AuthProvider } from './lib/auth';
import { GuestOnly, Layout, RequireAuth } from './components/Layout';
import { ErrorBoundary } from './components/ErrorBoundary';
import { HowItWorksPage, LandingPage, NotFoundPage, PrivacyPage } from './pages/Public';
import { Loading } from './components/ui';
import './styles.css';

// Sign-in pages (they carry the Firebase SDK) and signed-in pages are split out so the public start page loads quickly.
const SignInPage = lazy(() => import('./pages/Auth').then((m) => ({ default: m.SignInPage })));
const RegisterPage = lazy(() => import('./pages/Auth').then((m) => ({ default: m.RegisterPage })));
const VerifyPage = lazy(() => import('./pages/Auth').then((m) => ({ default: m.VerifyPage })));
const AddEmailPage = lazy(() => import('./pages/Auth').then((m) => ({ default: m.AddEmailPage })));
const FinishPage = lazy(() => import('./pages/Auth').then((m) => ({ default: m.FinishPage })));
const ForgotPage = lazy(() => import('./pages/Auth').then((m) => ({ default: m.ForgotPage })));
const DeskPage = lazy(() => import('./pages/Desk').then((m) => ({ default: m.DeskPage })));
const SearchPage = lazy(() => import('./pages/Search').then((m) => ({ default: m.SearchPage })));
const ReportChooserPage = lazy(() => import('./pages/ReportForm').then((m) => ({ default: m.ReportChooserPage })));
const ReportFormPage = lazy(() => import('./pages/ReportForm').then((m) => ({ default: m.ReportFormPage })));
const ReportDetailPage = lazy(() => import('./pages/ReportDetail').then((m) => ({ default: m.ReportDetailPage })));
const PhotosPage = lazy(() => import('./pages/Photos').then((m) => ({ default: m.PhotosPage })));
const ReportMatchesPage = lazy(() => import('./pages/Matches').then((m) => ({ default: m.ReportMatchesPage })));
const ClaimDetailPage = lazy(() => import('./pages/Claims').then((m) => ({ default: m.ClaimDetailPage })));
const ClaimFormPage = lazy(() => import('./pages/Claims').then((m) => ({ default: m.ClaimFormPage })));
const FlagPage = lazy(() => import('./pages/Claims').then((m) => ({ default: m.FlagPage })));
const HistoryPage = lazy(() => import('./pages/Claims').then((m) => ({ default: m.HistoryPage })));
const ReportClaimsPage = lazy(() => import('./pages/Claims').then((m) => ({ default: m.ReportClaimsPage })));
const NotificationsPage = lazy(() => import('./pages/Notifications').then((m) => ({ default: m.NotificationsPage })));
const AccountPage = lazy(() => import('./pages/Account').then((m) => ({ default: m.AccountPage })));

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      refetchOnWindowFocus: false,
      retry: (n, e) => !(e instanceof ApiError && e.status >= 400 && e.status < 500) && n < 2,
    },
  },
});

const guard = (el: ReactElement) => <RequireAuth><Suspense fallback={<Loading />}>{el}</Suspense></RequireAuth>;
const guest = (el: ReactElement) => <GuestOnly><Suspense fallback={<Loading />}>{el}</Suspense></GuestOnly>;

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ErrorBoundary>
    <QueryClientProvider client={queryClient}>
      <BrowserRouter>
        <AuthProvider>
          <Layout>
            <Routes>
              <Route path="/" element={guest(<LandingPage />)} />
              <Route path="/how-it-works" element={<HowItWorksPage />} />
              <Route path="/privacy" element={<PrivacyPage />} />
              <Route path="/sign-in" element={guest(<SignInPage />)} />
              <Route path="/register" element={guest(<RegisterPage />)} />
              <Route path="/verify" element={guest(<VerifyPage />)} />
              <Route path="/add-email" element={guest(<AddEmailPage />)} />
              <Route path="/finish" element={guest(<FinishPage />)} />
              <Route path="/forgot-password" element={guest(<ForgotPage />)} />
              <Route path="/reset-password" element={<Navigate to="/forgot-password" replace />} />

              <Route path="/desk" element={guard(<DeskPage />)} />
              <Route path="/desk/:tab" element={guard(<DeskPage />)} />
              <Route path="/search" element={guard(<SearchPage />)} />
              <Route path="/report" element={guard(<ReportChooserPage />)} />
              <Route path="/report/:type/new" element={guard(<ReportFormPage />)} />
              <Route path="/r/:type/:id" element={guard(<ReportDetailPage />)} />
              <Route path="/r/:type/:id/edit" element={guard(<ReportFormPage />)} />
              <Route path="/r/:type/:id/photos" element={guard(<PhotosPage />)} />
              <Route path="/r/:type/:id/matches" element={guard(<ReportMatchesPage />)} />
              <Route path="/r/:type/:id/claims" element={guard(<ReportClaimsPage />)} />
              <Route path="/r/:type/:id/history" element={guard(<HistoryPage />)} />
              <Route path="/r/:type/:id/claim" element={guard(<ClaimFormPage />)} />
              <Route path="/r/:type/:id/flag" element={guard(<FlagPage />)} />
              <Route path="/claims/:id" element={guard(<ClaimDetailPage />)} />
              <Route path="/notifications" element={guard(<NotificationsPage />)} />
              <Route path="/account" element={guard(<AccountPage />)} />
              <Route path="/home" element={<Navigate to="/desk" replace />} />
              <Route path="*" element={<NotFoundPage />} />
            </Routes>
          </Layout>
        </AuthProvider>
      </BrowserRouter>
    </QueryClientProvider>
    </ErrorBoundary>
  </StrictMode>,
);
