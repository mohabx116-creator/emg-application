import { FormEvent, useEffect, useMemo, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Stack,
  TextField
} from '@mui/material';
import { IconPlus } from '@tabler/icons-react';
import { createEmgSupplier, EmgSupplier, getEmgSuppliers } from 'api/emg';
import useAuth from 'hooks/useAuth';
import PartiesAccountTable from '../PartyAccounts/PartiesAccountTable';

type SupplierForm = { name: string; supplierType: string; phone: string; taxNumber: string; notes: string };
const emptyForm: SupplierForm = { name: '', supplierType: '', phone: '', taxNumber: '', notes: '' };

export default function EmgSuppliers() {
  const { user } = useAuth();
  const canCreate = user?.permissions?.includes('suppliers.create');
  const [suppliers, setSuppliers] = useState<EmgSupplier[]>([]);
  const [form, setForm] = useState<SupplierForm>(emptyForm);
  const [open, setOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [refreshTrigger, setRefreshTrigger] = useState(0);
  const [message, setMessage] = useState<{ severity: 'success' | 'error'; text: string } | null>(null);

  useEffect(() => {
    if (!open) return;
    getEmgSuppliers()
      .then(setSuppliers)
      .catch(() => undefined);
  }, [open]);

  const potentialDuplicates = useMemo(() => {
    const normalize = (value: string) =>
      value
        .trim()
        .toLowerCase()
        .replace(/[أإآ]/g, 'ا')
        .replace(/ة/g, 'ه')
        .replace(/[ـ:()\-_\/]/g, ' ')
        .replace(/\s+/g, ' ');
    const name = normalize(form.name);
    const phone = form.phone.replace(/\D/g, '');
    const taxNumber = normalize(form.taxNumber);
    if (!name && !phone && !taxNumber) return [];
    return suppliers
      .filter((supplier) => {
        const supplierName = normalize(supplier.name);
        const supplierPhone = supplier.phone.replace(/\D/g, '');
        const supplierTax = normalize(supplier.taxNumber);
        const nameMatch = name.length >= 3 && (supplierName.includes(name) || name.includes(supplierName));
        const phoneMatch = phone.length >= 7 && supplierPhone === phone;
        const taxMatch = taxNumber.length >= 3 && supplierTax === taxNumber;
        return nameMatch || phoneMatch || taxMatch;
      })
      .slice(0, 5);
  }, [form.name, form.phone, form.taxNumber, suppliers]);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (saving) return;
    setSaving(true);
    setMessage(null);
    try {
      await createEmgSupplier(form);
      setForm(emptyForm);
      setOpen(false);
      setMessage({ severity: 'success', text: 'تم إضافة المورد بنجاح.' });
      setRefreshTrigger((v) => v + 1);
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر إضافة المورد.' });
    } finally {
      setSaving(false);
    }
  };

  return (
    <Box>
      {message && (
        <Alert severity={message.severity} onClose={() => setMessage(null)} sx={{ mb: 2, borderRadius: 2 }}>
          {message.text}
        </Alert>
      )}

      <PartiesAccountTable
        kind="supplier"
        title="حسابات الموردين"
        subtitle="استعراض حسابات الموردين والمستحقات وإجمالي التسويات والأرصدة المقيدة والدائنة حسب العملة"
        refreshTrigger={refreshTrigger}
        headerActions={
          canCreate ? (
            <Button
              variant="contained"
              startIcon={<IconPlus size={17} />}
              onClick={() => {
                setMessage(null);
                setOpen(true);
              }}
              sx={{ borderRadius: 2, fontWeight: 700 }}
            >
              إضافة مورد
            </Button>
          ) : undefined
        }
      />

      <Dialog open={open} onClose={() => !saving && setOpen(false)} fullWidth maxWidth="sm">
        <DialogTitle>إضافة مورد جديد</DialogTitle>
        <DialogContent dividers>
          <Box component="form" id="add-supplier-form" onSubmit={submit}>
            {message?.severity === 'error' && (
              <Alert severity="error" sx={{ mb: 1.5 }}>
                {message.text}
              </Alert>
            )}
            <Stack spacing={2} sx={{ pt: 0.5 }}>
              <TextField
                required
                size="small"
                label="اسم المورد"
                value={form.name}
                onChange={(event) => setForm({ ...form, name: event.target.value })}
              />
              {potentialDuplicates.length > 0 && (
                <Alert severity="warning">
                  يوجد موردون محتملون بنفس البيانات. راجع القائمة قبل إنشاء سجل جديد:{' '}
                  {potentialDuplicates.map((supplier) => supplier.name).join('، ')}
                </Alert>
              )}
              <TextField
                size="small"
                label="نوع المورد"
                placeholder="خامات، معدات، عمالة..."
                value={form.supplierType}
                onChange={(event) => setForm({ ...form, supplierType: event.target.value })}
              />
              <TextField
                size="small"
                label="رقم الهاتف"
                value={form.phone}
                onChange={(event) => setForm({ ...form, phone: event.target.value })}
              />
              <TextField
                size="small"
                label="الرقم الضريبي"
                value={form.taxNumber}
                onChange={(event) => setForm({ ...form, taxNumber: event.target.value })}
              />
              <TextField
                size="small"
                label="ملاحظات"
                multiline
                minRows={2}
                value={form.notes}
                onChange={(event) => setForm({ ...form, notes: event.target.value })}
              />
            </Stack>
          </Box>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => !saving && setOpen(false)}>إلغاء</Button>
          <Button type="submit" form="add-supplier-form" variant="contained" disabled={saving}>
            {saving ? 'جاري الحفظ...' : 'حفظ المورد'}
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}
