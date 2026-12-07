import { FormEvent, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  FormControl,
  FormControlLabel,
  Grid,
  InputLabel,
  MenuItem,
  Radio,
  RadioGroup,
  Select,
  Skeleton,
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
import {
  IconArrowBackUp,
  IconBan,
  IconCash,
  IconCheck,
  IconPackage,
  IconPlus,
  IconRefresh,
  IconTruckDelivery,
  IconX
} from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import {
  approveEmgSupplierReservationDelivery,
  cancelEmgSupplierReservation,
  createEmgSupplierReservation,
  deliverEmgSupplierReservation,
  getEmgSupplierReservations,
  getReceivingCustodians,
  refundEmgSupplierReservation,
  rejectEmgSupplierReservationDelivery,
  reverseEmgSupplierReservationDelivery,
  uploadEmgAttachment,
  type EmgSupplierMaterialDelivery,
  type EmgSupplierMaterialReservation
} from 'api/emg';
import { invalidateEmgFinancialCaches } from 'hooks/useEmgData';
import useAuth from 'hooks/useAuth';
import { hasPermission } from '../roleAccess';
import PayingCustodian from '../PayingCustodian';
import { getLocalIsoDate } from 'utils/emgFormatting';
import { formatPartyMoney, formatPartyQty, getPartyErrorMessage } from './partyAccountFormat';

type Props = {
  supplierId: number;
  projectId: number;
  supplierName?: string;
  projectName?: string;
  embedded?: boolean;
  onChanged?: () => void;
};

type RefundRecipientKind = 'office' | 'engineer' | 'direct-owner';

const round2 = (value: number) => Math.round(value * 100) / 100;
const toUtcIsoDate = (dateStr: string) => (dateStr ? `${dateStr.slice(0, 10)}T00:00:00Z` : null);

function getDeliveryStatusMeta(status: string): {
  label: string;
  color: 'warning' | 'success' | 'error' | 'default';
} {
  if (status === 'للمراجعة') return { label: 'للمراجعة', color: 'warning' };
  if (status === 'مرحّل') return { label: 'مرحّل', color: 'success' };
  if (status === 'مرفوض') return { label: 'مرفوض', color: 'error' };
  if (status === 'ملغى') return { label: 'ملغى', color: 'default' };
  return { label: status || '—', color: 'default' };
}

export default function SupplierMaterialReservationsPanel({
  supplierId,
  projectId,
  supplierName,
  projectName,
  embedded = false,
  onChanged
}: Props) {
  const { user } = useAuth();
  const theme = useTheme();
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));

  const canFund = hasPermission(user, 'suppliers.payments-create');
  const canDeliver = hasPermission(user, 'suppliers.supplies-create');
  const canApproveDelivery = hasPermission(user, 'suppliers.supplies-approve-financial');
  const canCancelOrRefund = hasPermission(user, 'transactions.cancel');

  const submitLock = useRef(false);
  const requestSeq = useRef(0);
  const [reservations, setReservations] = useState<EmgSupplierMaterialReservation[]>([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');
  const [feedback, setFeedback] = useState<{ severity: 'success' | 'warning' | 'error'; text: string } | null>(null);

  // Create reservation modal state
  const [createOpen, setCreateOpen] = useState(false);
  const [mode, setMode] = useState<'monetary' | 'fixed-quantity'>('monetary');
  const [reservationNumber, setReservationNumber] = useState('');
  const [materialName, setMaterialName] = useState('');
  const [unit, setUnit] = useState('طن');
  const [fundedAmount, setFundedAmount] = useState('');
  const [reservedQuantity, setReservedQuantity] = useState('');
  const [fixedUnitPrice, setFixedUnitPrice] = useState('');
  const [businessDate, setBusinessDate] = useState(getLocalIsoDate());
  const [agreementReference, setAgreementReference] = useState('');
  const [notes, setNotes] = useState('');
  const [paymentSource, setPaymentSource] = useState<'مكتب' | 'مالك مباشر' | 'مهندس'>('مكتب');
  const [payingCustodianId, setPayingCustodianId] = useState<number | null>(null);
  const [attachmentFile, setAttachmentFile] = useState<File | null>(null);

  // Deliver modal state
  const [deliverTarget, setDeliverTarget] = useState<EmgSupplierMaterialReservation | null>(null);
  const [deliverQty, setDeliverQty] = useState('');
  const [deliverUnitPrice, setDeliverUnitPrice] = useState('');
  const [deliverDate, setDeliverDate] = useState(getLocalIsoDate());
  const [deliverReference, setDeliverReference] = useState('');
  const [deliverNotes, setDeliverNotes] = useState('');

  // Approve delivery modal state
  const [approveTarget, setApproveTarget] = useState<{
    reservation: EmgSupplierMaterialReservation;
    delivery: EmgSupplierMaterialDelivery;
  } | null>(null);
  const [approveNotes, setApproveNotes] = useState('');

  // Reject delivery modal state
  const [rejectTarget, setRejectTarget] = useState<{
    reservation: EmgSupplierMaterialReservation;
    delivery: EmgSupplierMaterialDelivery;
  } | null>(null);
  const [rejectNotes, setRejectNotes] = useState('');

  // Refund modal state
  const [refundTarget, setRefundTarget] = useState<EmgSupplierMaterialReservation | null>(null);
  const [refundAmount, setRefundAmount] = useState('');
  const [refundReason, setRefundReason] = useState('');
  const [refundReference, setRefundReference] = useState('');
  const [refundDate, setRefundDate] = useState(getLocalIsoDate());
  const [refundRecipient, setRefundRecipient] = useState<RefundRecipientKind>('office');
  const [receivingCustodians, setReceivingCustodians] = useState<Array<{ id: number; displayName: string }>>([]);
  const [receivingCustodianId, setReceivingCustodianId] = useState<number | ''>('');

  // Cancel reservation modal state
  const [cancelTarget, setCancelTarget] = useState<EmgSupplierMaterialReservation | null>(null);
  const [cancelReason, setCancelReason] = useState('');

  // Reverse delivery modal state
  const [reverseTarget, setReverseTarget] = useState<{
    reservation: EmgSupplierMaterialReservation;
    delivery: EmgSupplierMaterialDelivery;
  } | null>(null);
  const [reverseReason, setReverseReason] = useState('');

  // Immediately clear stale data & close all dialogs when supplierId or projectId changes
  useEffect(() => {
    requestSeq.current += 1;
    setReservations([]);
    setError('');
    setFeedback(null);
    setCreateOpen(false);
    setDeliverTarget(null);
    setApproveTarget(null);
    setApproveNotes('');
    setRejectTarget(null);
    setRejectNotes('');
    setRefundTarget(null);
    setCancelTarget(null);
    setReverseTarget(null);
  }, [supplierId, projectId]);

  const load = useCallback(async () => {
    const seq = ++requestSeq.current;
    setLoading(true);
    setError('');
    try {
      const scoped = await getEmgSupplierReservations(supplierId, projectId);
      if (seq !== requestSeq.current) return;
      setReservations(scoped.filter((r) => r.projectId === projectId));
    } catch (err) {
      if (seq !== requestSeq.current) return;
      setReservations([]);
      setError(getPartyErrorMessage(err, 'تعذر تحميل حجوزات الخامات والدفعات المقدمة لهذا المشروع.'));
    } finally {
      if (seq === requestSeq.current) setLoading(false);
    }
  }, [supplierId, projectId]);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    if (!refundTarget || refundRecipient !== 'engineer') return;
    let active = true;
    void getReceivingCustodians(projectId)
      .then((list) => {
        if (active) setReceivingCustodians(list);
      })
      .catch(() => {
        if (active) setReceivingCustodians([]);
      });
    return () => {
      active = false;
    };
  }, [refundTarget, refundRecipient, projectId]);

  const computedFixedTotal = useMemo(() => {
    const qty = Number(reservedQuantity);
    const price = Number(fixedUnitPrice);
    if (!Number.isFinite(qty) || !Number.isFinite(price) || qty <= 0 || price <= 0) return 0;
    return round2(qty * price);
  }, [reservedQuantity, fixedUnitPrice]);

  const computedDeliveryAmount = useMemo(() => {
    const qty = Number(deliverQty);
    const price = deliverTarget?.mode === 'fixed-quantity' ? Number(deliverTarget.fixedUnitPrice ?? 0) : Number(deliverUnitPrice);
    if (!Number.isFinite(qty) || !Number.isFinite(price) || qty <= 0 || price <= 0) return 0;
    return round2(qty * price);
  }, [deliverQty, deliverUnitPrice, deliverTarget]);

  const projectSummary = useMemo(() => {
    const active = reservations.filter((r) => r.status === 'فعّال');
    const totalFunded = reservations.reduce((sum, r) => sum + r.originalFundedAmount, 0);
    // Only approved/posted ('مرحّل') deliveries count toward approved consumed totals
    const totalApprovedConsumed = reservations.reduce(
      (sum, r) => sum + r.deliveries.filter((d) => d.status === 'مرحّل').reduce((s, d) => s + d.amount, 0),
      0
    );
    const totalRemainingPosted = active.reduce((sum, r) => sum + r.remainingFundedAmount, 0);
    const totalPendingAllocated = active.reduce((sum, r) => sum + (r.pendingAllocatedAmount || 0), 0);
    const totalAvailableFunded = active.reduce((sum, r) => sum + (r.availableFundedAmount ?? r.remainingFundedAmount), 0);

    // Group available fixed-quantity balances strictly by compatible (materialName, unit) — never sum incompatible units
    const qtyMap = new Map<string, { materialName: string; unit: string; availableQty: number; pendingQty: number }>();
    for (const r of active) {
      if (r.mode !== 'fixed-quantity' || r.reservedQuantity == null) continue;
      const avail = Math.max(0, r.availableQuantity ?? Math.max(0, r.reservedQuantity - r.receivedQuantity - (r.pendingAllocatedQuantity || 0)));
      const pend = Math.max(0, r.pendingAllocatedQuantity || 0);
      if (avail <= 0 && pend <= 0) continue;
      const mat = (r.materialName || '').trim();
      const u = (r.unit || '').trim();
      const key = `${mat.toLowerCase()}||${u.toLowerCase()}`;
      const existing = qtyMap.get(key);
      if (existing) {
        existing.availableQty += avail;
        existing.pendingQty += pend;
      } else {
        qtyMap.set(key, { materialName: mat, unit: u, availableQty: avail, pendingQty: pend });
      }
    }
    return {
      totalFunded,
      totalApprovedConsumed,
      totalRemainingPosted,
      totalPendingAllocated,
      totalAvailableFunded,
      remainingByMaterialUnit: Array.from(qtyMap.entries())
    };
  }, [reservations]);

  const notifyRefresh = async () => {
    void invalidateEmgFinancialCaches().catch(() => undefined);
    await load();
    onChanged?.();
  };

  const resetCreateForm = () => {
    setMode('monetary');
    setReservationNumber('');
    setMaterialName('');
    setUnit('طن');
    setFundedAmount('');
    setReservedQuantity('');
    setFixedUnitPrice('');
    setBusinessDate(getLocalIsoDate());
    setAgreementReference('');
    setNotes('');
    setPaymentSource('مكتب');
    setPayingCustodianId(null);
    setAttachmentFile(null);
  };

  const handleCreateSubmit = async (event: FormEvent) => {
    event.preventDefault();
    if (submitLock.current || saving) return;

    const effectiveAmount = mode === 'fixed-quantity' ? computedFixedTotal : round2(Number(fundedAmount));
    if (!reservationNumber.trim() || !materialName.trim() || !unit.trim() || effectiveAmount <= 0) {
      setFeedback({ severity: 'error', text: 'يرجى استكمال رقم الحجز واسم الخامة والوحدة والمبلغ الصحيح.' });
      return;
    }
    if (mode === 'fixed-quantity' && (Number(reservedQuantity) <= 0 || Number(fixedUnitPrice) <= 0)) {
      setFeedback({ severity: 'error', text: 'الحجز بكمية وسعر ثابت يتطلب كمية موجبة وسعر وحدة ثابت.' });
      return;
    }
    if (paymentSource === 'مهندس' && !payingCustodianId) {
      setFeedback({ severity: 'error', text: 'يرجى اختيار أمين العهدة الدافع.' });
      return;
    }

    submitLock.current = true;
    setSaving(true);
    setFeedback(null);
    try {
      const created = await createEmgSupplierReservation(supplierId, {
        projectId,
        currency: 'EGP',
        mode,
        reservationNumber: reservationNumber.trim(),
        materialName: materialName.trim(),
        unit: unit.trim(),
        fundedAmount: effectiveAmount,
        reservedQuantity: mode === 'fixed-quantity' ? Number(reservedQuantity) : null,
        fixedUnitPrice: mode === 'fixed-quantity' ? Number(fixedUnitPrice) : null,
        businessDate: toUtcIsoDate(businessDate),
        agreementReference: agreementReference.trim() || null,
        notes: notes.trim() || null,
        paymentSource,
        custody: paymentSource === 'مهندس' ? { payingCustodianId, financedAmount: 0 } : null
      });

      let text = `تم تسجيل الحجز رقم ${created.reservationNumber} بنجاح وتقييد الرصيد للمشروع.`;
      let severity: 'success' | 'warning' = 'success';
      if (attachmentFile) {
        try {
          await uploadEmgAttachment('supplier-material-reservation', created.id, attachmentFile);
          text = `تم تسجيل الحجز رقم ${created.reservationNumber} ورفع المرفق بنجاح.`;
        } catch {
          severity = 'warning';
          text = `تم تسجيل الحجز رقم ${created.reservationNumber}، لكن تعذر رفع المرفق.`;
        }
      }

      setCreateOpen(false);
      resetCreateForm();
      setFeedback({ severity, text });
      await notifyRefresh();
    } catch (err) {
      setFeedback({ severity: 'error', text: getPartyErrorMessage(err, 'تعذر إنشاء حجز الخامة.') });
    } finally {
      submitLock.current = false;
      setSaving(false);
    }
  };

  const openDeliverDialog = (res: EmgSupplierMaterialReservation) => {
    setDeliverTarget(res);
    setDeliverQty('');
    setDeliverUnitPrice(res.mode === 'fixed-quantity' && res.fixedUnitPrice != null ? String(res.fixedUnitPrice) : '');
    setDeliverDate(getLocalIsoDate());
    setDeliverReference('');
    setDeliverNotes('');
  };

  const handleDeliverSubmit = async (event: FormEvent) => {
    event.preventDefault();
    if (!deliverTarget || submitLock.current || saving) return;

    const qty = Number(deliverQty);
    const unitPrice =
      deliverTarget.mode === 'fixed-quantity' && deliverTarget.fixedUnitPrice != null
        ? deliverTarget.fixedUnitPrice
        : Number(deliverUnitPrice);
    const amount = round2(qty * unitPrice);
    const maxAvailAmount = deliverTarget.availableFundedAmount ?? deliverTarget.remainingFundedAmount;
    const maxAvailQty =
      deliverTarget.mode === 'fixed-quantity'
        ? (deliverTarget.availableQuantity ?? Math.max(0, (deliverTarget.reservedQuantity ?? 0) - deliverTarget.receivedQuantity - (deliverTarget.pendingAllocatedQuantity || 0)))
        : null;

    if (!Number.isFinite(qty) || qty <= 0 || !Number.isFinite(unitPrice) || unitPrice <= 0 || amount <= 0) {
      setFeedback({ severity: 'error', text: 'يرجى إدخال كمية وسعر صحيحين للاستلام.' });
      return;
    }
    if (amount > maxAvailAmount) {
      setFeedback({
        severity: 'error',
        text: `قيمة الاستلام تتجاوز الرصيد المتاح حاليًا (${formatPartyMoney(maxAvailAmount, deliverTarget.currency)}) بعد خصم الاستلامات قيد المراجعة.`
      });
      return;
    }
    if (maxAvailQty !== null && qty > maxAvailQty) {
      setFeedback({
        severity: 'error',
        text: `الكمية المطلوبة تتجاوز الكمية المتاحة حاليًا (${formatPartyQty(maxAvailQty, deliverTarget.unit)}) بعد خصم الكميات قيد المراجعة.`
      });
      return;
    }

    submitLock.current = true;
    setSaving(true);
    setFeedback(null);
    try {
      await deliverEmgSupplierReservation(supplierId, deliverTarget.id, {
        quantity: qty,
        unitPrice,
        amount,
        deliveryDate: toUtcIsoDate(deliverDate),
        reference: deliverReference.trim() || null,
        notes: deliverNotes.trim() || null
      });
      setDeliverTarget(null);
      setFeedback({
        severity: 'success',
        text: 'تم تسجيل استلام الخامة وإرساله للمراجعة. لم تُسجل تكلفة أو تسوية مالية بعد.'
      });
      await notifyRefresh();
    } catch (err) {
      setFeedback({ severity: 'error', text: getPartyErrorMessage(err, 'تعذر تسجيل استلام الحجز.') });
    } finally {
      submitLock.current = false;
      setSaving(false);
    }
  };

  const handleApproveDelivery = async (event: FormEvent) => {
    event.preventDefault();
    if (!approveTarget || submitLock.current || saving) return;

    submitLock.current = true;
    setSaving(true);
    setFeedback(null);
    try {
      await approveEmgSupplierReservationDelivery(
        supplierId,
        approveTarget.reservation.id,
        approveTarget.delivery.id,
        approveNotes.trim()
      );
      setApproveTarget(null);
      setApproveNotes('');
      setFeedback({
        severity: 'success',
        text: 'تم اعتماد الاستلام وترحيل التوريدة وخصمها من الرصيد المقيد للحجز دون إنشاء دفعة نقدية جديدة.'
      });
      await notifyRefresh();
    } catch (err) {
      setApproveTarget(null);
      setFeedback({ severity: 'error', text: getPartyErrorMessage(err, 'تعذر اعتماد الاستلام.') });
    } finally {
      submitLock.current = false;
      setSaving(false);
    }
  };

  const handleRejectDelivery = async (event: FormEvent) => {
    event.preventDefault();
    if (!rejectTarget || !rejectNotes.trim() || submitLock.current || saving) return;

    submitLock.current = true;
    setSaving(true);
    setFeedback(null);
    try {
      await rejectEmgSupplierReservationDelivery(
        supplierId,
        rejectTarget.reservation.id,
        rejectTarget.delivery.id,
        rejectNotes.trim()
      );
      setRejectTarget(null);
      setRejectNotes('');
      setFeedback({
        severity: 'success',
        text: 'تم رفض الاستلام وتحرير الرصيد والكمية المحجوزة للمراجعة مع الاحتفاظ بالسجل في التاريخ.'
      });
      await notifyRefresh();
    } catch (err) {
      setRejectTarget(null);
      setFeedback({ severity: 'error', text: getPartyErrorMessage(err, 'تعذر رفض الاستلام.') });
    } finally {
      submitLock.current = false;
      setSaving(false);
    }
  };

  const openRefundDialog = (res: EmgSupplierMaterialReservation) => {
    const avail = res.availableFundedAmount ?? res.remainingFundedAmount;
    setRefundTarget(res);
    setRefundAmount(String(avail));
    setRefundReason('');
    setRefundReference('');
    setRefundDate(getLocalIsoDate());
    setRefundRecipient('office');
    setReceivingCustodianId('');
  };

  const handleRefundSubmit = async (event: FormEvent) => {
    event.preventDefault();
    if (!refundTarget || submitLock.current || saving) return;

    const maxRefundable = refundTarget.availableFundedAmount ?? refundTarget.remainingFundedAmount;
    const amount = round2(Number(refundAmount));
    if (!Number.isFinite(amount) || amount <= 0 || amount > maxRefundable) {
      setFeedback({
        severity: 'error',
        text: `قيمة الاسترداد يجب أن تكون أكبر من صفر ولا تتجاوز الرصيد المتاح للاسترداد (${formatPartyMoney(maxRefundable, refundTarget.currency)}).`
      });
      return;
    }
    if (!refundReason.trim()) {
      setFeedback({ severity: 'error', text: 'سبب الاسترداد مطلوب.' });
      return;
    }
    if (refundRecipient === 'engineer' && !receivingCustodianId) {
      setFeedback({ severity: 'error', text: 'يرجى اختيار أمين العهدة المستلم.' });
      return;
    }

    submitLock.current = true;
    setSaving(true);
    setFeedback(null);
    try {
      await refundEmgSupplierReservation(supplierId, refundTarget.id, {
        amount,
        reason: refundReason.trim(),
        resolutionDate: toUtcIsoDate(refundDate),
        reference: refundReference.trim() || null,
        receivingCustodianId: refundRecipient === 'engineer' ? Number(receivingCustodianId) : null,
        directOwnerRecipient: refundRecipient === 'direct-owner'
      });
      setRefundTarget(null);
      setFeedback({ severity: 'success', text: 'تم تسجيل استرداد الرصيد غير المستخدم وتحديث حساب المورد والعهدة.' });
      await notifyRefresh();
    } catch (err) {
      setFeedback({ severity: 'error', text: getPartyErrorMessage(err, 'تعذر تسجيل استرداد الرصيد غير المستخدم.') });
    } finally {
      submitLock.current = false;
      setSaving(false);
    }
  };

  const handleCancelReservation = async (event: FormEvent) => {
    event.preventDefault();
    if (!cancelTarget || !cancelReason.trim() || submitLock.current || saving) return;

    submitLock.current = true;
    setSaving(true);
    setFeedback(null);
    try {
      await cancelEmgSupplierReservation(supplierId, cancelTarget.id, cancelReason.trim());
      setCancelTarget(null);
      setCancelReason('');
      setFeedback({ severity: 'success', text: 'تم إلغاء وإغلاق الحجز بنجاح.' });
      await notifyRefresh();
    } catch (err) {
      setFeedback({ severity: 'error', text: getPartyErrorMessage(err, 'تعذر إلغاء الحجز.') });
    } finally {
      submitLock.current = false;
      setSaving(false);
    }
  };

  const handleReverseDelivery = async (event: FormEvent) => {
    event.preventDefault();
    if (!reverseTarget || !reverseReason.trim() || submitLock.current || saving) return;

    submitLock.current = true;
    setSaving(true);
    setFeedback(null);
    try {
      await reverseEmgSupplierReservationDelivery(
        supplierId,
        reverseTarget.reservation.id,
        reverseTarget.delivery.id,
        reverseReason.trim()
      );
      setReverseTarget(null);
      setReverseReason('');
      setFeedback({ severity: 'success', text: 'تم عكس الاستلام وإعادة الرصيد والكمية إلى الحجز.' });
      await notifyRefresh();
    } catch (err) {
      setFeedback({ severity: 'error', text: getPartyErrorMessage(err, 'تعذر عكس الاستلام.') });
    } finally {
      submitLock.current = false;
      setSaving(false);
    }
  };

  const content = (
    <Box>
      <Stack
        direction={{ xs: 'column', sm: 'row' }}
        justifyContent="space-between"
        alignItems={{ xs: 'stretch', sm: 'center' }}
        spacing={1.5}
        sx={{ mb: 2 }}
      >
        <Box>
          <Stack direction="row" spacing={1} alignItems="center">
            <IconPackage size={22} />
            <Typography variant="h3" sx={{ fontWeight: 850 }}>
              الحجوزات والدفعات المقدمة
            </Typography>
          </Stack>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 0.25 }}>
            تسجيل استلام الخامة ينشئ إيصالًا «للمراجعة» ولا يخصم الرصيد المرحّل ولا يسجل تكلفة إلا بعد الاعتماد المالي — دون
            إنشاء دفعة نقدية ثانية.
          </Typography>
        </Box>
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          <Button
            variant="outlined"
            size="small"
            startIcon={<IconRefresh size={16} />}
            onClick={() => void load()}
            disabled={loading}
            sx={{ borderRadius: 2, fontWeight: 700 }}
          >
            تحديث
          </Button>
          {canFund && (
            <Button
              variant="contained"
              size="small"
              startIcon={<IconPlus size={16} />}
              onClick={() => {
                resetCreateForm();
                setCreateOpen(true);
              }}
              sx={{ borderRadius: 2, fontWeight: 700 }}
            >
              حجز / دفعة مقدمة جديدة
            </Button>
          )}
        </Stack>
      </Stack>

      {error && (
        <Alert severity="error" onClose={() => setError('')} sx={{ mb: 2, borderRadius: 2 }}>
          {error}
        </Alert>
      )}
      {feedback && (
        <Alert severity={feedback.severity} onClose={() => setFeedback(null)} sx={{ mb: 2, borderRadius: 2 }}>
          {feedback.text}
        </Alert>
      )}

      {/* Project-scoped restricted reservation KPI strip */}
      <Grid container spacing={1.5} sx={{ mb: 2 }}>
        <Grid size={{ xs: 6, md: 2.4 }}>
          <Box sx={{ p: 1.5, borderRadius: 2, bgcolor: 'action.hover', height: '100%' }}>
            <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700, display: 'block' }}>
              إجمالي تمويل الحجوزات
            </Typography>
            <Typography variant="h5" sx={{ fontWeight: 900, fontVariantNumeric: 'tabular-nums' }}>
              {formatPartyMoney(projectSummary.totalFunded, 'EGP')}
            </Typography>
          </Box>
        </Grid>
        <Grid size={{ xs: 6, md: 2.4 }}>
          <Box sx={{ p: 1.5, borderRadius: 2, bgcolor: 'action.hover', height: '100%' }}>
            <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700, display: 'block' }}>
              المستهلك المعتمد (مرحّل)
            </Typography>
            <Typography variant="h5" color="success.main" sx={{ fontWeight: 900, fontVariantNumeric: 'tabular-nums' }}>
              {formatPartyMoney(projectSummary.totalApprovedConsumed, 'EGP')}
            </Typography>
          </Box>
        </Grid>
        <Grid size={{ xs: 6, md: 2.4 }}>
          <Box sx={{ p: 1.5, borderRadius: 2, bgcolor: 'action.hover', height: '100%' }}>
            <Typography variant="caption" color="warning.main" sx={{ fontWeight: 800, display: 'block' }}>
              محجوز للمراجعة (معلق)
            </Typography>
            <Typography variant="h5" color="warning.main" sx={{ fontWeight: 900, fontVariantNumeric: 'tabular-nums' }}>
              {formatPartyMoney(projectSummary.totalPendingAllocated, 'EGP')}
            </Typography>
          </Box>
        </Grid>
        <Grid size={{ xs: 6, md: 2.4 }}>
          <Box sx={{ p: 1.5, borderRadius: 2, bgcolor: 'warning.lighter', border: '1px solid', borderColor: 'warning.main', height: '100%' }}>
            <Typography variant="caption" color="warning.dark" sx={{ fontWeight: 800, display: 'block' }}>
              الرصيد المقيد المتاح
            </Typography>
            <Typography variant="h5" color="warning.dark" sx={{ fontWeight: 900, fontVariantNumeric: 'tabular-nums' }}>
              {formatPartyMoney(projectSummary.totalAvailableFunded, 'EGP')}
            </Typography>
            <Typography variant="caption" color="warning.dark" sx={{ display: 'block', fontVariantNumeric: 'tabular-nums' }}>
              مرحّل متبقي: {formatPartyMoney(projectSummary.totalRemainingPosted, 'EGP')}
            </Typography>
          </Box>
        </Grid>
        <Grid size={{ xs: 12, md: 2.4 }}>
          <Box sx={{ p: 1.5, borderRadius: 2, bgcolor: 'action.hover', height: '100%' }}>
            <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700, display: 'block', mb: 0.5 }}>
              الكميات المتبقية (حسب الخامة والوحدة)
            </Typography>
            {projectSummary.remainingByMaterialUnit.length === 0 ? (
              <Typography variant="body2" color="text.secondary" sx={{ fontWeight: 700 }}>
                —
              </Typography>
            ) : (
              <Stack spacing={0.25}>
                {projectSummary.remainingByMaterialUnit.map(([key, grp]) => (
                  <Typography key={key} variant="body2" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}>
                    {grp.materialName}: {formatPartyQty(grp.availableQty, grp.unit)}
                    {grp.pendingQty > 0 ? ` (معلق ${formatPartyQty(grp.pendingQty, grp.unit)})` : ''}
                  </Typography>
                ))}
              </Stack>
            )}
          </Box>
        </Grid>
      </Grid>

      {loading ? (
        <Stack spacing={1.25}>
          {[0, 1].map((i) => (
            <Skeleton key={i} variant="rounded" height={110} />
          ))}
        </Stack>
      ) : reservations.length === 0 ? (
        <Box sx={{ py: 3, textAlign: 'center', border: '1px dashed', borderColor: 'divider', borderRadius: 2 }}>
          <Typography color="text.secondary">
            لا توجد حجوزات خامات أو دفعات مقدمة مسجلة لهذا المورد في هذا المشروع.
          </Typography>
        </Box>
      ) : (
        <Stack spacing={2}>
          {reservations.map((res) => {
            const isFixed = res.mode === 'fixed-quantity';
            const isActive = res.status === 'فعّال';
            const postedDeliveries = res.deliveries.filter((d) => d.status === 'مرحّل');
            const pendingDeliveries = res.deliveries.filter((d) => d.status === 'للمراجعة');
            const hasPending = pendingDeliveries.length > 0 || (res.pendingAllocatedAmount || 0) > 0;
            const approvedConsumedAmount = round2(postedDeliveries.reduce((sum, d) => sum + d.amount, 0));
            const refundedAmount = round2(Math.max(0, res.originalFundedAmount - approvedConsumedAmount - res.remainingFundedAmount));
            const pendingAllocatedAmount = res.pendingAllocatedAmount || 0;
            const availableFundedAmount = res.availableFundedAmount ?? Math.max(0, res.remainingFundedAmount - pendingAllocatedAmount);
            const pendingAllocatedQuantity = res.pendingAllocatedQuantity || 0;
            const availableQuantity = isFixed
              ? (res.availableQuantity ?? Math.max(0, (res.reservedQuantity ?? 0) - res.receivedQuantity - pendingAllocatedQuantity))
              : 0;
            const canDeliverNow = canDeliver && isActive && availableFundedAmount > 0 && (!isFixed || availableQuantity > 0);
            const canRefundNow = canCancelOrRefund && isActive && availableFundedAmount > 0;
            const canCloseNow = canCancelOrRefund && res.status !== 'ملغى' && res.remainingFundedAmount === 0 && !hasPending;

            return (
              <Card
                key={res.id}
                variant="outlined"
                sx={{
                  borderRadius: 2.5,
                  borderRight: '4px solid',
                  borderRightColor: isActive ? 'warning.main' : res.status === 'ملغى' ? 'grey.400' : 'success.main'
                }}
              >
                <CardContent sx={{ p: 2, '&:last-child': { pb: 2 } }}>
                  <Stack
                    direction={{ xs: 'column', md: 'row' }}
                    justifyContent="space-between"
                    alignItems={{ xs: 'flex-start', md: 'center' }}
                    spacing={1.5}
                    sx={{ mb: 1.5 }}
                  >
                    <Box>
                      <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
                        <Typography variant="subtitle1" sx={{ fontWeight: 850 }}>
                          حجز #{res.reservationNumber} — {res.materialName}
                        </Typography>
                        <Chip
                          size="small"
                          color={isFixed ? 'secondary' : 'primary'}
                          variant="outlined"
                          label={isFixed ? 'حجز بكمية وسعر ثابت' : 'حجز بمبلغ مالي'}
                          sx={{ fontWeight: 700 }}
                        />
                        <Chip
                          size="small"
                          color={isActive ? 'warning' : res.status === 'ملغى' ? 'default' : 'success'}
                          label={res.status}
                          sx={{ fontWeight: 700 }}
                        />
                        {hasPending && (
                          <Chip
                            size="small"
                            color="warning"
                            variant="outlined"
                            label={`${pendingDeliveries.length} استلام للمراجعة`}
                            sx={{ fontWeight: 700 }}
                          />
                        )}
                      </Stack>
                      <Typography variant="caption" color="text.secondary">
                        الوحدة: {res.unit} · العملة: {res.currency}
                        {isFixed && res.fixedUnitPrice != null
                          ? ` · السعر الثابت المقفل: ${formatPartyMoney(res.fixedUnitPrice, res.currency)} / ${res.unit}`
                          : ''}
                      </Typography>
                    </Box>

                    <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                      {canDeliverNow && (
                        <Button
                          size="small"
                          variant="contained"
                          color="primary"
                          startIcon={<IconTruckDelivery size={15} />}
                          onClick={() => openDeliverDialog(res)}
                          sx={{ borderRadius: 2, fontWeight: 700 }}
                        >
                          تسجيل استلام
                        </Button>
                      )}
                      {canRefundNow && (
                        <Button
                          size="small"
                          variant="outlined"
                          color="warning"
                          startIcon={<IconCash size={15} />}
                          onClick={() => openRefundDialog(res)}
                          sx={{ borderRadius: 2, fontWeight: 700 }}
                        >
                          استرداد غير مستخدم
                        </Button>
                      )}
                      {canCloseNow && (
                        <Button
                          size="small"
                          variant="outlined"
                          color="error"
                          startIcon={<IconX size={15} />}
                          onClick={() => {
                            setCancelTarget(res);
                            setCancelReason('');
                          }}
                          sx={{ borderRadius: 2, fontWeight: 700 }}
                        >
                          إغلاق / إلغاء الحجز
                        </Button>
                      )}
                    </Stack>
                  </Stack>

                  {/* Separate Monetary Indicators */}
                  <Grid container spacing={1.25} sx={{ mb: isFixed || res.deliveries.length > 0 ? 1.5 : 0 }}>
                    <Grid size={{ xs: 6, sm: 4, md: 2 }}>
                      <Typography variant="caption" color="text.secondary" display="block">
                        المبلغ المموّل
                      </Typography>
                      <Typography variant="body2" fontWeight={800} sx={{ fontVariantNumeric: 'tabular-nums' }}>
                        {formatPartyMoney(res.originalFundedAmount, res.currency)}
                      </Typography>
                    </Grid>
                    <Grid size={{ xs: 6, sm: 4, md: 2 }}>
                      <Typography variant="caption" color="text.secondary" display="block">
                        المستهلك المعتمد
                      </Typography>
                      <Typography variant="body2" fontWeight={800} color="success.main" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                        {formatPartyMoney(approvedConsumedAmount, res.currency)}
                      </Typography>
                    </Grid>
                    <Grid size={{ xs: 6, sm: 4, md: 2 }}>
                      <Typography variant="caption" color="text.secondary" display="block">
                        الرصيد المقيد المرحّل
                      </Typography>
                      <Typography variant="body2" fontWeight={800} sx={{ fontVariantNumeric: 'tabular-nums' }}>
                        {formatPartyMoney(res.remainingFundedAmount, res.currency)}
                      </Typography>
                    </Grid>
                    <Grid size={{ xs: 6, sm: 4, md: 2 }}>
                      <Typography variant="caption" color="warning.main" display="block" sx={{ fontWeight: 700 }}>
                        محجوز للمراجعة
                      </Typography>
                      <Typography variant="body2" fontWeight={800} color="warning.main" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                        {formatPartyMoney(pendingAllocatedAmount, res.currency)}
                      </Typography>
                    </Grid>
                    <Grid size={{ xs: 6, sm: 4, md: 2 }}>
                      <Typography variant="caption" color="warning.dark" display="block" sx={{ fontWeight: 700 }}>
                        المتاح للاستلام / الاسترداد
                      </Typography>
                      <Typography variant="body2" fontWeight={900} color="warning.dark" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                        {formatPartyMoney(availableFundedAmount, res.currency)}
                      </Typography>
                    </Grid>
                    <Grid size={{ xs: 6, sm: 4, md: 2 }}>
                      <Typography variant="caption" color="text.secondary" display="block">
                        المسترد
                      </Typography>
                      <Typography variant="body2" fontWeight={800} color="info.main" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                        {formatPartyMoney(refundedAmount, res.currency)}
                      </Typography>
                    </Grid>
                  </Grid>

                  {/* Fixed-Quantity Indicators */}
                  {isFixed && (
                    <Grid container spacing={1.25} sx={{ mb: res.deliveries.length > 0 ? 1.5 : 0, pt: 1, borderTop: '1px dashed', borderColor: 'divider' }}>
                      <Grid size={{ xs: 6, sm: 3 }}>
                        <Typography variant="caption" color="text.secondary" display="block">
                          الكمية المحجوزة
                        </Typography>
                        <Typography variant="body2" fontWeight={800} sx={{ fontVariantNumeric: 'tabular-nums' }}>
                          {formatPartyQty(res.reservedQuantity, res.unit)}
                        </Typography>
                      </Grid>
                      <Grid size={{ xs: 6, sm: 3 }}>
                        <Typography variant="caption" color="text.secondary" display="block">
                          المستلم المعتمد
                        </Typography>
                        <Typography variant="body2" fontWeight={800} color="success.main" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                          {formatPartyQty(res.receivedQuantity, res.unit)}
                        </Typography>
                      </Grid>
                      <Grid size={{ xs: 6, sm: 3 }}>
                        <Typography variant="caption" color="warning.main" display="block" sx={{ fontWeight: 700 }}>
                          كمية للمراجعة
                        </Typography>
                        <Typography variant="body2" fontWeight={800} color="warning.main" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                          {formatPartyQty(pendingAllocatedQuantity, res.unit)}
                        </Typography>
                      </Grid>
                      <Grid size={{ xs: 6, sm: 3 }}>
                        <Typography variant="caption" color="warning.dark" display="block" sx={{ fontWeight: 700 }}>
                          الكمية المتاحة
                        </Typography>
                        <Typography variant="body2" fontWeight={900} color="warning.dark" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                          {formatPartyQty(availableQuantity, res.unit)}
                        </Typography>
                      </Grid>
                    </Grid>
                  )}

                  {res.deliveries.length > 0 && (
                    <>
                      <Divider sx={{ my: 1.25 }} />
                      <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 800, display: 'block', mb: 0.75 }}>
                        سجل الاستلامات المرتبطة ({res.deliveries.length})
                      </Typography>
                      <TableContainer sx={{ overflowX: 'auto' }}>
                        <Table size="small">
                          <TableHead>
                            <TableRow>
                              <TableCell sx={{ fontWeight: 800 }}>التوريدة</TableCell>
                              <TableCell align="right" sx={{ fontWeight: 800 }}>
                                الكمية
                              </TableCell>
                              <TableCell align="right" sx={{ fontWeight: 800 }}>
                                سعر الوحدة
                              </TableCell>
                              <TableCell align="right" sx={{ fontWeight: 800 }}>
                                القيمة
                              </TableCell>
                              <TableCell sx={{ fontWeight: 800 }}>الحالة</TableCell>
                              <TableCell align="center" sx={{ fontWeight: 800 }}>
                                الإجراء
                              </TableCell>
                            </TableRow>
                          </TableHead>
                          <TableBody>
                            {res.deliveries.map((del) => {
                              const statusMeta = getDeliveryStatusMeta(del.status);
                              const isPending = del.status === 'للمراجعة';
                              const isPosted = del.status === 'مرحّل';
                              return (
                                <TableRow key={del.id}>
                                  <TableCell>توريدة #{del.supplierSupplyId}</TableCell>
                                  <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                                    {formatPartyQty(del.quantity, res.unit)}
                                  </TableCell>
                                  <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                                    {formatPartyMoney(del.unitPrice, res.currency)}
                                  </TableCell>
                                  <TableCell align="right" sx={{ fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}>
                                    {formatPartyMoney(del.amount, res.currency)}
                                  </TableCell>
                                  <TableCell>
                                    <Chip size="small" variant="outlined" color={statusMeta.color} label={statusMeta.label} />
                                  </TableCell>
                                  <TableCell align="center">
                                    {isPending && canApproveDelivery ? (
                                      <Stack direction="row" spacing={0.75} justifyContent="center">
                                        <Button
                                          size="small"
                                          color="success"
                                          variant="contained"
                                          startIcon={<IconCheck size={14} />}
                                          onClick={() => {
                                            setApproveTarget({ reservation: res, delivery: del });
                                            setApproveNotes('');
                                          }}
                                          sx={{ borderRadius: 1.5, fontWeight: 700 }}
                                        >
                                          اعتماد
                                        </Button>
                                        <Button
                                          size="small"
                                          color="error"
                                          variant="outlined"
                                          startIcon={<IconBan size={14} />}
                                          onClick={() => {
                                            setRejectTarget({ reservation: res, delivery: del });
                                            setRejectNotes('');
                                          }}
                                          sx={{ borderRadius: 1.5, fontWeight: 700 }}
                                        >
                                          رفض
                                        </Button>
                                      </Stack>
                                    ) : isPosted && canCancelOrRefund ? (
                                      <Button
                                        size="small"
                                        color="error"
                                        variant="text"
                                        startIcon={<IconArrowBackUp size={14} />}
                                        onClick={() => {
                                          setReverseTarget({ reservation: res, delivery: del });
                                          setReverseReason('');
                                        }}
                                      >
                                        عكس الاستلام
                                      </Button>
                                    ) : (
                                      '—'
                                    )}
                                  </TableCell>
                                </TableRow>
                              );
                            })}
                          </TableBody>
                        </Table>
                      </TableContainer>
                    </>
                  )}
                </CardContent>
              </Card>
            );
          })}
        </Stack>
      )}

      {/* Dialog: Create Reservation */}
      <Dialog open={createOpen} onClose={() => !saving && setCreateOpen(false)} fullWidth maxWidth="sm" fullScreen={downSM}>
        <DialogTitle>تسجيل حجز خامة / دفعة مقدمة جديدة</DialogTitle>
        <DialogContent dividers>
          <Box component="form" id="create-reservation-form" onSubmit={handleCreateSubmit}>
            <Stack spacing={2} sx={{ pt: 0.5 }}>
              <Alert severity="info">
                نطاق الحجز ثابت على المورد ({supplierName || `#${supplierId}`}) والمشروع ({projectName || `#${projectId}`}) بعملة
                الجنيه المصري (EGP). يظل المبلغ رصيدًا مقيدًا حتى يتم استلام الخامة واعتمادها أو استرداد المتبقي.
              </Alert>

              <FormControl component="fieldset">
                <Typography variant="subtitle2" sx={{ fontWeight: 800, mb: 0.5 }}>
                  نوع الحجز
                </Typography>
                <RadioGroup
                  row
                  value={mode}
                  onChange={(e) => setMode(e.target.value as 'monetary' | 'fixed-quantity')}
                >
                  <FormControlLabel value="monetary" control={<Radio />} label="حجز بمبلغ مالي" />
                  <FormControlLabel value="fixed-quantity" control={<Radio />} label="حجز بكمية وسعر ثابت" />
                </RadioGroup>
              </FormControl>

              <Grid container spacing={1.5}>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <TextField
                    fullWidth
                    required
                    size="small"
                    label="رقم الحجز"
                    value={reservationNumber}
                    onChange={(e) => setReservationNumber(e.target.value)}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <TextField
                    fullWidth
                    required
                    size="small"
                    type="date"
                    label="تاريخ الحجز"
                    value={businessDate}
                    onChange={(e) => setBusinessDate(e.target.value)}
                    InputLabelProps={{ shrink: true }}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 7 }}>
                  <TextField
                    fullWidth
                    required
                    size="small"
                    label="اسم الخامة"
                    placeholder="مثال: حديد تسليح / أسمنت"
                    value={materialName}
                    onChange={(e) => setMaterialName(e.target.value)}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 5 }}>
                  <TextField
                    fullWidth
                    required
                    size="small"
                    label="الوحدة"
                    placeholder="طن / شيكارة / متر"
                    value={unit}
                    onChange={(e) => setUnit(e.target.value)}
                  />
                </Grid>
              </Grid>

              {mode === 'fixed-quantity' ? (
                <Grid container spacing={1.5}>
                  <Grid size={{ xs: 12, sm: 4 }}>
                    <TextField
                      fullWidth
                      required
                      size="small"
                      type="number"
                      label="الكمية المحجوزة"
                      value={reservedQuantity}
                      onChange={(e) => setReservedQuantity(e.target.value)}
                      inputProps={{ min: 0.001, step: 'any' }}
                    />
                  </Grid>
                  <Grid size={{ xs: 12, sm: 4 }}>
                    <TextField
                      fullWidth
                      required
                      size="small"
                      type="number"
                      label="سعر الوحدة الثابت"
                      value={fixedUnitPrice}
                      onChange={(e) => setFixedUnitPrice(e.target.value)}
                      inputProps={{ min: 0.01, step: '0.01' }}
                    />
                  </Grid>
                  <Grid size={{ xs: 12, sm: 4 }}>
                    <TextField
                      fullWidth
                      size="small"
                      label="إجمالي التمويل (محسوب)"
                      value={computedFixedTotal > 0 ? formatPartyMoney(computedFixedTotal, 'EGP') : '—'}
                      InputProps={{ readOnly: true }}
                    />
                  </Grid>
                </Grid>
              ) : (
                <TextField
                  fullWidth
                  required
                  size="small"
                  type="number"
                  label="مبلغ التمويل / الدفعة المقدمة (EGP)"
                  value={fundedAmount}
                  onChange={(e) => setFundedAmount(e.target.value)}
                  inputProps={{ min: 0.01, step: '0.01' }}
                />
              )}

              <FormControl fullWidth size="small">
                <InputLabel>مصدر الدفع</InputLabel>
                <Select
                  value={paymentSource}
                  label="مصدر الدفع"
                  onChange={(e) => {
                    setPaymentSource(e.target.value as 'مكتب' | 'مالك مباشر' | 'مهندس');
                    setPayingCustodianId(null);
                  }}
                >
                  <MenuItem value="مكتب">المكتب</MenuItem>
                  <MenuItem value="مالك مباشر">المالك مباشر</MenuItem>
                  <MenuItem value="مهندس">عهدة مهندس</MenuItem>
                </Select>
              </FormControl>

              {paymentSource === 'مهندس' && (
                <PayingCustodian projectId={projectId} value={payingCustodianId} change={setPayingCustodianId} />
              )}

              <TextField
                fullWidth
                size="small"
                label="مرجع الاتفاق (اختياري)"
                value={agreementReference}
                onChange={(e) => setAgreementReference(e.target.value)}
              />
              <TextField
                fullWidth
                size="small"
                multiline
                minRows={2}
                label="ملاحظات (اختياري)"
                value={notes}
                onChange={(e) => setNotes(e.target.value)}
              />
              <Box>
                <Button component="label" variant="outlined" size="small">
                  {attachmentFile ? `مرفق: ${attachmentFile.name}` : 'إرفاق مستند / إيصال (اختياري)'}
                  <input
                    hidden
                    type="file"
                    accept=".pdf,.jpg,.jpeg,.png,.webp"
                    onChange={(e) => setAttachmentFile(e.target.files?.[0] || null)}
                  />
                </Button>
              </Box>
            </Stack>
          </Box>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setCreateOpen(false)} disabled={saving}>
            إلغاء
          </Button>
          <Button type="submit" form="create-reservation-form" variant="contained" disabled={saving}>
            {saving ? 'جاري الحفظ...' : 'حفظ وتمويل الحجز'}
          </Button>
        </DialogActions>
      </Dialog>

      {/* Dialog: Record Pending Delivery */}
      <Dialog open={Boolean(deliverTarget)} onClose={() => !saving && setDeliverTarget(null)} fullWidth maxWidth="xs" fullScreen={downSM}>
        <DialogTitle>تسجيل استلام من الحجز #{deliverTarget?.reservationNumber}</DialogTitle>
        <DialogContent dividers>
          <Box component="form" id="deliver-reservation-form" onSubmit={handleDeliverSubmit}>
            <Stack spacing={2} sx={{ pt: 0.5 }}>
              <Alert severity="info">
                سيُسجل الاستلام بحالة «للمراجعة» ويُحجز مؤقتًا من الرصيد المتاح (
                {formatPartyMoney(deliverTarget?.availableFundedAmount ?? deliverTarget?.remainingFundedAmount, deliverTarget?.currency || 'EGP')}
                ) دون ترحيل تكلفة أو تسوية مالية حتى يتم اعتماده ماليًا.
                {deliverTarget?.mode === 'fixed-quantity'
                  ? ` الكمية المتاحة: ${formatPartyQty(deliverTarget.availableQuantity, deliverTarget.unit)} · السعر الثابت مقفل عند ${formatPartyMoney(deliverTarget.fixedUnitPrice, deliverTarget.currency)}.`
                  : ''}
              </Alert>

              <TextField
                fullWidth
                required
                size="small"
                type="number"
                label={`الكمية المستلمة (${deliverTarget?.unit || ''})`}
                value={deliverQty}
                onChange={(e) => setDeliverQty(e.target.value)}
                inputProps={{
                  min: 0.001,
                  max: deliverTarget?.mode === 'fixed-quantity' ? deliverTarget.availableQuantity : undefined,
                  step: 'any'
                }}
              />
              <TextField
                fullWidth
                required
                size="small"
                type="number"
                label={deliverTarget?.mode === 'fixed-quantity' ? 'سعر الوحدة الثابت (مقفل)' : 'سعر الوحدة عند الاستلام'}
                value={
                  deliverTarget?.mode === 'fixed-quantity' && deliverTarget.fixedUnitPrice != null
                    ? String(deliverTarget.fixedUnitPrice)
                    : deliverUnitPrice
                }
                onChange={(e) => setDeliverUnitPrice(e.target.value)}
                InputProps={{ readOnly: deliverTarget?.mode === 'fixed-quantity' }}
                inputProps={{ min: 0.01, step: '0.01' }}
              />
              <TextField
                fullWidth
                size="small"
                label="القيمة المحجوزة للمراجعة"
                value={computedDeliveryAmount > 0 ? formatPartyMoney(computedDeliveryAmount, deliverTarget?.currency || 'EGP') : '—'}
                InputProps={{ readOnly: true }}
              />
              <TextField
                fullWidth
                required
                size="small"
                type="date"
                label="تاريخ الاستلام"
                value={deliverDate}
                onChange={(e) => setDeliverDate(e.target.value)}
                InputLabelProps={{ shrink: true }}
              />
              <TextField
                fullWidth
                size="small"
                label="مرجع / بوليصة الاستلام (اختياري)"
                value={deliverReference}
                onChange={(e) => setDeliverReference(e.target.value)}
              />
              <TextField
                fullWidth
                size="small"
                multiline
                minRows={2}
                label="ملاحظات (اختياري)"
                value={deliverNotes}
                onChange={(e) => setDeliverNotes(e.target.value)}
              />
            </Stack>
          </Box>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setDeliverTarget(null)} disabled={saving}>
            إلغاء
          </Button>
          <Button type="submit" form="deliver-reservation-form" variant="contained" disabled={saving || computedDeliveryAmount <= 0}>
            {saving ? 'جاري التسجيل...' : 'تأكيد الاستلام'}
          </Button>
        </DialogActions>
      </Dialog>

      {/* Dialog: Approve Pending Delivery */}
      <Dialog open={Boolean(approveTarget)} onClose={() => !saving && setApproveTarget(null)} fullWidth maxWidth="xs" fullScreen={downSM}>
        <DialogTitle>اعتماد استلام التوريدة #{approveTarget?.delivery.supplierSupplyId}</DialogTitle>
        <DialogContent dividers>
          <Box component="form" id="approve-delivery-form" onSubmit={handleApproveDelivery}>
            <Stack spacing={2} sx={{ pt: 0.5 }}>
              <Alert severity="warning">
                سيؤدي الاعتماد إلى ترحيل التوريدة والاعتراف بها كالتزام بقيمة{' '}
                <strong>{formatPartyMoney(approveTarget?.delivery.amount, approveTarget?.reservation.currency || 'EGP')}</strong> (
                {formatPartyQty(approveTarget?.delivery.quantity, approveTarget?.reservation.unit)}) وخصمها من الرصيد المقيد للحجز
                دون إنشاء دفعة نقدية جديدة.
              </Alert>
              <TextField
                fullWidth
                size="small"
                multiline
                minRows={2}
                label="ملاحظات الاعتماد (اختياري)"
                value={approveNotes}
                onChange={(e) => setApproveNotes(e.target.value)}
              />
            </Stack>
          </Box>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setApproveTarget(null)} disabled={saving}>
            تراجع
          </Button>
          <Button type="submit" form="approve-delivery-form" variant="contained" color="success" disabled={saving}>
            {saving ? 'جاري الاعتماد...' : 'تأكيد الاعتماد'}
          </Button>
        </DialogActions>
      </Dialog>

      {/* Dialog: Reject Pending Delivery */}
      <Dialog open={Boolean(rejectTarget)} onClose={() => !saving && setRejectTarget(null)} fullWidth maxWidth="xs" fullScreen={downSM}>
        <DialogTitle>رفض استلام التوريدة #{rejectTarget?.delivery.supplierSupplyId}</DialogTitle>
        <DialogContent dividers>
          <Box component="form" id="reject-delivery-form" onSubmit={handleRejectDelivery}>
            <Stack spacing={2} sx={{ pt: 0.5 }}>
              <Alert severity="warning">
                سيتم رفض الاستلام وتحرير المبلغ المحجوز للمراجعة (
                {formatPartyMoney(rejectTarget?.delivery.amount, rejectTarget?.reservation.currency || 'EGP')}) والكمية المحجوزة (
                {formatPartyQty(rejectTarget?.delivery.quantity, rejectTarget?.reservation.unit)}) مع الاحتفاظ بالسجل المرفوض في
                التاريخ.
              </Alert>
              <TextField
                fullWidth
                required
                size="small"
                multiline
                minRows={2}
                label="سبب الرفض (إجباري)"
                value={rejectNotes}
                onChange={(e) => setRejectNotes(e.target.value)}
              />
            </Stack>
          </Box>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setRejectTarget(null)} disabled={saving}>
            تراجع
          </Button>
          <Button type="submit" form="reject-delivery-form" variant="contained" color="error" disabled={saving || !rejectNotes.trim()}>
            {saving ? 'جاري الرفض...' : 'تأكيد الرفض'}
          </Button>
        </DialogActions>
      </Dialog>

      {/* Dialog: Refund Unused Balance */}
      <Dialog open={Boolean(refundTarget)} onClose={() => !saving && setRefundTarget(null)} fullWidth maxWidth="xs" fullScreen={downSM}>
        <DialogTitle>استرداد الرصيد غير المستخدم — حجز #{refundTarget?.reservationNumber}</DialogTitle>
        <DialogContent dividers>
          <Box component="form" id="refund-reservation-form" onSubmit={handleRefundSubmit}>
            <Stack spacing={2} sx={{ pt: 0.5 }}>
              <Alert severity="warning">
                الرصيد المتاح للاسترداد حاليًا:{' '}
                <strong>{formatPartyMoney(refundTarget?.availableFundedAmount ?? refundTarget?.remainingFundedAmount, refundTarget?.currency || 'EGP')}</strong>.
                {(refundTarget?.pendingAllocatedAmount || 0) > 0
                  ? ` يوجد مبلغ ${formatPartyMoney(refundTarget?.pendingAllocatedAmount, refundTarget?.currency || 'EGP')} محجوز لاستلامات قيد المراجعة ولا يمكن استرداده قبل البت فيها.`
                  : ''}
              </Alert>

              <TextField
                fullWidth
                required
                size="small"
                type="number"
                label="قيمة الاسترداد"
                value={refundAmount}
                onChange={(e) => setRefundAmount(e.target.value)}
                inputProps={{
                  min: 0.01,
                  max: refundTarget?.availableFundedAmount ?? refundTarget?.remainingFundedAmount,
                  step: '0.01'
                }}
              />

              <FormControl component="fieldset">
                <Typography variant="subtitle2" sx={{ fontWeight: 800, mb: 0.5 }}>
                  مين استلم الفلوس؟
                </Typography>
                <RadioGroup
                  value={refundRecipient}
                  onChange={(e) => {
                    setRefundRecipient(e.target.value as RefundRecipientKind);
                    setReceivingCustodianId('');
                  }}
                >
                  <FormControlLabel value="office" control={<Radio />} label="المكتب" />
                  <FormControlLabel value="engineer" control={<Radio />} label="مهندس مؤهل لاستلام عهدة المشروع" />
                  <FormControlLabel value="direct-owner" control={<Radio />} label="المالك مباشر" />
                </RadioGroup>
              </FormControl>

              {refundRecipient === 'engineer' && (
                <FormControl fullWidth size="small" required>
                  <InputLabel>أمين العهدة المستلم</InputLabel>
                  <Select
                    value={receivingCustodianId}
                    label="أمين العهدة المستلم"
                    onChange={(e) => setReceivingCustodianId(Number(e.target.value))}
                  >
                    {receivingCustodians.map((c) => (
                      <MenuItem key={c.id} value={c.id}>
                        {c.displayName}
                      </MenuItem>
                    ))}
                  </Select>
                </FormControl>
              )}

              <TextField
                fullWidth
                required
                size="small"
                type="date"
                label="تاريخ الاسترداد"
                value={refundDate}
                onChange={(e) => setRefundDate(e.target.value)}
                InputLabelProps={{ shrink: true }}
              />
              <TextField
                fullWidth
                size="small"
                label="مرجع الاسترداد (اختياري)"
                value={refundReference}
                onChange={(e) => setRefundReference(e.target.value)}
              />
              <TextField
                fullWidth
                required
                size="small"
                multiline
                minRows={2}
                label="سبب الاسترداد (إجباري)"
                value={refundReason}
                onChange={(e) => setRefundReason(e.target.value)}
              />
            </Stack>
          </Box>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setRefundTarget(null)} disabled={saving}>
            إلغاء
          </Button>
          <Button type="submit" form="refund-reservation-form" variant="contained" color="warning" disabled={saving || !refundReason.trim()}>
            {saving ? 'جاري التنفيذ...' : 'تأكيد الاسترداد'}
          </Button>
        </DialogActions>
      </Dialog>

      {/* Dialog: Cancel / Close Reservation */}
      <Dialog open={Boolean(cancelTarget)} onClose={() => !saving && setCancelTarget(null)} fullWidth maxWidth="xs" fullScreen={downSM}>
        <DialogTitle>إغلاق / إلغاء الحجز #{cancelTarget?.reservationNumber}</DialogTitle>
        <DialogContent dividers>
          <Box component="form" id="cancel-reservation-form" onSubmit={handleCancelReservation}>
            <Stack spacing={2} sx={{ pt: 0.5 }}>
              <Alert severity="warning">
                سيتم إغلاق الحجز وتحديث حالته إلى «ملغى» مع الاحتفاظ بسجل التدقيق الكامل.
              </Alert>
              <TextField
                fullWidth
                required
                size="small"
                multiline
                minRows={2}
                label="سبب الإلغاء / الإغلاق (إجباري)"
                value={cancelReason}
                onChange={(e) => setCancelReason(e.target.value)}
              />
            </Stack>
          </Box>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setCancelTarget(null)} disabled={saving}>
            تراجع
          </Button>
          <Button type="submit" form="cancel-reservation-form" variant="contained" color="error" disabled={saving || !cancelReason.trim()}>
            {saving ? 'جاري التنفيذ...' : 'تأكيد الإلغاء'}
          </Button>
        </DialogActions>
      </Dialog>

      {/* Dialog: Reverse Delivery */}
      <Dialog open={Boolean(reverseTarget)} onClose={() => !saving && setReverseTarget(null)} fullWidth maxWidth="xs" fullScreen={downSM}>
        <DialogTitle>عكس استلام التوريدة #{reverseTarget?.delivery.supplierSupplyId}</DialogTitle>
        <DialogContent dividers>
          <Box component="form" id="reverse-delivery-form" onSubmit={handleReverseDelivery}>
            <Stack spacing={2} sx={{ pt: 0.5 }}>
              <Alert severity="warning">
                سيتم إلغاء التوريدة المرتبطة وعكس استهلاكها بمبلغ{' '}
                {formatPartyMoney(reverseTarget?.delivery.amount, reverseTarget?.reservation.currency || 'EGP')} وإعادة الرصيد والكمية
                إلى الحجز.
              </Alert>
              <TextField
                fullWidth
                required
                size="small"
                multiline
                minRows={2}
                label="سبب عكس الاستلام (إجباري)"
                value={reverseReason}
                onChange={(e) => setReverseReason(e.target.value)}
              />
            </Stack>
          </Box>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setReverseTarget(null)} disabled={saving}>
            تراجع
          </Button>
          <Button type="submit" form="reverse-delivery-form" variant="contained" color="error" disabled={saving || !reverseReason.trim()}>
            {saving ? 'جاري التنفيذ...' : 'تأكيد عكس الاستلام'}
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );

  return embedded ? content : <MainCard sx={{ borderRadius: 3, mb: 2.5 }}>{content}</MainCard>;
}
