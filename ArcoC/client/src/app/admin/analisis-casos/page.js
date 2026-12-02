import CaseAnalyticsView from './CaseAnalyticsView';

export const metadata = {
  title: 'Análisis por caso clínico | C-Arm Master',
};

// La promoción llega en la URL (/admin/analisis-casos?cohort=…) y la vista pide los datos con la
// sesión del admin (GET /api/admin/analytics/cases).
export default async function CaseAnalyticsPage({ searchParams }) {
  const { cohort } = await searchParams;
  return <CaseAnalyticsView cohort={typeof cohort === 'string' ? cohort : null} />;
}
