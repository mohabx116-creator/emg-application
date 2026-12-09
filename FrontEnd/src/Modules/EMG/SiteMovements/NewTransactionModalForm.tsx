import { FormEvent, useMemo, useRef, useState } from 'react';
import {
  Autocomplete,
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  CircularProgress,
  Collapse,
  Divider,
  Grid,
  IconButton,
  MenuItem,
  Stack,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import {
  IconArrowDown,
  IconArrowUp,
  IconCamera,
  IconCheck,
  IconCircleCheck,
  IconCircleMinus,
  IconFileTypePdf,
  IconHelmet,
  IconPhoto,
  IconPlus,
  IconReceipt,
  IconTrash,
  IconTruckDelivery,
  IconUpload,
  IconUserPlus,
  IconX
} from '@tabler/icons-react';
import { EmgContractorDirectoryItem, EmgEntrySuggestion, EmgProject, EmgSupplierDirectoryItem } from 'api/emg';
import useAuth from 'hooks/useAuth';
import useVirtualKeyboardOpen from 'hooks/useVirtualKeyboardOpen';
import { formatFinancialAmount } from '../FinancialSummary';
import EmgAttachmentQualityControl, { type EmgPreparedAttachment } from 'ui-component/emg/EmgAttachmentQualityControl';

export type InvoiceLine = {
  id: string;
  description: string;
  unit: string;
  quantity: string;
  unitPrice: string;
  amount: string;
};

export type PaymentMode = 'cash' | 'credit' | 'partial';

export type InvoiceHeaderForm = {
  invoiceNumber: string;
  movementType: string;
  movementDate: string;
  expenseCategory: string;
  supplierId: string;
  contractorId: string;
  counterpartyType: 'مورد' | 'مقاول' | 'بدون طرف';
  currency: string;
  fundingSource: string;
  recipient: string;
  workCategory: string;
  paidTo: string;
  paymentMethod: string;
  paymentSource: string;
  paymentMode: PaymentMode;
  partialPaidAmount: string;
  details: string;
};

export const APPROVED_WORK_CATEGORIES = [
  'أعمال الحفر والردم',
  'أعمال الخرسانة العادية',
  'أعمال الخرسانة المسلحة',
  'أعمال الحدادة والنجارة',
  'أعمال المباني',
  'أعمال المحارة',
  'أعمال العزل',
  'أعمال تأسيس السباكة',
  'أعمال تأسيس الكهرباء',
  'أعمال السيراميك والأرضيات',
  'أعمال الدهانات',
  'توريد خامات ومواد بناء',
  'مصروفات ونثريات الموقع'
] as const;

const COMMON_UNITS = ['قطعة', 'متر', 'م2', 'م3', 'طن', 'شكارة', 'برميل', 'لفة', 'نقلة', 'يومية', 'ساعة', 'مقطوعية', 'جنيه'];
const ADD_NEW_SENTINEL = '__EMG_ADD_NEW__';
const ADD_WORK_CATEGORY_OPTION = 'أخرى — إضافة تصنيف جديد';
const isWorkCategoryPlaceholder = (value: string) => {
  const trimmed = value.trim();
  return trimmed === ADD_WORK_CATEGORY_OPTION || trimmed === 'أخرى';
};

type PartyOption = { id: string; name: string; subtitle?: string; isAddNew?: boolean };

type NewTransactionModalFormProps = {
  project: EmgProject;
  header: InvoiceHeaderForm;
  lines: InvoiceLine[];
  attachments: File[];
  activeSuppliers: EmgSupplierDirectoryItem[];
  activeContractors: EmgContractorDirectoryItem[];
  workCategories: string[];
  canCreateSupplier: boolean;
  saving: boolean;
  preparingAttachments: boolean;
  suggesting: boolean;
  suggestion: EmgEntrySuggestion | null;
  grandTotal: number;
  computeLineTotal: (line: InvoiceLine) => number;
  updateHeader: <K extends keyof InvoiceHeaderForm>(key: K, value: InvoiceHeaderForm[K]) => void;
  updateLine: (lineId: string, key: keyof InvoiceLine, value: string) => void;
  addLine: () => void;
  removeLine: (lineId: string) => void;
  handleAddFiles: (files: FileList | null) => Promise<void>;
  onRemoveAttachment: (index: number) => void;
  preserveOriginalAttachments: boolean;
  onPreserveOriginalAttachmentsChange: (value: boolean) => void;
  attachmentPreparations: EmgPreparedAttachment[];
  ensureWorkCategory: () => Promise<void>;
  applySuggestion: () => void;
  onClose: () => void;
  onSubmit: (event: FormEvent, keepOpen: boolean) => Promise<void>;
  // Inline supplier creation
  inlineSupplierOpen: boolean;
  setInlineSupplierOpen: (open: boolean) => void;
  inlineSupplierName: string;
  setInlineSupplierName: (val: string) => void;
  inlineSupplierType: string;
  setInlineSupplierType: (val: string) => void;
  inlineSupplierPhone: string;
  setInlineSupplierPhone: (val: string) => void;
  creatingSupplier: boolean;
  onCreateInlineSupplier: () => Promise<void>;
  // Inline contractor creation
  inlineContractorOpen: boolean;
  setInlineContractorOpen: (open: boolean) => void;
  inlineContractorName: string;
  setInlineContractorName: (val: string) => void;
  inlineContractorPhone: string;
  setInlineContractorPhone: (val: string) => void;
  creatingContractor: boolean;
  onCreateInlineContractor: () => Promise<void>;
};

export default function NewTransactionModalForm({
  project,
  header,
  lines,
  attachments,
  activeSuppliers,
  activeContractors,
  workCategories,
  canCreateSupplier,
  saving,
  preparingAttachments,
  suggesting,
  suggestion,
  grandTotal,
  computeLineTotal,
  updateHeader,
  updateLine,
  addLine,
  removeLine,
  handleAddFiles,
  onRemoveAttachment,
  preserveOriginalAttachments,
  onPreserveOriginalAttachmentsChange,
  attachmentPreparations,
  ensureWorkCategory,
  applySuggestion,
  onClose,
  onSubmit,
  inlineSupplierOpen,
  setInlineSupplierOpen,
  inlineSupplierName,
  setInlineSupplierName,
  inlineSupplierType,
  setInlineSupplierType,
  inlineSupplierPhone,
  setInlineSupplierPhone,
  creatingSupplier,
  onCreateInlineSupplier,
  inlineContractorOpen,
  setInlineContractorOpen,
  inlineContractorName,
  setInlineContractorName,
  inlineContractorPhone,
  setInlineContractorPhone,
  creatingContractor,
  onCreateInlineContractor
}: NewTransactionModalFormProps) {
  const theme = useTheme();
  const isDark = theme.palette.mode === 'dark';
  const isMobile = useMediaQuery(theme.breakpoints.down('sm'));
  const keyboardOpen = useVirtualKeyboardOpen(isMobile);
  const { user } = useAuth();
  const canCreateWorkCategory = Boolean(user?.permissions?.includes('work-items.manage'));
  const workCategoryInputRef = useRef<HTMLInputElement | null>(null);
  const [customCategoryMode, setCustomCategoryMode] = useState(false);
  const [workCategoryOpen, setWorkCategoryOpen] = useState(false);

  // Simple entry mode (single description + direct amount) vs multi-line invoice items
  const [entryMode, setEntryMode] = useState<'invoice' | 'simple'>('invoice');

  const rawWorkCategory = header.workCategory || header.expenseCategory || '';
  const displayWorkCategory = rawWorkCategory.trim() === ADD_WORK_CATEGORY_OPTION ? '' : rawWorkCategory;

  // Merged 13 approved default categories + server categories
  const mergedCategories = useMemo(() => {
    const set = new Set<string>([
      ...APPROVED_WORK_CATEGORIES,
      ...workCategories.filter((item) => Boolean(item) && !isWorkCategoryPlaceholder(item))
    ]);
    const categories = Array.from(set);
    return canCreateWorkCategory ? [ADD_WORK_CATEGORY_OPTION, ...categories] : categories;
  }, [workCategories, canCreateWorkCategory]);

  // Supplier dropdown options with top-pinned "إضافة مورد جديد"
  const supplierOptions = useMemo<PartyOption[]>(() => {
    const base: PartyOption[] = activeSuppliers.map((s) => ({
      id: String(s.id),
      name: s.name,
      subtitle: s.supplierType || undefined
    }));
    if (canCreateSupplier) {
      base.unshift({ id: ADD_NEW_SENTINEL, name: 'إضافة مورد جديد', isAddNew: true });
    }
    return base;
  }, [activeSuppliers, canCreateSupplier]);

  // Contractor dropdown options with top-pinned "إضافة مقاول جديد"
  const contractorOptions = useMemo<PartyOption[]>(() => {
    const base: PartyOption[] = activeContractors.map((c) => ({
      id: String(c.id),
      name: c.name
    }));
    if (canCreateSupplier) {
      base.unshift({ id: ADD_NEW_SENTINEL, name: 'إضافة مقاول جديد', isAddNew: true });
    }
    return base;
  }, [activeContractors, canCreateSupplier]);

  const selectedSupplierOption = useMemo(
    () => supplierOptions.find((o) => !o.isAddNew && o.id === header.supplierId) || null,
    [supplierOptions, header.supplierId]
  );
  const selectedContractorOption = useMemo(
    () => contractorOptions.find((o) => !o.isAddNew && o.id === header.contractorId) || null,
    [contractorOptions, header.contractorId]
  );

  // Direction mapping: صادر <-> مصروفات, وارد <-> وارد
  const direction: 'outgoing' | 'incoming' = header.movementType === 'وارد' ? 'incoming' : 'outgoing';
  const handleDirectionChange = (next: 'outgoing' | 'incoming') => {
    updateHeader('movementType', next === 'incoming' ? 'وارد' : 'مصروفات');
  };

  // Live payment summary calculations (display only — canonical rules preserved)
  const paidAmount = useMemo(() => {
    if (header.paymentMode === 'cash') return grandTotal;
    if (header.paymentMode === 'credit') return 0;
    const partial = Number(header.partialPaidAmount || 0);
    return Number.isFinite(partial) && partial > 0 ? Math.min(partial, grandTotal) : 0;
  }, [header.paymentMode, header.partialPaidAmount, grandTotal]);

  const remainingAmount = Math.max(0, grandTotal - paidAmount);

  // Surface tokens aligned with Berry light & dark modes + approved mockups
  const surfaceBg = isDark ? '#0f172a' : '#ffffff';
  const cardBg = isDark ? '#162033' : '#f8fafc';
  const summaryBg = isDark ? '#17263f' : '#eff6ff';
  const summaryBorder = isDark ? 'rgba(59, 130, 246, 0.35)' : '#bfdbfe';
  const fieldBorder = isDark ? 'rgba(148, 163, 184, 0.24)' : 'rgba(15, 23, 42, 0.16)';
  const selectedCardBg = isDark ? '#1b3560' : '#eff6ff';
  const selectedCardBorder = '#2563eb';
  const pillInputSx = {
    '& .MuiOutlinedInput-root': {
      borderRadius: 99,
      bgcolor: isDark ? '#131d31' : '#ffffff',
      fontSize: { xs: '16px', sm: '0.875rem' },
      '& fieldset': { borderColor: fieldBorder },
      '&:hover fieldset': { borderColor: '#3b82f6' }
    },
    '& .MuiInputBase-input, & .MuiSelect-select, & input': {
      fontSize: { xs: '16px', sm: '0.875rem' }
    }
  };

  const counterpartyCards: Array<{
    value: InvoiceHeaderForm['counterpartyType'];
    label: string;
    icon: React.ReactNode;
  }> = [
      { value: 'مورد', label: 'مورد', icon: <IconTruckDelivery size={22} stroke={1.8} /> },
      { value: 'مقاول', label: 'مقاول', icon: <IconHelmet size={22} stroke={1.8} /> },
      { value: 'بدون طرف', label: 'بدون طرف', icon: <IconCircleMinus size={22} stroke={1.8} /> }
    ];

  const handleSelectCounterparty = (value: InvoiceHeaderForm['counterpartyType']) => {
    updateHeader('counterpartyType', value);
    if (value !== 'مورد') {
      updateHeader('supplierId', '');
      setInlineSupplierOpen(false);
    }
    if (value !== 'مقاول') {
      updateHeader('contractorId', '');
      setInlineContractorOpen(false);
    } else {
      updateHeader('paymentMode', 'credit');
      updateHeader('partialPaidAmount', '');
    }
  };

  const primaryLine = lines[0];

  return (
    <Box
      component="form"
      onSubmit={(e) => void onSubmit(e, ((e.nativeEvent as SubmitEvent).submitter as HTMLButtonElement | null)?.value === 'another')}
      sx={{
        bgcolor: surfaceBg,
        color: 'text.primary',
        display: 'flex',
        flexDirection: 'column',
        minHeight: isMobile ? '100dvh' : 'auto'
      }}
    >
      {/* Approved Modal Header */}
      <Box
        sx={{
          px: { xs: 2, sm: 3 },
          py: 2,
          borderBottom: '1px solid',
          borderColor: 'divider',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 1.5
        }}
      >
        <Stack direction="row" spacing={1.25} alignItems="center" sx={{ minWidth: 0 }}>
          <Box
            sx={{
              width: 38,
              height: 38,
              borderRadius: 2,
              display: 'grid',
              placeItems: 'center',
              bgcolor: isDark ? 'rgba(37, 99, 235, 0.2)' : 'rgba(37, 99, 235, 0.1)',
              color: '#3b82f6',
              flexShrink: 0
            }}
          >
            <IconReceipt size={20} />
          </Box>
          <Box sx={{ minWidth: 0 }}>
            <Typography variant="h4" sx={{ fontWeight: 850, lineHeight: 1.25 }}>
              تسجيل حركة جديدة
            </Typography>
            <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 600 }} noWrap>
              {project.name}
            </Typography>
          </Box>
        </Stack>
        <IconButton onClick={onClose} disabled={saving} aria-label="إغلاق" size="small" sx={{ color: 'text.secondary' }}>
          <IconX size={20} />
        </IconButton>
      </Box>

      {/* Main Scrollable Form Body */}
      <Box sx={{ px: { xs: 2, sm: 3 }, py: 2.25, flex: 1, overflowY: 'auto' }}>
        <Stack spacing={2.25}>
          {/* Top Row: Transaction Date + Segmented Direction Control (صادر / وارد) */}
          <Grid container spacing={1.75} alignItems="flex-end">
            <Grid size={{ xs: 12, sm: 3 }}>
              <TextField select fullWidth size="small" label="العملة" value={header.currency} onChange={e => updateHeader('currency', e.target.value)} sx={pillInputSx} SelectProps={{ native: true }}>
                <option value="EGP">EGP</option><option value="USD">USD</option>
              </TextField>
            </Grid>
            <Grid size={{ xs: 12, sm: 4 }}>
              <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.75 }}>
                تاريخ الحركة
              </Typography>
              <TextField
                fullWidth
                size="small"
                required
                type="date"
                value={header.movementDate}
                onChange={(e) => updateHeader('movementDate', e.target.value)}
                sx={pillInputSx}
              />
            </Grid>
            <Grid size={{ xs: 12, sm: 5 }}>
              <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.75 }}>
                نوع الحركة
              </Typography>
              <Box
                role="radiogroup"
                aria-label="نوع الحركة"
                sx={{
                  display: 'grid',
                  gridTemplateColumns: '1fr 1fr',
                  gap: 0.75,
                  p: 0.5,
                  borderRadius: 99,
                  bgcolor: cardBg,
                  border: '1px solid',
                  borderColor: fieldBorder
                }}
              >
                <Button
                  type="button"
                  size="small"
                  onClick={() => handleDirectionChange('outgoing')}
                  startIcon={<IconArrowUp size={15} />}
                  sx={{
                    borderRadius: 99,
                    minHeight: 36,
                    fontWeight: 800,
                    bgcolor: direction === 'outgoing' ? (isDark ? '#25324a' : '#1e293b') : 'transparent',
                    color: direction === 'outgoing' ? '#ffffff' : 'text.secondary',
                    '&:hover': {
                      bgcolor: direction === 'outgoing' ? (isDark ? '#25324a' : '#1e293b') : 'action.hover'
                    }
                  }}
                >
                  صادر
                </Button>
                <Button
                  type="button"
                  size="small"
                  onClick={() => handleDirectionChange('incoming')}
                  startIcon={<IconArrowDown size={15} />}
                  sx={{
                    borderRadius: 99,
                    minHeight: 36,
                    fontWeight: 800,
                    bgcolor: direction === 'incoming' ? '#15803d' : 'transparent',
                    color: direction === 'incoming' ? '#ffffff' : 'text.secondary',
                    '&:hover': {
                      bgcolor: direction === 'incoming' ? '#15803d' : 'action.hover'
                    }
                  }}
                >
                  وارد
                </Button>
              </Box>
            </Grid>
          </Grid>

          {/* Counterparty Type: 3 Prominent Selectable Cards in One Row */}
          <Box>
            <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.85 }}>
              نوع الطرف
            </Typography>
            <Grid container spacing={1.25}>
              {counterpartyCards.map((item) => {
                const selected = header.counterpartyType === item.value;
                return (
                  <Grid key={item.value} size={4}>
                    <Box
                      role="button"
                      tabIndex={0}
                      aria-pressed={selected}
                      onClick={() => handleSelectCounterparty(item.value)}
                      onKeyDown={(e) => {
                        if (e.key === 'Enter' || e.key === ' ') {
                          e.preventDefault();
                          handleSelectCounterparty(item.value);
                        }
                      }}
                      sx={{
                        cursor: 'pointer',
                        borderRadius: 2.5,
                        py: { xs: 1.4, sm: 1.75 },
                        px: 1,
                        border: '1.5px solid',
                        borderColor: selected ? selectedCardBorder : fieldBorder,
                        bgcolor: selected ? selectedCardBg : cardBg,
                        color: selected ? (isDark ? '#ffffff' : '#1d4ed8') : 'text.primary',
                        display: 'flex',
                        flexDirection: 'column',
                        alignItems: 'center',
                        justifyContent: 'center',
                        gap: 0.6,
                        position: 'relative',
                        transition: 'all 150ms ease',
                        userSelect: 'none',
                        '&:hover': {
                          borderColor: selected ? selectedCardBorder : '#3b82f6'
                        }
                      }}
                    >
                      <Box sx={{ color: selected ? '#3b82f6' : 'text.secondary', display: 'flex' }}>{item.icon}</Box>
                      <Typography variant="subtitle2" sx={{ fontWeight: 800, fontSize: { xs: '0.82rem', sm: '0.9rem' } }}>
                        {item.label}
                      </Typography>
                      {selected && (
                        <Box
                          sx={{
                            position: 'absolute',
                            top: 6,
                            insetInlineEnd: 6,
                            color: '#3b82f6',
                            display: 'flex'
                          }}
                        >
                          <IconCircleCheck size={16} />
                        </Box>
                      )}
                    </Box>
                  </Grid>
                );
              })}
            </Grid>
          </Box>

          {/* Work Category + Mutually Exclusive Supplier/Contractor Dropdown (Side-by-side on Desktop, Stacked on Tablet/Mobile) */}
          <Grid container spacing={1.5}>
            <Grid size={{ xs: 12, md: header.counterpartyType === 'بدون طرف' ? 12 : 6 }}>
              <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.65 }}>
                تصنيف الأعمال
              </Typography>
              <Autocomplete
                freeSolo
                fullWidth
                size="small"
                open={workCategoryOpen}
                onOpen={() => setWorkCategoryOpen(true)}
                onClose={() => setWorkCategoryOpen(false)}
                options={mergedCategories}
                value={displayWorkCategory}
                inputValue={displayWorkCategory}
                onInputChange={(_, value) => {
                  if (value.trim() === ADD_WORK_CATEGORY_OPTION) {
                    updateHeader('workCategory', '');
                    updateHeader('expenseCategory', '');
                    return;
                  }
                  updateHeader('workCategory', value);
                  updateHeader('expenseCategory', value);
                }}
                onChange={(_, value) => {
                  const next = typeof value === 'string' ? value : '';
                  if (isWorkCategoryPlaceholder(next)) {
                    updateHeader('workCategory', '');
                    updateHeader('expenseCategory', '');
                    setCustomCategoryMode(true);
                    setWorkCategoryOpen(false);
                    requestAnimationFrame(() => {
                      workCategoryInputRef.current?.focus();
                    });
                    return;
                  }
                  setCustomCategoryMode(false);
                  updateHeader('workCategory', next);
                  updateHeader('expenseCategory', next);
                }}
                renderOption={(props, option) => {
                  const { key, ...rest } = props;
                  const isAddOption = option === ADD_WORK_CATEGORY_OPTION;
                  return (
                    <li key={key} {...rest}>
                      {isAddOption ? (
                        <Stack direction="row" spacing={1} alignItems="center" sx={{ color: 'primary.main', fontWeight: 800 }}>
                          <IconPlus size={16} />
                          <span>{option}</span>
                        </Stack>
                      ) : (
                        <Typography variant="body2" sx={{ fontWeight: 600 }}>
                          {option}
                        </Typography>
                      )}
                    </li>
                  );
                }}
                renderInput={(params) => (
                  <TextField
                    {...params}
                    inputRef={workCategoryInputRef}
                    placeholder={
                      customCategoryMode
                        ? 'اكتب اسم التصنيف الجديد...'
                        : 'اختر تصنيف الأعمال أو اكتب تصنيفاً جديداً...'
                    }
                    onBlur={() => {
                      const currentVal = (header.workCategory || header.expenseCategory || '').trim();
                      if (isWorkCategoryPlaceholder(currentVal)) {
                        updateHeader('workCategory', '');
                        updateHeader('expenseCategory', '');
                        setCustomCategoryMode(false);
                        return;
                      }
                      if (currentVal) {
                        setCustomCategoryMode(false);
                        void ensureWorkCategory();
                      }
                    }}
                    sx={pillInputSx}
                  />
                )}
              />
            </Grid>

            {header.counterpartyType === 'مورد' && (
              <Grid size={{ xs: 12, md: 6 }}>
                <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.65 }}>
                  المورد
                </Typography>
                <Autocomplete
                  fullWidth
                  size="small"
                  options={supplierOptions}
                  value={selectedSupplierOption}
                  filterOptions={(options, state) => {
                    const q = state.inputValue.trim().toLowerCase();
                    const addOption = options.find((o) => o.isAddNew);
                    const filtered = options.filter((o) => {
                      if (o.isAddNew) return false;
                      if (!q) return true;
                      return o.name.toLowerCase().includes(q) || (o.subtitle?.toLowerCase().includes(q) ?? false);
                    });
                    return addOption ? [addOption, ...filtered] : filtered;
                  }}
                  getOptionLabel={(option) => (option.subtitle ? `${option.name} · ${option.subtitle}` : option.name)}
                  isOptionEqualToValue={(a, b) => a.id === b.id}
                  onChange={(_, val) => {
                    if (val?.isAddNew) {
                      setInlineSupplierOpen(true);
                      return;
                    }
                    updateHeader('supplierId', val ? val.id : '');
                  }}
                  renderOption={(props, option) => {
                    const { key, ...rest } = props;
                    return (
                      <li key={key} {...rest}>
                        {option.isAddNew ? (
                          <Stack direction="row" spacing={1} alignItems="center" sx={{ color: 'primary.main', fontWeight: 800 }}>
                            <IconUserPlus size={16} />
                            <span>{option.name}</span>
                          </Stack>
                        ) : (
                          <Box>
                            <Typography variant="body2" sx={{ fontWeight: 700 }}>
                              {option.name}
                            </Typography>
                            {option.subtitle && (
                              <Typography variant="caption" color="text.secondary">
                                {option.subtitle}
                              </Typography>
                            )}
                          </Box>
                        )}
                      </li>
                    );
                  }}
                  renderInput={(params) => <TextField {...params} placeholder="ابحث عن المورد..." sx={pillInputSx} />}
                />
              </Grid>
            )}

            {header.counterpartyType === 'مقاول' && (
              <Grid size={{ xs: 12, md: 6 }}>
                <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.65 }}>
                  المقاول
                </Typography>
                <Autocomplete
                  fullWidth
                  size="small"
                  options={contractorOptions}
                  value={selectedContractorOption}
                  filterOptions={(options, state) => {
                    const q = state.inputValue.trim().toLowerCase();
                    const addOption = options.find((o) => o.isAddNew);
                    const filtered = options.filter((o) => {
                      if (o.isAddNew) return false;
                      if (!q) return true;
                      return o.name.toLowerCase().includes(q);
                    });
                    return addOption ? [addOption, ...filtered] : filtered;
                  }}
                  getOptionLabel={(option) => option.name}
                  isOptionEqualToValue={(a, b) => a.id === b.id}
                  onChange={(_, val) => {
                    if (val?.isAddNew) {
                      setInlineContractorOpen(true);
                      return;
                    }
                    updateHeader('contractorId', val ? val.id : '');
                  }}
                  renderOption={(props, option) => {
                    const { key, ...rest } = props;
                    return (
                      <li key={key} {...rest}>
                        {option.isAddNew ? (
                          <Stack direction="row" spacing={1} alignItems="center" sx={{ color: 'primary.main', fontWeight: 800 }}>
                            <IconUserPlus size={16} />
                            <span>{option.name}</span>
                          </Stack>
                        ) : (
                          <Typography variant="body2" sx={{ fontWeight: 700 }}>
                            {option.name}
                          </Typography>
                        )}
                      </li>
                    );
                  }}
                  renderInput={(params) => <TextField {...params} placeholder="اختر المقاول..." sx={pillInputSx} />}
                />
              </Grid>
            )}
          </Grid>

          {/* Inline Supplier Creation (preserves all unsaved form state) */}
          <Collapse in={inlineSupplierOpen}>
            <Card variant="outlined" sx={{ borderRadius: 2.5, bgcolor: cardBg, borderColor: selectedCardBorder }}>
              <CardContent sx={{ p: 1.75, '&:last-child': { pb: 1.75 } }}>
                <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 1.25 }}>
                  <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
                    إضافة مورد جديد (مع الحفاظ على بيانات الحركة)
                  </Typography>
                  <IconButton size="small" onClick={() => setInlineSupplierOpen(false)} aria-label="إغلاق">
                    <IconX size={16} />
                  </IconButton>
                </Stack>
                <Grid container spacing={1.25} alignItems="center">
                  <Grid size={{ xs: 12, sm: 4 }}>
                    <TextField
                      fullWidth
                      size="small"
                      label="اسم المورد *"
                      value={inlineSupplierName}
                      onChange={(e) => setInlineSupplierName(e.target.value)}
                    />
                  </Grid>
                  <Grid size={{ xs: 12, sm: 3 }}>
                    <TextField
                      fullWidth
                      size="small"
                      label="التصنيف"
                      value={inlineSupplierType}
                      onChange={(e) => setInlineSupplierType(e.target.value)}
                    />
                  </Grid>
                  <Grid size={{ xs: 12, sm: 3 }}>
                    <TextField
                      fullWidth
                      size="small"
                      label="رقم الهاتف"
                      value={inlineSupplierPhone}
                      onChange={(e) => setInlineSupplierPhone(e.target.value)}
                    />
                  </Grid>
                  <Grid size={{ xs: 12, sm: 2 }}>
                    <Button
                      fullWidth
                      variant="contained"
                      size="small"
                      disabled={creatingSupplier || !inlineSupplierName.trim()}
                      onClick={() => void onCreateInlineSupplier()}
                      sx={{ minHeight: 40, fontWeight: 800, borderRadius: 2 }}
                    >
                      {creatingSupplier ? '...' : 'إضافة'}
                    </Button>
                  </Grid>
                </Grid>
              </CardContent>
            </Card>
          </Collapse>

          {/* Inline Contractor Creation (preserves all unsaved form state) */}
          <Collapse in={inlineContractorOpen}>
            <Card variant="outlined" sx={{ borderRadius: 2.5, bgcolor: cardBg, borderColor: selectedCardBorder }}>
              <CardContent sx={{ p: 1.75, '&:last-child': { pb: 1.75 } }}>
                <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 1.25 }}>
                  <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
                    إضافة مقاول جديد (مع الحفاظ على بيانات الحركة)
                  </Typography>
                  <IconButton size="small" onClick={() => setInlineContractorOpen(false)} aria-label="إغلاق">
                    <IconX size={16} />
                  </IconButton>
                </Stack>
                <Grid container spacing={1.25} alignItems="center">
                  <Grid size={{ xs: 12, sm: 5 }}>
                    <TextField
                      fullWidth
                      size="small"
                      label="اسم المقاول *"
                      value={inlineContractorName}
                      onChange={(e) => setInlineContractorName(e.target.value)}
                    />
                  </Grid>
                  <Grid size={{ xs: 12, sm: 5 }}>
                    <TextField
                      fullWidth
                      size="small"
                      label="رقم الهاتف"
                      value={inlineContractorPhone}
                      onChange={(e) => setInlineContractorPhone(e.target.value)}
                    />
                  </Grid>
                  <Grid size={{ xs: 12, sm: 2 }}>
                    <Button
                      fullWidth
                      variant="contained"
                      size="small"
                      disabled={creatingContractor || !inlineContractorName.trim()}
                      onClick={() => void onCreateInlineContractor()}
                      sx={{ minHeight: 40, fontWeight: 800, borderRadius: 2 }}
                    >
                      {creatingContractor ? '...' : 'إضافة'}
                    </Button>
                  </Grid>
                </Grid>
              </CardContent>
            </Card>
          </Collapse>

          <Divider />

          {/* Invoice Items OR Simplified Single-Amount Mode */}
          <Box>
            <Stack direction="row" justifyContent="space-between" alignItems="center" spacing={1} sx={{ mb: 1.25 }}>
              <Stack direction="row" spacing={1} alignItems="center">
                <Typography variant="subtitle1" sx={{ fontWeight: 850 }}>
                  {entryMode === 'simple' ? 'بيان الحركة' : 'بنود الفاتورة'}
                </Typography>
                {lines.length === 1 && (
                  <Button
                    type="button"
                    size="small"
                    variant="text"
                    onClick={() => setEntryMode((m) => (m === 'invoice' ? 'simple' : 'invoice'))}
                    sx={{ fontSize: '0.75rem', fontWeight: 700, minHeight: 28, px: 1 }}
                  >
                    {entryMode === 'invoice' ? 'إدخال مبلغ مباشر' : 'تفصيل بالبنود'}
                  </Button>
                )}
              </Stack>
              <Button
                type="button"
                size="small"
                variant="outlined"
                startIcon={<IconPlus size={15} />}
                onClick={() => {
                  setEntryMode('invoice');
                  addLine();
                }}
                sx={{ borderRadius: 2, fontWeight: 700, borderColor: fieldBorder, color: 'text.primary' }}
              >
                إضافة بند
              </Button>
            </Stack>

            {entryMode === 'simple' && lines.length === 1 && primaryLine ? (
              <Stack spacing={1.5}>
                <TextField
                  fullWidth
                  size="small"
                  required
                  placeholder="وصف الحركة..."
                  value={primaryLine.description}
                  onChange={(e) => updateLine(primaryLine.id, 'description', e.target.value)}
                  sx={pillInputSx}
                />
                <Box>
                  <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.65 }}>
                    المبلغ ({header.currency})
                  </Typography>
                  <TextField
                    fullWidth
                    size="small"
                    type="number"
                    placeholder="0.00"
                    inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }}
                    value={primaryLine.amount}
                    onChange={(e) => {
                      updateLine(primaryLine.id, 'amount', e.target.value);
                      updateLine(primaryLine.id, 'quantity', '');
                      updateLine(primaryLine.id, 'unitPrice', '');
                    }}
                    sx={pillInputSx}
                  />
                </Box>
              </Stack>
            ) : (
              <Stack spacing={1.25}>
                {lines.map((line, index) => {
                  const lineTotal = computeLineTotal(line);
                  return (
                    <Box
                      key={line.id}
                      sx={{
                        p: { xs: 1.5, sm: 1.75 },
                        borderRadius: 2.5,
                        bgcolor: cardBg,
                        border: '1px solid',
                        borderColor: fieldBorder
                      }}
                    >
                      <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 1 }}>
                        <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                          وصف البند {lines.length > 1 ? `#${index + 1}` : ''}
                        </Typography>
                        <Stack direction="row" spacing={1} alignItems="center">
                          {lineTotal > 0 && (
                            <Typography variant="caption" sx={{ fontWeight: 850, color: '#3b82f6', fontVariantNumeric: 'tabular-nums' }}>
                              {formatFinancialAmount(lineTotal)} {header.currency}
                            </Typography>
                          )}
                          {lines.length > 1 && (
                            <IconButton size="small" color="error" onClick={() => removeLine(line.id)} aria-label="حذف البند">
                              <IconTrash size={15} />
                            </IconButton>
                          )}
                        </Stack>
                      </Stack>

                      <Grid container spacing={1.25}>
                        <Grid size={{ xs: 12 }}>
                          <TextField
                            fullWidth
                            size="small"
                            required
                            placeholder="مثال: توريد خامات سباكة"
                            value={line.description}
                            onChange={(e) => updateLine(line.id, 'description', e.target.value)}
                            sx={pillInputSx}
                          />
                        </Grid>
                        <Grid size={{ xs: 4 }}>
                          <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.4 }}>
                            سعر الوحدة
                          </Typography>
                          <TextField
                            fullWidth
                            size="small"
                            type="number"
                            placeholder="0"
                            inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }}
                            value={line.unitPrice}
                            onChange={(e) => updateLine(line.id, 'unitPrice', e.target.value)}
                            sx={pillInputSx}
                          />
                        </Grid>
                        <Grid size={{ xs: 4 }}>
                          <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.4 }}>
                            الكمية
                          </Typography>
                          <TextField
                            fullWidth
                            size="small"
                            type="number"
                            placeholder="0"
                            inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }}
                            value={line.quantity}
                            onChange={(e) => updateLine(line.id, 'quantity', e.target.value)}
                            sx={pillInputSx}
                          />
                        </Grid>
                        <Grid size={{ xs: 4 }}>
                          <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.4 }}>
                            الوحدة
                          </Typography>
                          <Autocomplete
                            freeSolo
                            fullWidth
                            size="small"
                            options={COMMON_UNITS}
                            value={line.unit || 'قطعة'}
                            inputValue={line.unit || ''}
                            onInputChange={(_, val) => updateLine(line.id, 'unit', val)}
                            onChange={(_, val) => updateLine(line.id, 'unit', typeof val === 'string' ? val : '')}
                            renderInput={(params) => <TextField {...params} placeholder="قطعة" sx={pillInputSx} />}
                          />
                        </Grid>
                      </Grid>
                    </Box>
                  );
                })}
              </Stack>
            )}
          </Box>

          {/* Smart Suggestion Banner */}
          {suggesting && (
            <Typography variant="caption" color="text.secondary">
              جاري تحليل وصف البند...
            </Typography>
          )}
          {suggestion && (
            <Box
              sx={{
                p: 1.25,
                borderRadius: 2,
                border: '1px solid',
                borderColor: 'success.main',
                bgcolor: isDark ? 'rgba(16, 185, 129, 0.1)' : 'rgba(16, 185, 129, 0.06)',
                display: 'flex',
                justifyContent: 'space-between',
                alignItems: 'center',
                gap: 1
              }}
            >
              <Box>
                <Typography variant="caption" sx={{ fontWeight: 800, display: 'block' }}>
                  اقتراح ذكي · {Math.round(suggestion.confidence * 100)}%
                </Typography>
                <Typography variant="caption" color="text.secondary">
                  {suggestion.suggestedExpenseCategory} · {suggestion.suggestedEntryKind}
                </Typography>
              </Box>
              <Button type="button" size="small" variant="outlined" color="success" onClick={applySuggestion}>
                تطبيق
              </Button>
            </Box>
          )}

          {/* Bottom Split: Payment Mode + Unified Attachments (Right) | Unified Invoice Summary (Left) */}
          <Grid container spacing={1.75} alignItems="stretch">
            {/* Payment Mode & Unified Attachments */}
            <Grid size={{ xs: 12, md: 6 }}>
              <Stack spacing={1.5} sx={{ height: '100%' }}>
                <Box>
                  <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.75 }}>
                    حالة الدفع
                  </Typography>
                  <Box
                    role="radiogroup"
                    aria-label="حالة الدفع"
                    sx={{
                      display: 'grid',
                      gridTemplateColumns: 'repeat(3, 1fr)',
                      gap: 0.65,
                      p: 0.5,
                      borderRadius: 99,
                      bgcolor: cardBg,
                      border: '1px solid',
                      borderColor: fieldBorder
                    }}
                  >
                    {(
                      [
                        { value: 'cash', label: 'نقدي' },
                        { value: 'credit', label: 'آجل' },
                        { value: 'partial', label: 'جزئي' }
                      ] as const
                    ).map((opt) => {
                      const active = header.paymentMode === opt.value;
                      const disabledForContractor = header.counterpartyType === 'مقاول' && opt.value !== 'credit';
                      return (
                        <Button
                          key={opt.value}
                          type="button"
                          size="small"
                          disabled={disabledForContractor}
                          onClick={() => updateHeader('paymentMode', opt.value)}
                          sx={{
                            borderRadius: 99,
                            minHeight: 34,
                            fontWeight: 800,
                            bgcolor: active ? (isDark ? '#25324a' : '#1e293b') : 'transparent',
                            color: active ? '#ffffff' : 'text.secondary',
                            '&:hover': {
                              bgcolor: active ? (isDark ? '#25324a' : '#1e293b') : 'action.hover'
                            }
                          }}
                        >
                          {opt.label}
                        </Button>
                      );
                    })}
                  </Box>
                </Box>

                {header.counterpartyType === 'مقاول' && (
                  <Alert severity="info" sx={{ py: 0.5, fontSize: '0.78rem' }}>
                    أعمال المقاول تُسجل كآجل هنا، ثم تُسدَّد مباشرة أو عبر كشوف المقاول من «كشوف وحسابات المقاولين».
                  </Alert>
                )}

                {header.paymentMode !== 'credit' && header.movementType !== 'وارد' && (
                  <TextField
                    select
                    fullWidth
                    size="small"
                    label="مصدر الدفع"
                    value={header.paymentSource || 'مكتب'}
                    onChange={(e) => updateHeader('paymentSource', e.target.value as InvoiceHeaderForm['paymentSource'])}
                    sx={pillInputSx}
                  >
                    <MenuItem value="مكتب">مكتب (عهدة المكتب)</MenuItem>
                    <MenuItem value="مهندس">مهندس (عهدة مهندس الموقع)</MenuItem>
                    <MenuItem value="مالك مباشر">مالك مباشر (دفع مباشر من المالك)</MenuItem>
                  </TextField>
                )}

                <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
                  <Chip
                    size="small"
                    variant="outlined"
                    color={header.movementType === 'وارد' ? 'success' : 'primary'}
                    label={header.movementType === 'وارد' ? 'الاتجاه: وارد / تمويل' : 'الاتجاه: مصروفات / صادر'}
                    sx={{ fontWeight: 700 }}
                  />
                  <Chip
                    size="small"
                    variant="outlined"
                    label={
                      header.paymentMode === 'credit'
                        ? 'السداد: آجل'
                        : `مصدر الدفع: ${header.paymentSource || 'مكتب'}`
                    }
                    sx={{ fontWeight: 700 }}
                  />
                </Stack>

                {header.paymentMode === 'partial' && (
                  <TextField
                    fullWidth
                    size="small"
                    type="number"
                    label={`المبلغ المدفوع الآن (${header.currency})`}
                    inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }}
                    value={header.partialPaidAmount}
                    onChange={(e) => updateHeader('partialPaidAmount', e.target.value)}
                    sx={pillInputSx}
                  />
                )}

                {/* Unified Attachment Area */}
                <Box
                  sx={{
                    flex: 1,
                    p: 1.75,
                    borderRadius: 2.5,
                    border: '1.5px dashed',
                    borderColor: fieldBorder,
                    bgcolor: cardBg,
                    display: 'flex',
                    flexDirection: 'column',
                    alignItems: 'center',
                    justifyContent: 'center',
                    textAlign: 'center',
                    gap: 1
                  }}
                >
                  <Box sx={{ color: '#3b82f6', display: 'flex' }}>
                    {isMobile ? <IconCamera size={24} /> : <IconUpload size={22} />}
                  </Box>
                  <Box>
                    <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
                      {isMobile ? 'إضافة صور أو مرفقات' : 'إضافة مرفقات'}
                    </Typography>
                    <Typography variant="caption" color="text.secondary">
                      صور أو PDF — اختياري
                    </Typography>
                  </Box>
                  <Stack direction="row" spacing={1} flexWrap="wrap" justifyContent="center" useFlexGap>
                    <Button
                      component="label"
                      size="small"
                      variant="outlined"
                      startIcon={<IconCamera size={15} />}
                      sx={{ borderRadius: 99, fontWeight: 700, fontSize: '0.75rem' }}
                    >
                      الكاميرا
                      <input hidden type="file" accept="image/*" capture="environment" onChange={(e) => { void handleAddFiles(e.target.files); e.currentTarget.value = ''; }} />
                    </Button>
                    <Button
                      component="label"
                      size="small"
                      variant="outlined"
                      startIcon={<IconPhoto size={15} />}
                      sx={{ borderRadius: 99, fontWeight: 700, fontSize: '0.75rem' }}
                    >
                      صور / PDF
                      <input
                        hidden
                        multiple
                        type="file"
                        accept=".pdf,.jpg,.jpeg,.png,.webp,.xlsx,.xls,.doc,.docx"
                        onChange={(e) => { void handleAddFiles(e.target.files); e.currentTarget.value = ''; }}
                      />
                    </Button>
                  </Stack>

                  <EmgAttachmentQualityControl
                    preserveOriginal={preserveOriginalAttachments}
                    onChange={onPreserveOriginalAttachmentsChange}
                    attachments={attachmentPreparations}
                    preparing={preparingAttachments}
                    disabled={saving}
                  />

                  {attachments.length > 0 && (
                    <Stack direction="row" spacing={0.75} flexWrap="wrap" justifyContent="center" useFlexGap sx={{ mt: 0.5, width: '100%' }}>
                      {attachments.map((file, idx) => (
                        <Chip
                          key={`${file.name}-${idx}`}
                          size="small"
                          icon={file.type === 'application/pdf' ? <IconFileTypePdf size={14} /> : <IconPhoto size={14} />}
                          label={file.name}
                          onDelete={() => onRemoveAttachment(idx)}
                          sx={{ maxWidth: 200 }}
                        />
                      ))}
                    </Stack>
                  )}
                </Box>
              </Stack>
            </Grid>

            {/* Unified Invoice Summary Card */}
            <Grid size={{ xs: 12, md: 6 }}>
              <Box
                sx={{
                  height: '100%',
                  p: 2,
                  borderRadius: 2.5,
                  bgcolor: summaryBg,
                  border: '1px solid',
                  borderColor: summaryBorder,
                  display: 'flex',
                  flexDirection: 'column',
                  justifyContent: 'space-between',
                  gap: 1.5
                }}
              >
                <Box>
                  <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700, display: 'block' }}>
                    {entryMode === 'simple' ? 'إجمالي الحركة' : 'إجمالي الفاتورة'}
                  </Typography>
                  <Typography
                    variant="h2"
                    sx={{
                      mt: 0.5,
                      fontWeight: 900,
                      color: isDark ? '#60a5fa' : '#1d4ed8',
                      fontVariantNumeric: 'tabular-nums',
                      fontSize: { xs: '1.5rem', sm: '1.75rem' }
                    }}
                  >
                    {formatFinancialAmount(grandTotal)} {header.currency}
                  </Typography>
                </Box>

                <Divider sx={{ borderColor: summaryBorder }} />

                <Stack spacing={1}>
                  <Stack direction="row" justifyContent="space-between" alignItems="center">
                    <Typography variant="body2" color="text.secondary" sx={{ fontWeight: 700 }}>
                      المدفوع
                    </Typography>
                    <Typography variant="subtitle1" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}>
                      {formatFinancialAmount(paidAmount)}
                    </Typography>
                  </Stack>
                  <Stack direction="row" justifyContent="space-between" alignItems="center">
                    <Typography variant="body2" color="text.secondary" sx={{ fontWeight: 700 }}>
                      المتبقي
                    </Typography>
                    <Typography
                      variant="subtitle1"
                      sx={{
                        fontWeight: 850,
                        fontVariantNumeric: 'tabular-nums',
                        color: remainingAmount > 0 ? '#f59e0b' : 'success.main'
                      }}
                    >
                      {formatFinancialAmount(remainingAmount)}
                    </Typography>
                  </Stack>
                </Stack>
              </Box>
            </Grid>
          </Grid>
        </Stack>
      </Box>

      {/* Sticky Accessible Save Actions Footer (hidden on mobile while virtual keyboard is open) */}
      {!(isMobile && keyboardOpen) && (
        <Box
          data-testid="site-movement-footer"
          sx={{
            px: { xs: 2, sm: 3 },
            py: 2,
            pb: { xs: 'calc(16px + env(safe-area-inset-bottom, 0px))', sm: 2 },
            borderTop: '1px solid',
            borderColor: 'divider',
            bgcolor: surfaceBg,
            position: isMobile ? 'sticky' : 'static',
            bottom: 0,
            zIndex: 5
          }}
        >
          <Grid container spacing={1.25}>
            <Grid size={{ xs: 12, sm: 6 }}>
              <Button
                fullWidth
                type="submit"
                disabled={saving || preparingAttachments}
                variant="contained"
                startIcon={saving ? <CircularProgress size={16} color="inherit" /> : <IconCheck size={18} />}
                sx={{
                  minHeight: 46,
                  borderRadius: 2.25,
                  fontWeight: 850,
                  fontSize: '0.95rem',
                  bgcolor: '#2563eb',
                  color: '#ffffff',
                  boxShadow: '0 6px 16px rgba(37, 99, 235, 0.32)',
                  '&:hover': { bgcolor: '#1d4ed8' }
                }}
              >
                {saving ? 'جاري الحفظ...' : 'حفظ الحركة'}
              </Button>
            </Grid>
            {!isMobile && (
              <Grid size={{ xs: 12, sm: 6 }}>
                <Button
                  fullWidth
                  type="submit" value="another"
                  disabled={saving || preparingAttachments}
                  variant="outlined"
                  sx={{
                    minHeight: 46,
                    borderRadius: 2.25,
                    fontWeight: 800,
                    fontSize: '0.92rem',
                    borderColor: fieldBorder,
                    color: 'text.primary',
                    '&:hover': { borderColor: '#3b82f6', bgcolor: 'action.hover' }
                  }}
                >
                  حفظ وإضافة أخرى
                </Button>
              </Grid>
            )}
          </Grid>
        </Box>
      )}
    </Box>
  );
}
