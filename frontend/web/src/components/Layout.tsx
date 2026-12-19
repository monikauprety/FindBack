import { useEffect, useState, type ReactNode } from 'react';
import { Link, NavLink, Navigate, useLocation } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { useAuth } from '../lib/auth';
import { notificationsApi } from '../lib/endpoints';
import { Icon, Mark } from './Icon';
import { Loading } from './ui';
import { GridMotionToggle } from './GridField';
import { setTheme, useTheme } from '../lib/theme';

/** Switches between the light and dark colours; the icon shows the theme it switches to. */
function ThemeToggle() {
  const theme = useTheme();
  const next = theme === 'dark' ? 'light' : 'dark';
  const label = next === 'dark' ? 'Switch to dark mode' : 'Switch to light mode';
  return (
    <button type="button" className="theme-toggle" data-theme-toggle aria-label={label} title={label} onClick={() => setTheme(next)}>
      <Icon name={next === 'dark' ? 'moon' : 'sun'} size={20} />
    </button>
  );
}

function OfflineBar() {
  const [offline, setOffline] = useState(!navigator.onLine);
  useEffect(() => {
    const on = () => setOffline(false);
    const off = () => setOffline(true);
    window.addEventListener('online', on);
    window.addEventListener('offline', off);
    return () => { window.removeEventListener('online', on); window.removeEventListener('offline', off); };
  }, []);
  return offline ? <div className="offline" role="status">You are offline. Nothing can be sent until the connection is back.</div> : null;
}

function UnreadBadge() {
  const q = useQuery({ queryKey: ['unread-count'], queryFn: notificationsApi.unreadCount, refetchInterval: 60_000 });
  const n = q.data?.count ?? 0;
  return n > 0 ? <span className="badge-count" aria-label={`${n} unread`}>{n > 99 ? '99+' : n}</span> : null;
}

/** Visitors: what FindBack is and a way to search, beside the logo; sign-in and sign-up in the right-hand corner. */
function GuestNav() {
  return (
    <nav className="mainnav nav-guest" aria-label="Main">
      <ul className="nav-links">
        <li><NavLink to="/how-it-works">How it works</NavLink></li>
        <li><Link to="/register?next=/search">Search the register</Link></li>
      </ul>
      <div className="nav-account">
        <NavLink to="/sign-in" className="nav-signin">Sign in</NavLink>
        <Link to="/register" className="btn btn-sm"><span className="label-long">Create account</span><span className="label-short">Sign up</span></Link>
      </div>
    </nav>
  );
}

const initial = (name?: string) => (name?.trim()[0] ?? '?').toUpperCase();

/**
 * Signed-in people. Wide screens: desk, search and notices beside the logo; in the right-hand corner the two report
 * actions in their colours and the account button. Phones: the links become a bar along the bottom edge, with one
 * "Report" entry and "Account".
 */
function AppNav({ name }: { name?: string }) {
  return (
    <nav className="mainnav nav-app" aria-label="Main">
      <ul className="nav-links">
        <li><NavLink to="/desk"><Icon name="ledger" className="nav-icon" />My desk</NavLink></li>
        <li><NavLink to="/search"><Icon name="search" className="nav-icon" />Search</NavLink></li>
        <li className="nav-phone-only"><NavLink to="/report"><Icon name="plus" className="nav-icon" />Report</NavLink></li>
        <li><NavLink to="/notifications"><Icon name="bell" className="nav-icon" />Notices<UnreadBadge /></NavLink></li>
        <li className="nav-phone-only"><NavLink to="/account"><Icon name="user" className="nav-icon" />Account</NavLink></li>
      </ul>
      <div className="nav-account">
        <div className="nav-report" role="group" aria-label="New report">
          <Link to="/report/lost/new" className="btn btn-sm btn-lost"><Icon name="plus" size={16} className="nav-report-plus" /><span className="nav-report-word">Report </span>lost</Link>
          <Link to="/report/found/new" className="btn btn-sm btn-found"><Icon name="plus" size={16} className="nav-report-plus" /><span className="nav-report-word">Report </span>found</Link>
        </div>
        <NavLink to="/account" className="nav-avatar" aria-label="Account" title={name ? `${name}: account` : 'Account'}>
          <span aria-hidden="true">{initial(name)}</span>
        </NavLink>
      </div>
    </nav>
  );
}

export function Layout({ children }: { children: ReactNode }) {
  const { status, user } = useAuth();
  const { pathname } = useLocation();
  const signedIn = status === 'signedIn';
  const home = pathname === '/' && !signedIn;
  return (
    <>
      <a className="skip" href="#main">Skip to content</a>
      <OfflineBar />
      <header className="masthead">
        <div className="masthead-inner">
          <Link to={signedIn ? '/desk' : '/'} className="wordmark" aria-label="FindBack home">
            <Mark />
            <span className="wordmark-name">FindBack</span>
          </Link>
          {signedIn ? <AppNav name={user?.fullName} /> : <GuestNav />}
          <ThemeToggle />
        </div>
      </header>
      <main id="main" className={`page${signedIn ? ' page-app' : ''}${home ? ' page-home' : ''}`}>{children}</main>
      <footer className={`footer${signedIn ? ' footer-app' : ''}`}>
        <div className="footer-inner">
          <div className="footer-brand">
            <span className="footer-mark"><Mark size={24} /><strong className="wordmark-name small-name">FindBack</strong></span>
            <p className="small">Lost and found, in one place. It suggests possible matches; it does not decide who owns an item.</p>
          </div>
          <nav className="footer-links" aria-label="Footer">
            <Link to="/how-it-works">How it works and safety</Link>
            <Link to="/privacy">Privacy</Link>
            <a href={`${import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:5080'}/account-deletion`}>Delete an account</a>
            {home ? <GridMotionToggle /> : null}
          </nav>
        </div>
      </footer>
    </>
  );
}

/** Pages that need a signed-in user. Also marks them noindex for search engines. */
export function RequireAuth({ children }: { children: ReactNode }) {
  const { status } = useAuth();
  const location = useLocation();
  useEffect(() => {
    const meta = document.querySelector('meta[name="robots"]');
    const previous = meta?.getAttribute('content');
    meta?.setAttribute('content', 'noindex, nofollow, noarchive, noimageindex, noai, noimageai');
    return () => { if (previous) meta?.setAttribute('content', previous); };
  }, []);
  if (status === 'restoring') return <Loading label="Opening your desk" />;
  if (status === 'signedOut') return <Navigate to="/sign-in" replace state={{ from: location.pathname + location.search }} />;
  return <>{children}</>;
}

/** Only same-site paths are followed after sign-in (no open redirects through ?next=). */
export function safeNext(path: string | null | undefined): string | null {
  return path && path.startsWith('/') && !path.startsWith('//') && !path.startsWith('/\\') ? path : null;
}

/**
 * Account pages for signed-out visitors. Once signed in, go where the visitor was heading (?next= or the page that
 * sent them to sign in). Signing in re-renders this guard before the page's own navigate() runs, so the guard must
 * pick the same destination or the visitor ends up on the desk instead.
 */
export function GuestOnly({ children }: { children: ReactNode }) {
  const { status } = useAuth();
  const location = useLocation();
  if (status === 'restoring') return <Loading />;
  if (status === 'signedIn') {
    const next = safeNext(new URLSearchParams(location.search).get('next')) ?? safeNext((location.state as { from?: string } | null)?.from);
    return <Navigate to={next ?? '/desk'} replace />;
  }
  return <>{children}</>;
}
