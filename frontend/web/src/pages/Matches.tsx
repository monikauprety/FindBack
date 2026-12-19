import { useQuery } from '@tanstack/react-query';
import { reportsApi } from '../lib/endpoints';
import { BackLink, ErrorBox, Loading, Notice, reportPath, useTitle } from '../components/ui';
import { MatchList } from './Desk';
import { useReportParams } from './ReportDetail';

export function ReportMatchesPage() {
  useTitle('Possible matches');
  const { type, id } = useReportParams();
  const q = useQuery({ queryKey: ['report-matches', type, id], queryFn: () => reportsApi.matches(type, id) });
  return (
    <div className="stack" style={{ maxWidth: 820 }}>
      <BackLink to={reportPath(type, id)}>Back to the report</BackLink>
      <h1>Possible matches</h1>
      <Notice>Each suggestion lists the reasons it was made. Look for details only the owner would know before anything changes hands.</Notice>
      {q.isLoading ? <Loading /> : q.error ? <ErrorBox error={q.error} retry={() => void q.refetch()} /> : <MatchList matches={q.data ?? []} />}
    </div>
  );
}
