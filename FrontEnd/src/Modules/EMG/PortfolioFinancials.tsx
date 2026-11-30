import { Typography } from '@mui/material';
import type { EmgFinalAccount, EmgProject } from 'api/emg';
import FinancialSummary from './FinancialSummary';

export function portfolioFunding(projects: EmgProject[]) {
  const complete = projects.filter(project => !project.historicalFundingUnknown && project.totalPayments != null).length;
  const known = projects.flatMap(project => project.totalPayments == null ? [] : [project.totalPayments]);
  const partial = complete < projects.length;
  return {
    partial,
    amount: known.length || !projects.length ? known.reduce((sum, amount) => sum + amount, 0) : null,
    caption: partial
      ? `الدفعات المثبتة فقط بالجنيه المصري · التمويل مكتمل في ${complete} من ${projects.length} مشروع`
      : 'إجمالي دفعات تمويل الأعمال المثبتة بالجنيه المصري'
  };
}

export function portfolioClientBalance(projects: EmgProject[]) {
  const verified = projects.filter((project) => {
    const balance = project.clientBalance ?? project.cashBalance;
    return !project.historicalFundingUnknown && balance != null && Number.isFinite(balance);
  });
  const unknownProjects = projects
    .filter((project) => !verified.includes(project))
    .map((project) => ({
      name: project.name,
      reason: project.historicalFundingBasis?.trim() === 'conflicting_ownership'
        ? 'تعارض في إسناد التمويل التاريخي'
        : project.historicalFundingBasis?.trim() || (project.historicalFundingUnknown ? 'بيانات التمويل التاريخية غير مكتملة' : 'رصيد العميل غير متاح')
    }));
  const total = verified.reduce((sum, project) => sum + (project.clientBalance ?? project.cashBalance ?? 0), 0);
  const totalProjects = projects.length;

  return {
    amount: verified.length > 0 ? total : null,
    verifiedProjects: verified.length,
    totalProjects,
    partial: verified.length > 0 && verified.length < totalProjects,
    allUnknown: totalProjects > 0 && verified.length === 0,
    coverageLabel: totalProjects > 0 ? `الرصيد مؤكد في ${verified.length} من ${totalProjects} مشروع` : 'لا توجد مشاريع متاحة',
    unknownProjects
  };
}

export function ForeignCurrencySummaries({ accounts }: { accounts: EmgFinalAccount['currencies'] }) {
  return <>{accounts?.filter(row => row.currency !== 'EGP').map(row => (
    <div key={row.currency}>
      <FinancialSummary layout="compact" currency={row.currency} totalWorks={row.works} totalPayments={row.payments} cashBalance={row.cashBalance} />
      {row.referenceTransfers !== 0 && <Typography variant="caption" color="text.secondary">
        تفاصيل تحويلات مرجعية · {row.referenceTransfers.toLocaleString('en-US')} {row.currency}
      </Typography>}
    </div>
  ))}</>;
}
