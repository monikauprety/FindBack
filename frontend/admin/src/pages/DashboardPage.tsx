import { useQuery } from '@tanstack/react-query';
import { Link } from 'react-router-dom';
import type { Stats } from '@shared/api-types';
import { api } from '../lib/api';
import { ErrorBanner, Loading, formatDate } from '../lib/ui';

export function DashboardPage() {
  const { data, error, isLoading } = useQuery({ queryKey: ['stats'], queryFn: () => api<Stats>('/api/admin/stats') });

  if (isLoading) return <Loading />;
  if (error || !data) return <ErrorBanner error={error} />;

  const tiles: { label: string; value: number; to?: string; alert?: boolean }[] = [
    { label: 'Pending flags', value: data.pendingFlags, to: '/flags', alert: data.pendingFlags > 0 },
    { label: 'Reported claims', value: data.reportedClaims, to: '/claims?show=reported', alert: data.reportedClaims > 0 },
    { label: 'Open lost reports', value: data.openLostReports, to: '/reports' },
    { label: 'Open found reports', value: data.openFoundReports, to: '/reports' },
    { label: 'Recovered / returned', value: data.recoveredReports },
    { label: 'Suggested matches', value: data.activeMatches },
    { label: 'Confirmed by both parties', value: data.confirmedMatches },
    { label: 'Pending claims', value: data.pendingClaims, to: '/claims?status=Pending' },
    { label: 'Accepted claims', value: data.acceptedClaims, to: '/claims?status=Accepted' },
    { label: 'Active users', value: data.activeUsers, to: '/users' },
    { label: 'Awaiting email verification', value: data.pendingVerificationUsers },
    { label: 'Deactivated users', value: data.deactivatedUsers },
    { label: 'Failed background jobs', value: data.failedJobs, to: '/jobs', alert: data.failedJobs > 0 },
  ];
  const max = Math.max(1, ...data.reportsLast30Days.map((d) => d.lost + d.found));

  return (
    <section>
      <h1>Platform activity</h1>
      <div className="tiles">
        {tiles.map((t) => {
          const body = (
            <>
              <span className="tile-value">{t.value.toLocaleString()}</span>
              <span className="tile-label">{t.label}</span>
            </>
          );
          return t.to ? (
            <Link key={t.label} to={t.to} className={`tile ${t.alert ? 'tile-alert' : ''}`}>
              {body}
            </Link>
          ) : (
            <div key={t.label} className="tile">
              {body}
            </div>
          );
        })}
      </div>

      <div className="card">
        <h2>New reports, last 30 days</h2>
        <div className="legend">
          <span className="swatch swatch-lost" /> Lost <span className="swatch swatch-found" /> Found
        </div>
        <div className="bars" role="img" aria-label="Daily new lost and found reports for the last 30 days">
          {data.reportsLast30Days.map((d) => (
            <div key={d.date} className="bar" title={`${formatDate(d.date)}: ${d.lost} lost, ${d.found} found`}>
              <div className="bar-found" style={{ height: `${(d.found / max) * 100}%` }} />
              <div className="bar-lost" style={{ height: `${(d.lost / max) * 100}%` }} />
            </div>
          ))}
        </div>
        <table className="sr-only">
          <caption>Daily new reports</caption>
          <thead>
            <tr><th>Date</th><th>Lost</th><th>Found</th></tr>
          </thead>
          <tbody>
            {data.reportsLast30Days.map((d) => (
              <tr key={d.date}><td>{d.date}</td><td>{d.lost}</td><td>{d.found}</td></tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}
