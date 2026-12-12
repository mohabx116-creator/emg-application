import { invalidateEmgFinancialCaches, useEmgSupplierDirectoryCache } from 'hooks/useEmgData';
import { useActiveProject } from 'contexts/ActiveProjectContext';
import { getLocalIsoDate } from 'utils/emgFormatting';
import useAttachmentPreparation from 'hooks/useAttachmentPreparation';
import EmgAttachmentQualityControl from 'ui-component/emg/EmgAttachmentQualityControl';
import useProjectWork from '../useProjectWork';
import { FormEvent, useEffect, useMemo, useState } from 'react';
import {
  Alert,
  Box,
  Button,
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
import { IconPaperclip, IconPlus, IconTrash, IconX } from '@tabler/icons-react';
import { useParams } from 'react-router-dom';
import AttachmentGallery from 'ui-component/emg/AttachmentGallery';
import ConfirmDialog from 'ui-component/emg/ConfirmDialog';
import OperationFinancialActions from 'ui-component/emg/OperationFinancialActions';
import SmartEntryAdvisor from 'ui-component/emg/SmartEntryAdvisor';
import {
  createEmgExcavation,
  deleteEmgTransaction,
  getEmgExcavation,
  uploadEmgAttachment
} from 'api/emg';
import type { EmgExcavation } from 'api/emg';
import useAuth from 'hooks/useAuth';
import WorkSectionShell, { formatWorkMoney, WorkSectionSkeleton, WorkStatusChip } from '../WorkSectionShell';
import WorkSectionMobileCard from '../WorkSectionMobileCard';


export default function EmgExcavation() {
  const theme = useTheme();
  const downMD = useMediaQuery(theme.breakpoints.down('md'));
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));
  const { projectId } = useParams();
  const { openOperationEntry } = useActiveProject();
  const id = Number(projectId);
  const { user } = useAuth();
  const canCreate = !user?.permissions || user.permissions.includes('excavation.create') || user.permissions.includes('excavation.manage');

  const { project, projectError, records, historical, warnings, loading, load } = useProjectWork(id, 'excavation', getEmgExcavation);
  const { data: suppliers = [] } = useEmgSupplierDirectoryCache();
  const [saving, setSaving] = useState(false);
  const [createOpen, setCreateOpen] = useState(false);
  const [message, setMessage] = useState<{ severity: 'success' | 'warning' | 'error'; text: string } | null>(null);
  const draft = useAttachmentPreparation(`${id}:${createOpen}`);
  const attachment = draft.entries[0]?.result?.file;
  const [attachmentTarget, setAttachmentTarget] = useState<number | null>(null);

  const [search, setSearch] = useState('');
  const [statusFilter, setStatusFilter] = useState('all');
  const [page, setPage] = useState(0);
  const [rowsPerPage, setRowsPerPage] = useState(25);

  const [form, setForm] = useState({
    calculationMethod: 'كمية مباشرة',
    directQuantity: '',
    length: '',
    width: '',
    depth: '',
    unit: 'م3',
    unitPrice: '',
    supplierId: '',
    soilType: '',
    description: '',
    excavationDate: getLocalIsoDate(),
    notes: ''
  });

  useEffect(() => {
    setPage(0);
  }, [id]);

  const calculatedQuantity = useMemo(() => {
    const length = Number(form.length) || 0;
    const width = Number(form.width) || 0;
    const depth = Number(form.depth) || 0;
    if (form.calculationMethod === 'مساحة') return length * width;
    if (form.calculationMethod === 'حجم') return length * width * depth;
    return Number(form.directQuantity) || 0;
  }, [form]);

  const calculatedTotal = calculatedQuantity * (Number(form.unitPrice) || 0);
  const update = (key: keyof typeof form, value: string) => setForm((current) => ({ ...current, [key]: value }));

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!draft.beginSubmit()) return;
    setSaving(true);
    setMessage(null);
    try {
      const created = await createEmgExcavation({
        projectId: id,
        supplierId: form.supplierId ? Number(form.supplierId) : null,
        calculationMethod: form.calculationMethod,
        directQuantity: form.directQuantity ? Number(form.directQuantity) : null,
        length: form.length ? Number(form.length) : null,
        width: form.width ? Number(form.width) : null,
        depth: form.depth ? Number(form.depth) : null,
        unit: form.unit,
        unitPrice: Number(form.unitPrice),
        soilType: form.soilType || null,
        description: form.description,
        excavationDate: form.excavationDate,
        notes: form.notes || null
      });
      let severity: 'success' | 'warning' = 'success';
      let text = 'تم تسجيل أعمال الحفر بنجاح.';
      if (attachment) {
        try {
          await uploadEmgAttachment('excavation', created.id, attachment, { prepared: true });
          text = 'تم تسجيل أعمال الحفر ورفع المرفق بنجاح.';
        } catch {
          severity = 'warning';
          text = 'تم تسجيل أعمال الحفر، لكن تعذر رفع المرفق.';
        }
      }
      setMessage({ severity, text });
      draft.reset();
      setCreateOpen(false);
      setForm({ ...form, directQuantity: '', length: '', width: '', depth: '', unitPrice: '', soilType: '', description: '', notes: '' });
      load();
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.message || 'تعذر تسجيل أعمال الحفر.' });
    } finally {
      draft.endSubmit();
      setSaving(false);
    }
  };

  const [pendingDelete, setPendingDelete] = useState<EmgExcavation | null>(null);

  const deleteRecord = (record: EmgExcavation) => {
    setPendingDelete(record);
  };

  const confirmDeleteRecord = async (reason?: string, previewStateVersion?: string) => {
    const record = pendingDelete;
    if (!record || !reason?.trim()) return;
    setPendingDelete(null);
    setMessage(null);
    try {
      await deleteEmgTransaction('excavation', record.id, reason.trim(), previewStateVersion);
      setMessage({ severity: 'success', text: 'تم إلغاء سجل الحفر ماليًا مع الاحتفاظ بسجل التدقيق وتحديث الأرصدة.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      load();
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر إلغاء السجل.' });
    }
  };

  const availableStatuses = useMemo(() => Array.from(new Set(records.map((r) => r.status).filter(Boolean))), [records]);
  const totalAmount = useMemo(() => records.reduce((sum, r) => sum + (r.totalAmount || 0), 0), [records]);
  const approvedCount = useMemo(() => records.filter((r) => r.status === 'معتمد' || r.status === 'مرحّل').length, [records]);
  const pendingCount = records.length - approvedCount;

  const filtered = useMemo(() => {
    const q = search.trim().toLowerCase();
    return records.filter((r) => {
      if (statusFilter !== 'all' && r.status !== statusFilter) return false;
      if (!q) return true;
      return `${r.description} ${r.soilType || ''} ${r.supplierName || ''} ${r.calculationMethod || ''} ${r.notes || ''}`
        .toLowerCase()
        .includes(q);
    });
  }, [records, search, statusFilter]);

  const paginated = useMemo(() => filtered.slice(page * rowsPerPage, page * rowsPerPage + rowsPerPage), [filtered, page, rowsPerPage]);

  useEffect(() => {
    setPage(0);
  }, [search, statusFilter]);

  if (loading && !project) return <WorkSectionSkeleton />;
  if (!project) return <Alert severity="error" action={<Button onClick={load}>إعادة المحاولة</Button>}>{projectError}</Alert>;

  const createForm = (
    <Box component="form" onSubmit={submit}>
      <Grid container spacing={2}>
        <Grid size={{ xs: 12, sm: 6 }}>
          <FormControl fullWidth size="small">
            <InputLabel>طريقة الحساب</InputLabel>
            <Select value={form.calculationMethod} label="طريقة الحساب" onChange={(e) => update('calculationMethod', e.target.value)}>
              <MenuItem value="كمية مباشرة">كمية مباشرة</MenuItem>
              <MenuItem value="مساحة">مساحة (طول × عرض)</MenuItem>
              <MenuItem value="حجم">حجم (طول × عرض × عمق)</MenuItem>
            </Select>
          </FormControl>
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <TextField fullWidth size="small" required type="date" label="تاريخ الحفر" value={form.excavationDate} onChange={(e) => update('excavationDate', e.target.value)} InputLabelProps={{ shrink: true }} />
        </Grid>

        <Grid size={12}>
          <TextField fullWidth size="small" required label="الوصف" value={form.description} onChange={(e) => update('description', e.target.value)} />
        </Grid>

        <Grid size={12}>
          <SmartEntryAdvisor
            projectId={id}
            description={form.description}
            unit={form.unit}
            quantity={calculatedQuantity || null}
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

        {form.calculationMethod === 'كمية مباشرة' ? (
          <Grid size={{ xs: 12, sm: 4 }}>
            <TextField fullWidth size="small" required type="number" inputProps={{ step: 'any' }} label="الكمية المباشرة" value={form.directQuantity} onChange={(e) => update('directQuantity', e.target.value)} />
          </Grid>
        ) : (
          <>
            <Grid size={{ xs: 4 }}>
              <TextField fullWidth size="small" required type="number" inputProps={{ step: 'any' }} label="الطول" value={form.length} onChange={(e) => update('length', e.target.value)} />
            </Grid>
            <Grid size={{ xs: 4 }}>
              <TextField fullWidth size="small" required type="number" inputProps={{ step: 'any' }} label="العرض" value={form.width} onChange={(e) => update('width', e.target.value)} />
            </Grid>
            {form.calculationMethod === 'حجم' && (
              <Grid size={{ xs: 4 }}>
                <TextField fullWidth size="small" required type="number" inputProps={{ step: 'any' }} label="العمق" value={form.depth} onChange={(e) => update('depth', e.target.value)} />
              </Grid>
            )}
          </>
        )}

        <Grid size={{ xs: 6, sm: 4 }}>
          <TextField fullWidth size="small" required label="الوحدة" value={form.unit} onChange={(e) => update('unit', e.target.value)} />
        </Grid>
        <Grid size={{ xs: 6, sm: 4 }}>
          <TextField fullWidth size="small" required type="number" inputProps={{ step: 'any' }} label="سعر الوحدة" value={form.unitPrice} onChange={(e) => update('unitPrice', e.target.value)} />
        </Grid>

        <Grid size={{ xs: 12, sm: 6 }}>
          <FormControl fullWidth size="small">
            <InputLabel>المقاول / المورد</InputLabel>
            <Select value={form.supplierId} label="المقاول / المورد" onChange={(e) => update('supplierId', e.target.value)}>
              <MenuItem value="">بدون مقاول محدد</MenuItem>
              {suppliers.filter((s) => s.isActive).map((s) => (
                <MenuItem key={s.id} value={s.id}>{s.name}</MenuItem>
              ))}
            </Select>
          </FormControl>
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <TextField fullWidth size="small" label="نوع التربة" value={form.soilType} onChange={(e) => update('soilType', e.target.value)} />
        </Grid>

        <Grid size={12}>
          <Box sx={{ p: 1.5, borderRadius: 2, border: '1px solid', borderColor: 'primary.light', bgcolor: 'rgba(30, 136, 229, 0.06)' }}>
            <Stack direction="row" justifyContent="space-between" alignItems="center">
              <Box>
                <Typography variant="caption" color="text.secondary" fontWeight={700}>الكمية المحسوبة</Typography>
                <Typography variant="h4" fontWeight={800}>{calculatedQuantity} {form.unit}</Typography>
              </Box>
              <Box sx={{ textAlign: 'end' }}>
                <Typography variant="caption" color="text.secondary" fontWeight={700}>الإجمالي المحسوب</Typography>
                <Typography variant="h3" color="primary.main" fontWeight={900}>{formatWorkMoney(calculatedTotal)}</Typography>
              </Box>
            </Stack>
          </Box>
        </Grid>

        <Grid size={12}>
          <TextField fullWidth size="small" multiline minRows={2} label="ملاحظات" value={form.notes} onChange={(e) => update('notes', e.target.value)} />
        </Grid>

        <Grid size={12}>
          <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'stretch', sm: 'center' }} spacing={1.5}>
            <EmgAttachmentQualityControl preserveOriginal={draft.originalQuality} onChange={draft.changeQuality} attachment={draft.entries[0]?.result} disabled={saving} />
              <Button component="label" size="small" variant="outlined" startIcon={<IconPaperclip size={16} />} sx={{ borderRadius: 2 }}>
              {attachment ? `المرفق: ${attachment.name}` : 'إرفاق مستند أو قياس (اختياري)'}
              <input hidden type="file" accept=".pdf,.jpg,.jpeg,.png,.webp,.xlsx,.xls,.doc,.docx" onChange={(e) => { if (e.target.files?.length) void draft.select(Array.from(e.target.files)); e.currentTarget.value = ''; }} />
            </Button>
            <Stack direction="row" spacing={1.25} justifyContent="flex-end">
              <Button onClick={() => setCreateOpen(false)} disabled={saving} color="inherit" sx={{ borderRadius: 2, fontWeight: 700 }}>إلغاء</Button>
              <Button type="submit" disabled={saving || draft.preparing} variant="contained" color="secondary" startIcon={saving ? <CircularProgress size={16} color="inherit" /> : <IconPlus size={18} />} sx={{ borderRadius: 2, fontWeight: 700, px: 3 }}>
                {saving ? 'جاري الحفظ...' : 'تسجيل الحفر'}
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
        activeSection="excavation"
        title="أعمال الحفر"
        addButtonLabel="تسجيل عمل حفر جديد"
        canCreate={canCreate}
        onOpenCreate={() => {
          setMessage(null);
          openOperationEntry({ projectId: id, sectionKey: 'excavation', onCreated: () => load() });
        }}
        onRefresh={load}
        loading={loading}
        detailWarnings={warnings}
        message={message}
        onCloseMessage={() => setMessage(null)}
        historical={historical}
        totalAmount={totalAmount}
        totalCount={records.length}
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
        createModalTitle="تسجيل أعمال حفر جديدة"
        onCloseCreateModal={() => !saving && setCreateOpen(false)}
        createModalContent={createForm}
      >
        {downMD ? (
          <Stack spacing={1.25} sx={{ p: 1.5 }}>
            {paginated.length === 0 ? (
              <Typography color="text.secondary" sx={{ py: 4, textAlign: 'center', fontWeight: 600 }}>
                {search || statusFilter !== 'all' ? 'لا توجد سجلات حفر مطابقة.' : 'لا توجد أعمال حفر مسجلة حتى الآن.'}
              </Typography>
            ) : (
              paginated.map((record) => (
                <WorkSectionMobileCard
                  key={record.id}
                  dateLabel={new Date(record.excavationDate).toLocaleDateString('ar-EG-u-nu-latn')}
                  description={record.description}
                  subtitle={record.soilType ? `نوع التربة: ${record.soilType}` : undefined}
                  badgeLabel={record.calculationMethod}
                  counterparty={record.supplierName || undefined}
                  quantityText={record.valuationBasis === 'direct_amount' || record.calculatedQuantity == null ? 'مقطوعية' : `${record.calculatedQuantity} ${record.unit}`}
                  unitPriceText={record.valuationBasis === 'direct_amount' || record.unitPrice == null ? '—' : formatWorkMoney(record.unitPrice, record.currency)}
                  totalAmountText={formatWorkMoney(record.totalAmount, record.currency)}
                  status={record.status}
                  onOpenAttachments={() => setAttachmentTarget(record.id)}
                  onDelete={() => void deleteRecord(record)}
                />
              ))
            )}
          </Stack>
        ) : (
        <TableContainer sx={{ maxHeight: 580, overflowX: 'auto' }}>
          <Table stickyHeader size="small">
            <TableHead>
              <TableRow>
                <TableCell sx={{ fontWeight: 800 }}>التاريخ</TableCell>
                <TableCell sx={{ fontWeight: 800 }}>الوصف ونوع التربة</TableCell>
                <TableCell sx={{ fontWeight: 800 }}>المقاول / المورد</TableCell>
                <TableCell align="right" sx={{ fontWeight: 800 }}>الكمية × السعر</TableCell>
                <TableCell align="right" sx={{ fontWeight: 800 }}>الإجمالي</TableCell>
                <TableCell align="center" sx={{ fontWeight: 800 }}>الحالة</TableCell>
                <TableCell align="center" sx={{ fontWeight: 800 }}>الإجراءات</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {paginated.length === 0 ? (
                <TableRow>
                  <TableCell colSpan={7} align="center" sx={{ py: 5 }}>
                    <Typography color="text.secondary" fontWeight={600}>
                      {search || statusFilter !== 'all' ? 'لا توجد سجلات حفر مطابقة.' : 'لا توجد أعمال حفر مسجلة حتى الآن.'}
                    </Typography>
                  </TableCell>
                </TableRow>
              ) : (
                paginated.map((record) => (
                  <TableRow key={record.id} hover>
                    <TableCell sx={{ whiteSpace: 'nowrap' }}>{new Date(record.excavationDate).toLocaleDateString('ar-EG-u-nu-latn')}</TableCell>
                    <TableCell sx={{ maxWidth: 300 }}>
                      <Typography variant="body2" fontWeight={700}>{record.description}</Typography>
                      <Typography variant="caption" color="text.secondary">
                        {record.calculationMethod}{record.soilType ? ` · ${record.soilType}` : ''}
                      </Typography>
                    </TableCell>
                    <TableCell>{record.supplierName || '—'}</TableCell>
                    <TableCell align="right" sx={{ whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}>
                      {record.valuationBasis === 'direct_amount' || record.calculatedQuantity == null ? (
                        <Chip size="small" variant="outlined" label="مقطوعية" sx={{ fontWeight: 700 }} />
                      ) : (
                        <>
                          <Chip size="small" variant="outlined" label={`${record.calculatedQuantity} ${record.unit}`} sx={{ fontWeight: 600 }} />
                          <Typography variant="caption" color="text.secondary" display="block">
                            سعر: {record.unitPrice != null ? formatWorkMoney(record.unitPrice, record.currency) : '—'}
                          </Typography>
                        </>
                      )}
                    </TableCell>
                    <TableCell align="right" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
                      {formatWorkMoney(record.totalAmount, record.currency)}
                    </TableCell>
                    <TableCell align="center"><WorkStatusChip status={record.status} /></TableCell>
                    <TableCell align="center" sx={{ whiteSpace: 'nowrap' }}>
                      <Stack direction="row" spacing={0.5} justifyContent="center" flexWrap="wrap" useFlexGap>
                        <OperationFinancialActions
                          projectId={record.projectId}
                          entityType="excavation"
                          entityId={record.id}
                          description={record.description || record.soilType || `حفر #${record.id}`}
                          totalAmount={record.totalAmount}
                          status={record.status}
                          supplierId={record.supplierId}
                          partyName={record.supplierName || undefined}
                          onMutated={load}
                        />
                        <Button size="small" onClick={() => setAttachmentTarget(record.id)} startIcon={<IconPaperclip size={14} />}>المرفقات</Button>
                        {record.status !== 'ملغى' && <Button size="small" color="error" onClick={() => void deleteRecord(record)} startIcon={<IconTrash size={14} />}>إلغاء</Button>}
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

      <Dialog open={attachmentTarget !== null} onClose={() => setAttachmentTarget(null)} fullWidth fullScreen={downSM} maxWidth="md">
        <DialogTitle sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
          مرفقات سجل الحفر
          <IconButton aria-label="إغلاق" onClick={() => setAttachmentTarget(null)} size="small"><IconX size={18} /></IconButton>
        </DialogTitle>
        <DialogContent dividers>
          {attachmentTarget !== null && <AttachmentGallery entityType="excavation" entityId={attachmentTarget} />}
        </DialogContent>
      </Dialog>
      <ConfirmDialog
        open={Boolean(pendingDelete)}
        title="إلغاء الحركة بالكامل"
        message="سيتم إلغاء الحركة وعكس جميع آثارها المحاسبية والارتباطات الخاصة بها تلقائياً."
        confirmLabel="إلغاء الحركة بالكامل"
        requireReason
        impactTarget={pendingDelete ? { entityType: 'excavation', entityId: pendingDelete.id } : null}
        onCancel={() => setPendingDelete(null)}
        onConfirm={(reason, stateVersion) => void confirmDeleteRecord(reason, stateVersion)}
      />
    </>
  );
}
