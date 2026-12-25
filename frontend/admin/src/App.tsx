import { useState } from 'react';
import { NavLink, Navigate, Route, Routes } from 'react-router-dom';
import { useAuth } from './lib/auth';
import { Loading, ThemeToggle } from './lib/ui';
import { LoginPage } from './pages/LoginPage';
import { DashboardPage } from './pages/DashboardPage';
import { UsersPage } from './pages/UsersPage';
import { ReportsPage } from './pages/ReportsPage';
import { ReportDetailPage } from './pages/ReportDetailPage';
import { FlagsPage } from './pages/FlagsPage';
import { ClaimsPage } from './pages/ClaimsPage';
import { CategoriesPage } from './pages/CategoriesPage';
import { PlacesPage } from './pages/PlacesPage';
import { MatchingPage } from './pages/MatchingPage';
import { JobsPage } from './pages/JobsPage';
import { AuditPage } from './pages/AuditPage';

const NAV = [
  { to: '/', label: 'Overview', end: true },
  { to: '/flags', label: 'Flags' },
  { to: '/claims', label: 'Claims' },
  { to: '/reports', label: 'Reports' },
  { to: '/users', label: 'Users' },
  { to: '/categories', label: 'Categories' },
  { to: '/places', label: 'Places' },
  { to: '/matching', label: 'Matching' },
  { to: '/jobs', label: 'Jobs' },
  { to: '/audit', label: 'Audit log' },
];

export function App() {
  const { user, restoring, logout } = useAuth();
  const [menuOpen, setMenuOpen] = useState(false);

  if (restoring) return <Loading label="Restoring session…" />;
  if (!user) return <LoginPage />;

  return (
    <div className="shell">
      <header className="topbar">
        <button className="btn btn-ghost menu-toggle" aria-expanded={menuOpen} aria-controls="sidenav" onClick={() => setMenuOpen((o) => !o)}>
          Menu
        </button>
        <span className="brand">
          <img src="/favicon.svg" alt="" width={26} height={26} /> <span className="brand-name">FindBack</span> <small>Moderation desk</small>
        </span>
        <span className="topbar-user">{user.fullName}</span>
        <button className="btn btn-ghost" onClick={() => void logout()}>
          Sign out
        </button>
        <ThemeToggle />
      </header>
      <nav id="sidenav" className={`sidenav ${menuOpen ? 'open' : ''}`} aria-label="Admin sections">
        {NAV.map((n) => (
          <NavLink key={n.to} to={n.to} end={n.end} onClick={() => setMenuOpen(false)}>
            {n.label}
          </NavLink>
        ))}
      </nav>
      <main className="content">
        <Routes>
          <Route path="/" element={<DashboardPage />} />
          <Route path="/flags" element={<FlagsPage />} />
          <Route path="/claims" element={<ClaimsPage />} />
          <Route path="/reports" element={<ReportsPage />} />
          <Route path="/reports/:type/:id" element={<ReportDetailPage />} />
          <Route path="/users" element={<UsersPage />} />
          <Route path="/categories" element={<CategoriesPage />} />
          <Route path="/places" element={<PlacesPage />} />
          <Route path="/matching" element={<MatchingPage />} />
          <Route path="/jobs" element={<JobsPage />} />
          <Route path="/audit" element={<AuditPage />} />
          <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      </main>
    </div>
  );
}
