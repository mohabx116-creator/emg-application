import useAttachmentPreparation from 'hooks/useAttachmentPreparation';
import { useActiveProject } from 'contexts/ActiveProjectContext';
import EmgAttachmentQualityControl from 'ui-component/emg/EmgAttachmentQualityControl';
import useProjectWork from '../useProjectWork';
import { FormEvent, useEffect, useMemo, useState } from 'react';
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  CircularProgress,
  Dialog,
  DialogContent,
  DialogTitle,
  FormControl,
  Grid,
  IconButton,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import { IconCamera, IconPaperclip, IconPlus, IconTrash, IconX } from '@tabler/icons-react';
import { useParams, useSearchParams } from 'react-router-dom';
import AttachmentGallery from 'ui-component/emg/AttachmentGallery';
import ConfirmDialog from 'ui-component/emg/ConfirmDialog';
import OperationFinancialActions from 'ui-component/emg/OperationFinancialActions';
import SmartEntryAdvisor from 'ui-component/emg/SmartEntryAdvisor';
import {
  createEmgFinishing,
  deleteEmgTransaction,
  getEmgFinishing,
  uploadEmgAttachment
} from 'api/emg';
import type { EmgFinishing } from 'api/emg';
import useAuth from 'hooks/useAuth';
import { invalidateEmgFinancialCaches, useEmgSupplierDirectoryCache } from 'hooks/useEmgData';
import {
  APPROVED_FINISHING_CATEGORIES,
  FinishingCategoryOption,
  formatEmgMoney,
  getCanonicalFinishingCategory,
  getLocalIsoDate
} from 'utils/emgFormatting';
import WorkSectionShell, { WorkSectionSkeleton, WorkStatusChip } from '../WorkSectionShell';
import { extractCategoryFinancialSummary } from '../sectionFinancials';

