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
  createEmgConcrete,
  deleteEmgTransaction,
  getEmgConcrete,
  uploadEmgAttachment
} from 'api/emg';
import type { EmgConcrete } from 'api/emg';
import useAuth from 'hooks/useAuth';
import WorkSectionShell, { formatWorkMoney, WorkSectionSkeleton, WorkStatusChip } from '../WorkSectionShell';
import WorkSectionMobileCard from '../WorkSectionMobileCard';


export default function EmgConcrete() {
  const theme = useTheme();
  const downMD = useMediaQuery(theme.breakpoints.down('md'));
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));
  const { projectId } = useParams();
  const { openOperationEntry } = useActiveProject();
  const id = Number(projectId);
  const { user } = useAuth();
  const canCreate = !user?.permissions || user.permissions.includes('concrete.create') || user.permissions.includes('concrete.manage');

  const { project, projectError, records, historical, warnings, loading, load } = useProjectWork(id, 'concrete', getEmgConcrete);
  const { data: suppliers = [] } = useEmgSupplierDirectoryCache();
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

  const [form, setForm] = useState({
    concreteType: 'خرسانة مسلحة',
    accountCategory: 'المقاول',
    elementType: '',
    mixGrade: '',
    quantity: '',
    unit: 'م3',
    unitPrice: '',
    pourDate: getLocalIsoDate(),
    deliveryNoteNumber: '',
    description: '',
    supplierId: '',
    notes: ''
  });

  useEffect(() => {
    setPage(0);
  }, [id]);

  const total = useMemo(() => (Number(form.quantity) || 0) * (Number(form.unitPrice) || 0), [form.quantity, form.unitPrice]);
  const update = (key: keyof typeof form, value: string) => setForm((current) => ({ ...current, [key]: value }));

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!draft.beginSubmit()) return;
    setSaving(true);
    setMessage(null);
    try {
      const created = await createEmgConcrete({
        projectId: id,
        supplierId: form.supplierId ? Number(form.supplierId) : null,
        accountCategory: form.accountCategory,
        concreteType: form.concreteType,
        elementType: form.elementType,
        mixGrade: form.mixGrade || null,
        quantity: Number(form.quantity),
        unit: form.unit,
        unitPrice: Number(form.unitPrice),
        pourDate: form.pourDate,
        deliveryNoteNumber: form.deliveryNoteNumber || null,
        description: form.description,
        notes: form.notes || null
      });
      let severity: 'success' | 'warning' = 'success';
      let text = 'تم تسجيل أعمال الخرسانة بنجاح.';
      if (attachment) {
        try {
          await uploadEmgAttachment('concrete', created.id, attachment, { prepared: true });
          text = 'تم تسجيل أعمال الخرسانة ورفع المرفق بنجاح.';
        } catch {
          severity = 'warning';
          text = 'تم تسجيل أعمال الخرسانة، لكن تعذر رفع المرفق.';
        }
      }
      setMessage({ severity, text });
      draft.reset();
      setCreateOpen(false);
      setForm({ ...form, elementType: '', mixGrade: '', quantity: '', unitPrice: '', deliveryNoteNumber: '', description: '', notes: '' });
      load();
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.message || 'تعذر تسجيل أعمال الخرسانة.' });
    } finally {
      draft.endSubmit();
      setSaving(false);
    }
  };

  const [pendingDelete, setPendingDelete] = useState<EmgConcrete | null>(null);

  const deleteRecord = (record: EmgConcrete) => {
    setPendingDelete(record);
  };

  const confirmDeleteRecord = async (reason?: string, previewStateVersion?: string) => {
    const record = pendingDelete;
    if (!record || !reason?.trim()) return;
    setPendingDelete(null);
    setMessage(null);
    try {
      await deleteEmgTransaction('concrete', record.id, reason.trim(), previewStateVersion);
      setMessage({ severity: 'success', text: 'تم إلغاء سجل الخرسانة ماليًا مع الاحتفاظ بسجل التدقيق وتحديث الأرصدة.' });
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
      return `${r.description} ${r.concreteType} ${r.elementType || ''} ${r.mixGrade || ''} ${r.supplierName || ''} ${r.deliveryNoteNumber || ''}`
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
        <Grid size={{ xs: 12, sm: 4 }}>
          <FormControl fullWidth size="small">
            <InputLabel>نوع الخرسانة</InputLabel>
            <Select value={form.concreteType} label="نوع الخرسانة" onChange={(e) => update('concreteType', e.target.value)}>
              <MenuItem value="خرسانة مسلحة">خرسانة مسلحة</MenuItem>
              <MenuItem value="خرسانة عادية">خرسانة عادية</MenuItem>
              <MenuItem value="خرسانة جاهزة">خرسانة جاهزة</MenuItem>
              <MenuItem value="بمب ومضخات">بمب ومضخات</MenuItem>
            </Select>
          </FormControl>
        </Grid>
        <Grid size={{ xs: 12, sm: 4 }}>
          <FormControl fullWidth size="small">
            <InputLabel>فئة الحساب</InputLabel>
            <Select value={form.accountCategory} label="فئة الحساب" onChange={(e) => update('accountCategory', e.target.value)}>
              <MenuItem value="المقاول">المقاول</MenuItem>
              <MenuItem value="المحطة">المحطة</MenuItem>
              <MenuItem value="العرب">العرب</MenuItem>
            </Select>
          </FormControl>
        </Grid>
        <Grid size={{ xs: 12, sm: 4 }}>
          <TextField fullWidth size="small" required type="date" label="تاريخ الصب" value={form.pourDate} onChange={(e) => update('pourDate', e.target.value)} InputLabelProps={{ shrink: true }} />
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
          <TextField fullWidth size="small" required label="العنصر الإنشائي" placeholder="مثال: أعمدة، سقف، قواعد" value={form.elementType} onChange={(e) => update('elementType', e.target.value)} />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <TextField fullWidth size="small" label="الإجهاد / الخلطة" placeholder="مثال: 350 كجم" value={form.mixGrade} onChange={(e) => update('mixGrade', e.target.value)} />
        </Grid>

        <Grid size={{ xs: 4 }}>
          <TextField fullWidth size="small" required type="number" inputProps={{ step: 'any' }} label="الكمية" value={form.quantity} onChange={(e) => update('quantity', e.target.value)} />
        </Grid>
        <Grid size={{ xs: 4 }}>
          <TextField fullWidth size="small" required label="الوحدة" value={form.unit} onChange={(e) => update('unit', e.target.value)} />
        </Grid>
        <Grid size={{ xs: 4 }}>
          <TextField fullWidth size="small" required type="number" inputProps={{ step: 'any' }} label="سعر الوحدة" value={form.unitPrice} onChange={(e) => update('unitPrice', e.target.value)} />
        </Grid>

        <Grid size={{ xs: 12, sm: 6 }}>
          <FormControl fullWidth size="small">
            <InputLabel>المورد / المحطة</InputLabel>
            <Select value={form.supplierId} label="المورد / المحطة" onChange={(e) => update('supplierId', e.target.value)}>
              <MenuItem value="">بدون مورد محدد</MenuItem>
              {suppliers.filter((s) => s.isActive).map((s) => (
                <MenuItem key={s.id} value={s.id}>{s.name}</MenuItem>
              ))}
            </Select>
          </FormControl>
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <TextField fullWidth size="small" label="رقم بون التوريد" value={form.deliveryNoteNumber} onChange={(e) => update('deliveryNoteNumber', e.target.value)} />
        </Grid>

        <Grid size={12}>
          <Box sx={{ p: 1.5, borderRadius: 2, border: '1px solid', borderColor: 'primary.light', bgcolor: 'rgba(30, 136, 229, 0.06)' }}>
            <Typography variant="caption" color="text.secondary" fontWeight={700}>الإجمالي المحسوب</Typography>
            <Typography variant="h3" color="primary.main" fontWeight={900}>{formatWorkMoney(total)}</Typography>
          </Box>
        </Grid>

        <Grid size={12}>
          <TextField fullWidth size="small" multiline minRows={2} label="ملاحظات" value={form.notes} onChange={(e) => update('notes', e.target.value)} />
        </Grid>

        <Grid size={12}>
          <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'stretch', sm: 'center' }} spacing={1.5}>
            <EmgAttachmentQualityControl preserveOriginal={draft.originalQuality} onChange={draft.changeQuality} attachment={draft.entries[0]?.result} disabled={saving} />
              <Button component="label" size="small" variant="outlined" startIcon={<IconPaperclip size={16} />} sx={{ borderRadius: 2 }}>
              {attachment ? `المرفق: ${attachment.name}` : 'إرفاق بون الصب أو الفاتورة (اختياري)'}
              <input hidden type="file" accept=".pdf,.jpg,.jpeg,.png,.webp,.xlsx,.xls,.doc,.docx" onChange={(e) => { if (e.target.files?.length) void draft.select(Array.from(e.target.files)); e.currentTarget.value = ''; }} />
            </Button>
            <Stack direction="row" spacing={1.25} justifyContent="flex-end">
              <Button onClick={() => setCreateOpen(false)} disabled={saving} color="inherit" sx={{ borderRadius: 2, fontWeight: 700 }}>إلغاء</Button>
              <Button type="submit" disabled={saving || draft.preparing} variant="contained" color="secondary" startIcon={saving ? <CircularProgress size={16} color="inherit" /> : <IconPlus size={18} />} sx={{ borderRadius: 2, fontWeight: 700, px: 3 }}>
                {saving ? 'جاري الحفظ...' : 'تسجيل الخرسانة'}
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
        activeSection="concrete"
        title="أعمال الخرسانات"
        addButtonLabel="تسجيل صب خرسانة جديد"
        canCreate={canCreate}
        onOpenCreate={() => {
          setMessage(null);
          openOperationEntry({ projectId: id, sectionKey: 'concrete', onCreated: () => load() });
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
        createModalTitle="تسجيل أعمال خرسانة جديدة"
        onCloseCreateModal={() => !saving && setCreateOpen(false)}
        createModalContent={createForm}
      >
        {downMD ? (
          <Stack spacing={1.25} sx={{ p: 1.5 }}>
            {paginated.length === 0 ? (
              <Typography color="text.secondary" sx={{ py: 4, textAlign: 'center', fontWeight: 600 }}>
                {search || statusFilter !== 'all' ? 'لا توجد سجلات خرسانة مطابقة.' : 'لا توجد أعمال خرسانة مسجلة حتى الآن.'}
              </Typography>
            ) : (
              paginated.map((record) => (
                <WorkSectionMobileCard
                  key={record.id}
                  dateLabel={new Date(record.pourDate).toLocaleDateString('ar-EG-u-nu-latn')}
                  description={record.description}
                  subtitle={[record.elementType, record.mixGrade].filter(Boolean).join(' · ') || undefined}
                  badgeLabel={record.concreteType}
                  counterparty={[record.supplierName, record.deliveryNoteNumber ? `بون: ${record.deliveryNoteNumber}` : ''].filter(Boolean).join(' · ') || undefined}
                  quantityText={record.valuationBasis === 'direct_amount' || record.quantity == null ? 'مقطوعية' : `${record.quantity} ${record.unit}`}
                  unitPriceText={record.valuationBasis === 'direct_amount' || record.unitPrice == null ? '—' : formatWorkMoney(record.unitPrice)}
                  totalAmountText={formatWorkMoney(record.totalAmount)}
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
                <TableCell sx={{ fontWeight: 800 }}>الوصف والعنصر</TableCell>
                <TableCell sx={{ fontWeight: 800 }}>النوع / الخلطة</TableCell>
                <TableCell sx={{ fontWeight: 800 }}>المورد / البون</TableCell>
                <TableCell align="right" sx={{ fontWeight: 800 }}>الكمية × السعر</TableCell>
                <TableCell align="right" sx={{ fontWeight: 800 }}>الإجمالي</TableCell>
                <TableCell align="center" sx={{ fontWeight: 800 }}>الحالة</TableCell>
                <TableCell align="center" sx={{ fontWeight: 800 }}>الإجراءات</TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {paginated.length === 0 ? (
                <TableRow>
                  <TableCell colSpan={8} align="center" sx={{ py: 5 }}>
                    <Typography color="text.secondary" fontWeight={600}>
                      {search || statusFilter !== 'all' ? 'لا توجد سجلات خرسانة مطابقة.' : 'لا توجد أعمال خرسانة مسجلة حتى الآن.'}
                    </Typography>
                  </TableCell>
                </TableRow>
              ) : (
                paginated.map((record) => (
                  <TableRow key={record.id} hover>
                    <TableCell sx={{ whiteSpace: 'nowrap' }}>{new Date(record.pourDate).toLocaleDateString('ar-EG-u-nu-latn')}</TableCell>
                    <TableCell sx={{ maxWidth: 280 }}>
                      <Typography variant="body2" fontWeight={700}>{record.description}</Typography>
                      <Typography variant="caption" color="text.secondary">{record.elementType || '—'}</Typography>
                    </TableCell>
                    <TableCell>
                      <Chip size="small" variant="outlined" label={record.concreteType} sx={{ fontWeight: 600 }} />
                      {record.mixGrade && <Typography variant="caption" color="text.secondary" display="block">{record.mixGrade}</Typography>}
                    </TableCell>
                    <TableCell>
                      <Typography variant="body2">{record.supplierName || '—'}</Typography>
                      {record.deliveryNoteNumber && <Typography variant="caption" color="text.secondary">بون: {record.deliveryNoteNumber}</Typography>}
                    </TableCell>
                    <TableCell align="right" sx={{ whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}>
                      {record.valuationBasis === 'direct_amount' || record.quantity == null ? (
                        <Chip size="small" variant="outlined" label="مقطوعية" sx={{ fontWeight: 700 }} />
                      ) : (
                        <>
                          <Typography variant="body2" fontWeight={600}>{record.quantity} {record.unit}</Typography>
                          <Typography variant="caption" color="text.secondary">{record.unitPrice != null ? formatWorkMoney(record.unitPrice) : '—'}</Typography>
                        </>
                      )}
                    </TableCell>
                    <TableCell align="right" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
                      {formatWorkMoney(record.totalAmount)}
                    </TableCell>
                    <TableCell align="center"><WorkStatusChip status={record.status} /></TableCell>
                    <TableCell align="center" sx={{ whiteSpace: 'nowrap' }}>
                      <Stack direction="row" spacing={0.5} justifyContent="center" flexWrap="wrap" useFlexGap>
                        <OperationFinancialActions
                          projectId={record.projectId}
                          entityType="concrete"
                          entityId={record.id}
                          description={record.description || record.concreteType || `خرسانة #${record.id}`}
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
          مرفقات سجل الخرسانة
          <IconButton aria-label="إغلاق" onClick={() => setAttachmentTarget(null)} size="small"><IconX size={18} /></IconButton>
        </DialogTitle>
        <DialogContent dividers>
          {attachmentTarget !== null && <AttachmentGallery entityType="concrete" entityId={attachmentTarget} />}
        </DialogContent>
      </Dialog>
      <ConfirmDialog
        open={Boolean(pendingDelete)}
        title="إلغاء الحركة بالكامل"
        message="سيتم إلغاء الحركة وعكس جميع آثارها المحاسبية والارتباطات الخاصة بها تلقائياً."
        confirmLabel="إلغاء الحركة بالكامل"
        requireReason
        impactTarget={pendingDelete ? { entityType: 'concrete', entityId: pendingDelete.id } : null}
        onCancel={() => setPendingDelete(null)}
        onConfirm={(reason, stateVersion) => void confirmDeleteRecord(reason, stateVersion)}
      />
    </>
  );
}
