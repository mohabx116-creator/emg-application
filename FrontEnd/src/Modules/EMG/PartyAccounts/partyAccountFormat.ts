import { formatEmgMoney } from 'utils/emgFormatting';

export const CURRENCY_OPTIONS = ['', 'EGP', 'USD', 'EUR', 'SAR'] as const;

export const CURRENCY_LABELS: Record<string, string> = {
  '': 'كل العملات',
  EGP: 'جنيه مصري (EGP)',
  USD: 'دولار أمريكي (USD)',
  EUR: 'يورو (EUR)',
  SAR: 'ريال سعودي (SAR)'
};

export const PARTY_CATEGORY_LABELS: Record<string, string> = {
  '': 'الكل',
  obligations: 'الالتزامات والتوريدات',
  payments: 'المدفوعات',
  reservations: 'تمويل الحجوزات',
  'reservation-deliveries': 'استلامات الحجوزات',
  invoices: 'الفواتير (للعرض فقط)',
  'invoice-components': 'بنود الفواتير (للعرض فقط)',
  statements: 'الكشوف (للعرض فقط)',
  'statement-lines': 'بنود الكشوف (للعرض فقط)',
  deductions: 'الخصومات',
  contracts: 'العقود (للعرض فقط)',
  'contract-items': 'بنود العقود (للعرض فقط)',
  refund: 'المبالغ المستردة',
  credit: 'الرصيد الدائن المحتفظ به',
  'credit-consumption': 'تطبيق الرصيد الدائن',
  reallocation: 'إعادة التخصيص',
  reversal: 'إلغاء دفعة بالخطأ',
  corrections: 'التصحيحات',
  cancellations: 'الإلغاءات',
  historical: 'السجل التاريخي'
};

export const PARTY_SOURCE_TYPE_LABELS: Record<string, string> = {
  'supplier-supply': 'توريدة مورد',
  'supplier-payment': 'دفعة مورد',
  'supplier-invoice': 'فاتورة مورد',
  'supplier-invoice-line': 'بند فاتورة مورد',
  'supplier-reservation': 'حجز خامة / دفعة مقدمة',
  'supplier-reservation-funding': 'تمويل حجز خامة',
  'supplier-reservation-delivery': 'استلام من حجز خامة',
  'contractor-payment': 'دفعة مقاول',
  'contractor-statement': 'كشف مقاول',
  'contractor-statement-line': 'بند كشف مقاول',
  'contractor-deduction': 'خصم كشف مقاول',
  'contractor-contract': 'عقد مقاول',
  'contractor-contract-item': 'بند عقد مقاول',
  'site-movement': 'حركة موقع',
  excavation: 'أعمال حفر',
  concrete: 'أعمال خرسانة',
  steel: 'أعمال حديد',
  finishing: 'أعمال تشطيبات',
  'financial-resolution': 'تسوية / معالجة مالية',
  'historical-work': 'عمل تاريخي',
  'historical-settlement': 'تسوية تاريخية',
  'security-audit': 'سجل تدقيق مالي'
};

export const DISPLAY_ONLY_CATEGORIES = new Set([
  'invoices',
  'invoice-components',
  'statements',
  'statement-lines',
  'contracts',
  'contract-items'
]);

export function formatPartyMoney(value: number | null | undefined, currency: string): string {
  if (value === null || value === undefined || !Number.isFinite(value)) return 'غير متاح';
  return formatEmgMoney(value, currency);
}

export function formatPartyQty(value: number | null | undefined, unit?: string): string {
  if (value === null || value === undefined || !Number.isFinite(value)) return '—';
  const formatted = new Intl.NumberFormat('en-US', { maximumFractionDigits: 3 }).format(value);
  return unit ? `${formatted} ${unit}` : formatted;
}

export function getAccountStatusMeta(status: string): { label: string; color: 'error' | 'info' | 'success' | 'default' } {
  if (status === 'outstanding') return { label: 'مستحق علينا', color: 'error' };
  if (status === 'credit') return { label: 'رصيد لصالحنا', color: 'info' };
  if (status === 'settled') return { label: 'مسوّى', color: 'success' };
  return { label: status || '—', color: 'default' };
}

export function getPartyErrorMessage(error: unknown, fallback: string): string {
  const err = error as { response?: { status?: number; data?: { message?: string } }; message?: string };
  if (err?.response?.status === 404) return 'الحساب أو المشروع المطلوب غير موجود أو غير مصرح لك بالوصول إليه.';
  if (err?.response?.status === 403) return 'ليست لديك صلاحية للوصول إلى هذا الحساب أو المشروع.';
  return err?.response?.data?.message || err?.message || fallback;
}