export default function EmgFinishing() {
  const { projectId } = useParams();
  const { openOperationEntry } = useActiveProject();
  const [searchParams, setSearchParams] = useSearchParams();
  const activeSectionParam = (searchParams.get('section') || '').trim();
  const id = Number(projectId);
  const theme = useTheme();
  const downMD = useMediaQuery(theme.breakpoints.down('md'));
  const { user } = useAuth();
  const { data: suppliers = [] } = useEmgSupplierDirectoryCache(true);
  const canCreate = !user?.permissions || user.permissions.includes('finishing.create') || user.permissions.includes('finishing.manage');

  const { project, projectError, records, historical, warnings, loading, load } = useProjectWork(id, 'finishing', getEmgFinishing);
  const [saving, setSaving] = useState(false);
  const [createOpen, setCreateOpen] = useState(false);
  const draft = useAttachmentPreparation(`${id}:${createOpen}`);
  const attachment = draft.entries[0]?.result?.file;
  const [attachmentTarget, setAttachmentTarget] = useState<number | null>(null);
  const [message, setMessage] = useState<{ severity: 'success' | 'warning' | 'error'; text: string } | null>(null);

  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('all');
  const [page, setPage] = useState(0);
  const [rowsPerPage, setRowsPerPage] = useState(25);

  const projectFinishingSections = useMemo(
    () => (project?.executionSections ?? []).filter((s) => s !== 'أعمال الموقع'),
    [project?.executionSections]
  );

  const categoryOptions = useMemo<FinishingCategoryOption[]>(() => {
    const existingLabels = new Set(APPROVED_FINISHING_CATEGORIES.map((c) => c.label));
    const customOptions: FinishingCategoryOption[] = projectFinishingSections
      .filter((s) => !existingLabels.has(s))
      .map((s) => ({
        label: s,
        group: 'أقسام المشروع المفعلة',
        canonicalAccountCategory: s
      }));
    return [...customOptions, ...APPROVED_FINISHING_CATEGORIES];
  }, [projectFinishingSections]);

  const [selectedCategory, setSelectedCategory] = useState<FinishingCategoryOption | null>(APPROVED_FINISHING_CATEGORIES[0]);
  const [form, setForm] = useState({
    areaName: '',
    quantity: '',
    unit: 'م2',
    unitPrice: '',
    workDate: getLocalIsoDate(),
    description: '',
    supplierId: '',
    notes: ''
  });

  useEffect(() => {
    if (!activeSectionParam) return;
    const match = categoryOptions.find(
      (opt) => opt.label === activeSectionParam || opt.canonicalAccountCategory === activeSectionParam
    );
    if (match) {
      setSelectedCategory(match);
    } else {
      setSelectedCategory({
        label: activeSectionParam,
        group: 'أقسام المشروع المفعلة',
        canonicalAccountCategory: activeSectionParam
      });
    }
  }, [activeSectionParam, categoryOptions]);

  const update = (key: keyof typeof form, value: string) => setForm((current) => ({ ...current, [key]: value }));
  const total = useMemo(() => (Number(form.quantity) || 0) * (Number(form.unitPrice) || 0), [form.quantity, form.unitPrice]);

  // Automatically derive previous & cumulative quantities for the active category + item/unit (reporting only)
  const quantityPreview = useMemo(() => {
    const cat = selectedCategory?.canonicalAccountCategory || selectedCategory?.label || '';
    const desc = form.description.trim().toLowerCase();
    const unit = form.unit.trim().toLowerCase();
    const matchingOperational = records.filter((r) => {
      if (cat && r.workType !== selectedCategory?.label && getCanonicalFinishingCategory(r.workType || '') !== cat) return false;
      if (desc && !(r.description || '').toLowerCase().includes(desc)) return false;
      if (unit && (r.unit || '').trim().toLowerCase() !== unit) return false;
      return true;
    });
    const matchingHistorical = historical.filter((h) => {
      if (cat && h.category !== cat && h.category !== selectedCategory?.label) return false;
      if (desc && !(h.description || '').toLowerCase().includes(desc)) return false;
      if (unit && (h.unit || '').trim().toLowerCase() !== unit) return false;
      return true;
    });
    const prevOp = matchingOperational.reduce((sum, r) => sum + (Number(r.quantity) || 0), 0);
    const prevHist = matchingHistorical.reduce((sum, h) => sum + (Number(h.quantity) || 0), 0);
    const previousQty = prevOp + prevHist;
    const currentQty = Number(form.quantity) || 0;
    return {
      previousQty,
      currentQty,
      cumulativeQty: previousQty + currentQty
    };
  }, [records, historical, selectedCategory, form.description, form.unit, form.quantity]);

  useEffect(() => {
    setPage(0);
  }, [id]);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!selectedCategory) {
      setMessage({ severity: 'error', text: 'يرجى اختيار بند التشطيبات من القائمة المعتمدة.' });
      return;
    }
    if (!draft.beginSubmit()) return;
    setSaving(true);
    setMessage(null);
    try {
      const workType = selectedCategory.label;
      const accountCategory = getCanonicalFinishingCategory(workType);
      const created = await createEmgFinishing({
        projectId: id,
        supplierId: form.supplierId ? Number(form.supplierId) : null,
        accountCategory,
        workType,
        areaName: form.areaName || null,
        quantity: Number(form.quantity),
        unit: form.unit,
        unitPrice: Number(form.unitPrice),
        workDate: form.workDate,
        description: form.description,
        notes: form.notes || null
      });
      let severity: 'success' | 'warning' = 'success';
      let text = 'تم تسجيل أعمال التشطيبات وترحيلها مباشرة بنجاح.';
      if (attachment) {
        try {
          await uploadEmgAttachment('finishing', created.id, attachment, { prepared: true });
          text = 'تم تسجيل أعمال التشطيبات ورفع المرفق بنجاح.';
        } catch {
          severity = 'warning';
          text = 'تم تسجيل أعمال التشطيبات، لكن تعذر رفع المرفق.';
        }
      }
      setMessage({ severity, text });
      draft.reset();
      setCreateOpen(false);
      setForm((prev) => ({ ...prev, areaName: '', quantity: '', unitPrice: '', description: '', notes: '' }));
      load();
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.message || 'تعذر تسجيل أعمال التشطيبات.' });
    } finally {
      draft.endSubmit();
      setSaving(false);
    }
  };

  const [pendingDelete, setPendingDelete] = useState<EmgFinishing | null>(null);

  const deleteRecord = (record: EmgFinishing) => {
    setPendingDelete(record);
  };

  const confirmDeleteRecord = async (reason?: string, previewStateVersion?: string) => {
    const record = pendingDelete;
    if (!record || !reason?.trim()) return;
    setPendingDelete(null);
    setMessage(null);
    try {
      await deleteEmgTransaction('finishing', record.id, reason.trim(), previewStateVersion);
      setMessage({ severity: 'success', text: 'تم إلغاء سجل التشطيبات ماليًا مع الاحتفاظ بسجل التدقيق وتحديث الأرصدة.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      load();
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر إلغاء السجل.' });
    }
  };

  const sectionScopedRecords = useMemo(() => {
    if (!activeSectionParam) return records;
    const canonical = getCanonicalFinishingCategory(activeSectionParam);
    return records.filter(
      (r) =>
        r.workType === activeSectionParam ||
        getCanonicalFinishingCategory(r.workType || '') === canonical ||
        (r.workType || '').includes(activeSectionParam)
    );
  }, [records, activeSectionParam]);

  const sectionScopedHistorical = useMemo(() => {
    if (!activeSectionParam) return historical;
    return historical.filter((h) => h.category === activeSectionParam || (h.category || '').includes(activeSectionParam));
  }, [historical, activeSectionParam]);

  const availableStatuses = useMemo(() => Array.from(new Set(sectionScopedRecords.map((r) => r.status).filter(Boolean))), [sectionScopedRecords]);
  const totalAmount = useMemo(() => sectionScopedRecords.reduce((sum, r) => sum + (r.totalAmount || 0), 0), [sectionScopedRecords]);
  const approvedCount = useMemo(() => sectionScopedRecords.filter((r) => r.status === 'معتمد' || r.status === 'مرحّل').length, [sectionScopedRecords]);
  const pendingCount = sectionScopedRecords.length - approvedCount;

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase();
    return sectionScopedRecords.filter((r) => {
      if (statusFilter !== 'all' && r.status !== statusFilter) return false;
      if (!q) return true;
      return `${r.description} ${r.workType || ''} ${r.areaName || ''} ${r.supplierName || ''} ${r.notes || ''}`
        .toLowerCase()
        .includes(q);
    });
  }, [sectionScopedRecords, search, statusFilter]);

  const paginated = useMemo(() => filtered.slice(page * rowsPerPage, page * rowsPerPage + rowsPerPage), [filtered, page, rowsPerPage]);

  useEffect(() => {
    setPage(0);
  }, [search, statusFilter]);

  if (loading && !project) return <WorkSectionSkeleton />;
  if (!project) return <Alert severity="error" action={<Button onClick={load}>إعادة المحاولة</Button>}>{projectError}</Alert>;

  const createForm = (
    <Box component="form" onSubmit={submit}>
      <Grid container spacing={2}>
        {/* Searchable Mobile-Friendly Approved Finishing Category Selector */}
        <Grid size={{ xs: 12, sm: 8 }}>
          <Autocomplete
            fullWidth
            size="small"
            options={categoryOptions}
            groupBy={(option) => option.group}
            getOptionLabel={(option) => option.label}
            value={selectedCategory}
            onChange={(_, val) => setSelectedCategory(val)}
            renderInput={(params) => (
              <TextField
                {...params}
                required
                label="بند أعمال التشطيبات (التصنيف المعتمد)"
                placeholder="ابحث عن البند مثل: المحارة، الكهرباء، السيراميك..."
                helperText={selectedCategory ? `التصنيف المحاسبي المرتبط: ${selectedCategory.canonicalAccountCategory}` : undefined}
              />
            )}
          />
        </Grid>
        <Grid size={{ xs: 12, sm: 4 }}>
          <TextField
            fullWidth
            size="small"
            required
            type="date"
            label="تاريخ العمل"
            value={form.workDate}
            onChange={(e) => update('workDate', e.target.value)}
            InputLabelProps={{ shrink: true }}
          />
        </Grid>

        <Grid size={12}>
          <TextField fullWidth size="small" required label="الوصف" value={form.description} onChange={(e) => update('description', e.target.value)} />
        </Grid>

        <Grid size={12}>
          <SmartEntryAdvisor
            projectId={id}
            description={form.description}
            unit={form.unit}
            quantity={form.quantity ? Number(form.quantity) : null}
            unitPrice={form.unitPrice ? Number(form.unitPrice) : null}
            onApply={(s) => {
              const matched = s.matchedSupplierName ? suppliers.find((x) => x.name === s.matchedSupplierName) : undefined;
              setForm((cur) => ({
                ...cur,
                unit: s.suggestedUnit || cur.unit,
                supplierId: matched ? String(matched.id) : cur.supplierId
              }));
            }}
          />
        </Grid>

        <Grid size={{ xs: 12, sm: 6 }}>
          <TextField fullWidth size="small" label="المنطقة / الدور" placeholder="مثال: الدور الثاني، الواجهة" value={form.areaName} onChange={(e) => update('areaName', e.target.value)} />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <FormControl fullWidth size="small">
            <InputLabel>المقاول / المورد</InputLabel>
            <Select value={form.supplierId} label="المقاول / المورد" onChange={(e) => update('supplierId', e.target.value)}>
              <MenuItem value="">بدون مقاول محدد</MenuItem>
              {suppliers
                .filter((s) => s.isActive)
                .map((s) => (
                  <MenuItem key={s.id} value={String(s.id)}>
                    {s.name}
                  </MenuItem>
                ))}
            </Select>
          </FormControl>
        </Grid>

        <Grid size={{ xs: 4 }}>
          <TextField
            fullWidth
            size="small"
            required
            type="number"
            inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }}
            label="الكمية"
            value={form.quantity}
            onChange={(e) => update('quantity', e.target.value)}
          />
        </Grid>
        <Grid size={{ xs: 4 }}>
          <TextField fullWidth size="small" required label="الوحدة" value={form.unit} onChange={(e) => update('unit', e.target.value)} />
        </Grid>
        <Grid size={{ xs: 4 }}>
          <TextField
            fullWidth
            size="small"
            required
            type="number"
            inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }}
            label="سعر الوحدة"
            value={form.unitPrice}
            onChange={(e) => update('unitPrice', e.target.value)}
          />
        </Grid>

        <Grid size={12}>
          <Grid container spacing={1.25}>
            <Grid size={{ xs: 4 }}>
              <Box sx={{ p: 1.25, borderRadius: 2, border: '1px solid', borderColor: 'divider', bgcolor: 'action.hover' }}>
                <Typography variant="caption" color="text.secondary" fontWeight={700}>
                  الكمية السابقة
                </Typography>
                <Typography variant="h4" fontWeight={800} sx={{ fontVariantNumeric: 'tabular-nums' }}>
                  {quantityPreview.previousQty.toLocaleString('en-US', { maximumFractionDigits: 2 })} {form.unit}
                </Typography>
              </Box>
            </Grid>
            <Grid size={{ xs: 4 }}>
              <Box sx={{ p: 1.25, borderRadius: 2, border: '1px solid', borderColor: 'divider', bgcolor: 'action.hover' }}>
                <Typography variant="caption" color="text.secondary" fontWeight={700}>
                  الحالية
                </Typography>
                <Typography variant="h4" color="primary.main" fontWeight={800} sx={{ fontVariantNumeric: 'tabular-nums' }}>
                  {quantityPreview.currentQty.toLocaleString('en-US', { maximumFractionDigits: 2 })} {form.unit}
                </Typography>
              </Box>
            </Grid>
            <Grid size={{ xs: 4 }}>
              <Box sx={{ p: 1.25, borderRadius: 2, border: '1px solid', borderColor: 'secondary.light', bgcolor: 'rgba(94, 53, 177, 0.06)' }}>
                <Typography variant="caption" color="text.secondary" fontWeight={700}>
                  التراكمي
                </Typography>
                <Typography variant="h4" color="secondary.main" fontWeight={900} sx={{ fontVariantNumeric: 'tabular-nums' }}>
                  {quantityPreview.cumulativeQty.toLocaleString('en-US', { maximumFractionDigits: 2 })} {form.unit}
                </Typography>
              </Box>
            </Grid>
          </Grid>
        </Grid>

        <Grid size={12}>
          <Box sx={{ p: 1.5, borderRadius: 2, border: '1px solid', borderColor: 'primary.light', bgcolor: 'rgba(30, 136, 229, 0.06)' }}>
            <Typography variant="caption" color="text.secondary" fontWeight={700}>
              الإجمالي المحسوب
            </Typography>
            <Typography variant="h3" color="primary.main" fontWeight={900} sx={{ fontVariantNumeric: 'tabular-nums' }}>
              {formatEmgMoney(total)}
            </Typography>
          </Box>
        </Grid>

        <Grid size={12}>
          <TextField fullWidth size="small" multiline minRows={2} label="ملاحظات" value={form.notes} onChange={(e) => update('notes', e.target.value)} />
        </Grid>

        <Grid size={12}>
          <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'stretch', sm: 'center' }} spacing={1.5}>
            <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
              <EmgAttachmentQualityControl preserveOriginal={draft.originalQuality} onChange={draft.changeQuality} attachment={draft.entries[0]?.result} disabled={saving} />
              <Button component="label" size="small" variant="outlined" startIcon={<IconCamera size={16} />} sx={{ borderRadius: 2 }}>
                كاميرا
                <input hidden type="file" accept="image/*" capture="environment" onChange={(e) => { if (e.target.files?.length) void draft.select(Array.from(e.target.files)); e.currentTarget.value = ''; }} />
              </Button>
              <Button component="label" size="small" variant="outlined" startIcon={<IconPaperclip size={16} />} sx={{ borderRadius: 2 }}>
                {attachment ? `المرفق: ${attachment.name}` : 'إرفاق مستخلص أو فاتورة'}
                <input hidden type="file" accept=".pdf,.jpg,.jpeg,.png,.webp,.xlsx,.xls,.doc,.docx" onChange={(e) => { if (e.target.files?.length) void draft.select(Array.from(e.target.files)); e.currentTarget.value = ''; }} />
              </Button>
            </Stack>
            <Stack direction="row" spacing={1.25} justifyContent="flex-end">
              <Button onClick={() => setCreateOpen(false)} disabled={saving} color="inherit" sx={{ borderRadius: 2, fontWeight: 700 }}>
                إلغاء
              </Button>
              <Button
                type="submit"
                disabled={saving || draft.preparing}
                variant="contained"
                color="secondary"
                startIcon={saving ? <CircularProgress size={16} color="inherit" /> : <IconPlus size={18} />}
                sx={{ borderRadius: 2, fontWeight: 700, px: 3 }}
              >
                {saving ? 'جاري الحفظ...' : 'حفظ وترحيل التشطيبات'}
              </Button>
            </Stack>
          </Stack>
        </Grid>
      </Grid>
    </Box>
  );

  return (
    <>
      <WorkSectionShell
        project={project}
        activeSection="finishing"
        activeFinishingSection={activeSectionParam || undefined}
        sectionSummary={activeSectionParam ? extractCategoryFinancialSummary(project, activeSectionParam) : null}
        title={activeSectionParam ? `أعمال التشطيبات — ${activeSectionParam}` : 'أعمال التشطيبات'}
        addButtonLabel={activeSectionParam ? `تسجيل عمل (${activeSectionParam})` : 'تسجيل عمل تشطيبات جديد'}
        canCreate={canCreate}
        onOpenCreate={() => {
          setMessage(null);
          openOperationEntry({
            projectId: id,
            sectionKey: activeSectionParam || projectFinishingSections[0] || 'finishing',
            onCreated: () => load()
          });
        }}
        onRefresh={load}
        loading={loading}
        detailWarnings={warnings}
        message={message}
        onCloseMessage={() => setMessage(null)}
        historical={sectionScopedHistorical}
        totalAmount={totalAmount}
        totalCount={sectionScopedRecords.length}
        approvedCount={approvedCount}
        pendingCount={pendingCount}
        search={search}
        onSearchChange={setSearch}
        statusFilter={statusFilter}
        onStatusFilterChange={setStatusFilter}
        availableStatuses={availableStatuses}
        filteredCount={filtered.length}
        page={page}
        rowsPerPage={rowsPerPage}
        onPageChange={setPage}
        onRowsPerPageChange={setRowsPerPage}
        createModalOpen={createOpen}
        createModalTitle={activeSectionParam ? `تسجيل أعمال — ${activeSectionParam}` : 'تسجيل أعمال تشطيبات جديدة'}
        onCloseCreateModal={() => !saving && setCreateOpen(false)}
        createModalContent={createForm}
      >
        {projectFinishingSections.length > 0 && (
          <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap sx={{ px: 2, pt: 1.5, pb: 0.75 }}>
            <Chip
              size="small"
              label="كل أقسام التشطيبات"
              color={!activeSectionParam ? 'secondary' : 'default'}
              variant={!activeSectionParam ? 'filled' : 'outlined'}
              clickable
              onClick={() => {
                const next = new URLSearchParams(searchParams);
                next.delete('section');
                setSearchParams(next, { replace: true });
              }}
              sx={{ fontWeight: 700 }}
            />
            {projectFinishingSections.map((sec) => (
              <Chip
                key={sec}
                size="small"
                label={sec}
                color={activeSectionParam === sec ? 'secondary' : 'default'}
                variant={activeSectionParam === sec ? 'filled' : 'outlined'}
                clickable
                onClick={() => {
                  const next = new URLSearchParams(searchParams);
                  next.set('section', sec);
                  setSearchParams(next, { replace: true });
                }}
                sx={{ fontWeight: 700 }}
              />
            ))}
          </Stack>
        )}
        {downMD ? (
          <Stack spacing={1.25} sx={{ p: 1.5 }}>
            {paginated.length === 0 ? (
              <Typography color="text.secondary" sx={{ py: 4, textAlign: 'center', fontWeight: 600 }}>
                {search || statusFilter !== 'all' ? 'لا توجد سجلات تشطيبات مطابقة.' : 'لا توجد أعمال تشطيبات مسجلة حتى الآن.'}
              </Typography>
            ) : (
              paginated.map((record) => (
                <Card key={record.id} variant="outlined" sx={{ borderRadius: 2.5 }}>
                  <CardContent sx={{ p: 1.75, '&:last-child': { pb: 1.75 } }}>
                    <Stack spacing={0.85}>
                      <Stack direction="row" justifyContent="space-between" alignItems="flex-start" spacing={1}>
                        <Box sx={{ minWidth: 0 }}>
                          <Typography variant="subtitle1" sx={{ fontWeight: 800 }}>
                            {record.description}
                          </Typography>
                          {record.workType && <Chip size="small" variant="outlined" label={record.workType} sx={{ mt: 0.35, height: 22, fontWeight: 700 }} />}
                        </Box>
                        <Typography variant="subtitle1" color="primary.main" sx={{ fontWeight: 900, fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
                          {formatEmgMoney(record.totalAmount)}
                        </Typography>
                      </Stack>
                      <Typography variant="caption" color="text.secondary">
                        {new Date(record.workDate).toLocaleDateString('ar-EG-u-nu-latn')} ·{' '}
                        {record.valuationBasis === 'direct_amount' || record.quantity == null
                          ? 'مقطوعية (مبلغ مباشر)'
                          : `${record.quantity} ${record.unit} × ${record.unitPrice != null ? formatEmgMoney(record.unitPrice, '') : '—'}`}{' '}
                        · {record.areaName || '—'}
                      </Typography>
                      <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" useFlexGap>
                        <WorkStatusChip status={record.status} />
                        <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
                          <OperationFinancialActions
                            projectId={record.projectId}
                            entityType="finishing"
                            entityId={record.id}
                            description={record.description}
                            totalAmount={record.totalAmount}
                            status={record.status}
                            supplierId={record.supplierId}
                            partyName={record.supplierName || undefined}
                            onMutated={load}
                          />
                          <Button size="small" variant="outlined" onClick={() => setAttachmentTarget(record.id)} startIcon={<IconPaperclip size={14} />}>
                            المرفقات
                          </Button>
                          {record.status !== 'ملغى' && (
                            <Button size="small" color="error" onClick={() => void deleteRecord(record)} startIcon={<IconTrash size={14} />}>
                              إلغاء
                            </Button>
                          )}
                        </Stack>
                      </Stack>
                    </Stack>
                  </CardContent>
                </Card>
              ))
            )}
          </Stack>
        ) : (
          <TableContainer sx={{ maxHeight: 580, overflowX: 'auto' }}>
            <Table stickyHeader size="small">
              <TableHead>
                <TableRow>
                  <TableCell sx={{ fontWeight: 800 }}>التاريخ</TableCell>
                  <TableCell sx={{ fontWeight: 800 }}>الوصف والبند المعتمد</TableCell>
                  <TableCell sx={{ fontWeight: 800 }}>المنطقة / الدور</TableCell>
                  <TableCell sx={{ fontWeight: 800 }}>المقاول / المورد</TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    الكمية × السعر
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    الإجمالي
                  </TableCell>
                  <TableCell align="center" sx={{ fontWeight: 800 }}>
                    الحالة
                  </TableCell>
                  <TableCell align="center" sx={{ fontWeight: 800 }}>
                    الإجراءات
                  </TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {paginated.length === 0 ? (
                  <TableRow>
                    <TableCell colSpan={8} align="center" sx={{ py: 5 }}>
                      <Typography color="text.secondary" fontWeight={600}>
                        {search || statusFilter !== 'all' ? 'لا توجد سجلات تشطيبات مطابقة.' : 'لا توجد أعمال تشطيبات مسجلة حتى الآن.'}
                      </Typography>
                    </TableCell>
                  </TableRow>
                ) : (
                  paginated.map((record) => (
                    <TableRow key={record.id} hover>
                      <TableCell sx={{ whiteSpace: 'nowrap' }}>{new Date(record.workDate).toLocaleDateString('ar-EG-u-nu-latn')}</TableCell>
                      <TableCell sx={{ maxWidth: 300 }}>
                        <Typography variant="body2" fontWeight={700}>
                          {record.description}
                        </Typography>
                        {record.workType && <Chip size="small" variant="outlined" label={record.workType} sx={{ mt: 0.35, height: 20, fontWeight: 600 }} />}
                      </TableCell>
                      <TableCell>{record.areaName || '—'}</TableCell>
                      <TableCell>{record.supplierName || '—'}</TableCell>
                      <TableCell align="right" sx={{ whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}>
                        {record.valuationBasis === 'direct_amount' || record.quantity == null ? (
                          <Chip size="small" variant="outlined" label="مقطوعية" sx={{ fontWeight: 700 }} />
                        ) : (
                          <>
                            <Typography variant="body2" fontWeight={600}>
                              {record.quantity} {record.unit}
                            </Typography>
                            <Typography variant="caption" color="text.secondary">
                              {record.unitPrice != null ? formatEmgMoney(record.unitPrice) : '—'}
                            </Typography>
                          </>
                        )}
                      </TableCell>
                      <TableCell align="right" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
                        {formatEmgMoney(record.totalAmount)}
                      </TableCell>
                      <TableCell align="center">
                        <WorkStatusChip status={record.status} />
                      </TableCell>
                      <TableCell align="center" sx={{ whiteSpace: 'nowrap' }}>
                        <Stack direction="row" spacing={0.5} justifyContent="center" flexWrap="wrap" useFlexGap>
                          <OperationFinancialActions
                            projectId={record.projectId}
                            entityType="finishing"
                            entityId={record.id}
                            description={record.description}
                            totalAmount={record.totalAmount}
                            status={record.status}
                            supplierId={record.supplierId}
                            partyName={record.supplierName || undefined}
                            onMutated={load}
                          />
                          <Button size="small" onClick={() => setAttachmentTarget(record.id)} startIcon={<IconPaperclip size={14} />}>
                            المرفقات
                          </Button>
                          {record.status !== 'ملغى' && (
                            <Button size="small" color="error" onClick={() => void deleteRecord(record)} startIcon={<IconTrash size={14} />}>
                              إلغاء
                            </Button>
                          )}
                        </Stack>
                      </TableCell>
                    </TableRow>
                  ))
                )}
              </TableBody>
            </Table>
          </TableContainer>
        )}
      </WorkSectionShell>

      <Dialog open={attachmentTarget !== null} onClose={() => setAttachmentTarget(null)} fullWidth maxWidth="md">
        <DialogTitle sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
          مرفقات سجل التشطيبات
          <IconButton aria-label="إغلاق" onClick={() => setAttachmentTarget(null)} size="small">
            <IconX size={18} />
          </IconButton>
        </DialogTitle>
        <DialogContent dividers>{attachmentTarget !== null && <AttachmentGallery entityType="finishing" entityId={attachmentTarget} />}</DialogContent>
      </Dialog>
      <ConfirmDialog
        open={Boolean(pendingDelete)}
        title="إلغاء الحركة بالكامل"
        message="سيتم إلغاء الحركة وعكس جميع آثارها المحاسبية والارتباطات الخاصة بها تلقائياً."
        confirmLabel="إلغاء الحركة بالكامل"
        requireReason
        impactTarget={pendingDelete ? { entityType: 'finishing', entityId: pendingDelete.id } : null}
        onCancel={() => setPendingDelete(null)}
        onConfirm={(reason, stateVersion) => void confirmDeleteRecord(reason, stateVersion)}
      />
    </>
  );
}
