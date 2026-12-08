import { EmgFinalAccount } from 'api/emg';
import { resolveCashBalanceStatus } from './FinancialSummary';

export type WorkSectionKey = 'movements' | 'excavation' | 'concrete' | 'steel' | 'finishing';

export type SectionFinancialSummary = {
  sectionKey: WorkSectionKey;
  totalWorks: number | null;
  totalPayments: number | null;
  cashBalance: number | null;
  cashBalanceStatus: string;
  unresolved: boolean;
  source: 'backend-section' | 'final-account-categories' | 'unavailable';
};

const SECTION_CATEGORY_KEYS: Record<WorkSectionKey, string[]> = {
  movements: ['الموقع', 'أعمال الموقع'],
  excavation: ['العرب', 'الحفر', 'أعمال الحفر'],
  concrete: ['المحطة', 'المقاول', 'الخرسانات'],
  steel: ['الحديد'],
  finishing: ['الجبس', 'السباكة', 'الكهرباء', 'المحارة', 'الأرضيات', 'المباني', 'العزل', 'التشطيبات', 'باقي المصنعيات', 'غير محدد']
};

export function extractCategoryFinancialSummary(
  account: Pick<EmgFinalAccount, 'sections'> | null | undefined,
  categoryName: string,
  currency = 'EGP'
): SectionFinancialSummary {
  const normalized = categoryName.trim();
  if (!account?.sections || !normalized) {
    return extractSectionFinancialSummary(null, 'finishing', currency);
  }
  const rows = account.sections.filter((row) => row.currency === currency && row.category.trim() === normalized);
  if (!rows.length) {
    return {
      sectionKey: 'finishing',
      totalWorks: 0,
      totalPayments: 0,
      cashBalance: 0,
      cashBalanceStatus: resolveCashBalanceStatus(0),
      unresolved: false,
      source: 'backend-section'
    };
  }
  const totalWorks = rows.reduce((sum, row) => sum + row.works, 0);
  const totalPayments = rows.reduce((sum, row) => sum + (row.recognizedFunding ?? row.allocatedFunding), 0);
  const cashBalance = rows.some(row => row.clientBalance == null && row.recognizedFunding == null)
    ? totalPayments - totalWorks
    : rows.reduce((sum, row) => sum + (row.clientBalance ?? ((row.recognizedFunding ?? row.allocatedFunding) - row.works)), 0);
  const fundingUnknown = rows.some((row) => row.fundingUnknown);
  return {
    sectionKey: 'finishing',
    totalWorks,
    totalPayments: fundingUnknown ? null : totalPayments,
    cashBalance: fundingUnknown ? null : cashBalance,
    cashBalanceStatus: resolveCashBalanceStatus(cashBalance),
    unresolved: false,
    source: 'backend-section'
  };
}

export function extractSectionFinancialSummary(
  account: Pick<EmgFinalAccount, 'sections'> | null | undefined,
  sectionKey: WorkSectionKey,
  currency = 'EGP'
): SectionFinancialSummary {
  if (!account?.sections) {
    return {
      sectionKey,
      totalWorks: null,
      totalPayments: null,
      cashBalance: null,
      cashBalanceStatus: 'قيد المطابقة',
      unresolved: true,
      source: 'unavailable'
    };
  }

  const keys = SECTION_CATEGORY_KEYS[sectionKey];
  const rows = account.sections.filter(row => row.currency === currency && (row.sectionKey ? row.sectionKey === sectionKey : keys.includes(row.category)));
  if (!rows.length) return extractSectionFinancialSummary(null, sectionKey, currency);
  const totalWorks = rows.reduce((sum, row) => sum + row.works, 0);
  const totalPayments = rows.reduce((sum, row) => sum + (row.recognizedFunding ?? row.allocatedFunding), 0);
  const cashBalance = rows.some(row => row.clientBalance == null && row.recognizedFunding == null)
    ? totalPayments - totalWorks
    : rows.reduce((sum, row) => sum + (row.clientBalance ?? ((row.recognizedFunding ?? row.allocatedFunding) - row.works)), 0);

  return {
    sectionKey,
    totalWorks,
    totalPayments: rows.some(row => row.fundingUnknown) ? null : totalPayments,
    cashBalance: rows.some(row => row.fundingUnknown) ? null : cashBalance,
    cashBalanceStatus: resolveCashBalanceStatus(cashBalance),
    unresolved: false,
    source: 'backend-section'
  };
}
