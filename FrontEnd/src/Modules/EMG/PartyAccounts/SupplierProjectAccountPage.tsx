import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useParams, useSearchParams } from 'react-router-dom';
import { Box } from '@mui/material';
import type { EmgProjectPartyAccount } from 'api/emg';
import useAuth from 'hooks/useAuth';
import DirectOperationSettlementDialog, { type DirectSettlementContext } from 'ui-component/emg/DirectOperationSettlementDialog';
import ProjectPartyAccountView, { type ProjectPartyExtraTab } from './ProjectPartyAccountView';
import SupplierMaterialReservationsPanel from './SupplierMaterialReservationsPanel';
import SupplierDetails from '../SupplierDetails';

export default function SupplierProjectAccountPage() {
  const { supplierId, projectId } = useParams();
  const sId = Number(supplierId);
  const pId = Number(projectId);
  const [searchParams, setSearchParams] = useSearchParams();
  const { user } = useAuth();
  const canSupply = Boolean(user?.permissions?.includes('suppliers.supplies-create'));
  const canPay = Boolean(user?.permissions?.includes('suppliers.payments-create'));

  const [refreshKey, setRefreshKey] = useState(0);
  const [activeTab, setActiveTab] = useState('ledger');
  const [account, setAccount] = useState<EmgProjectPartyAccount | null>(null);
  const [settlementContext, setSettlementContext] = useState<DirectSettlementContext | null>(null);
  const consumedActionRef = useRef<string | null>(null);

  // Entity-change initialization ONLY (never tied to searchParams)
  useEffect(() => {
    setAccount(null);
    setActiveTab('ledger');
    setSettlementContext(null);
    consumedActionRef.current = null;
  }, [sId, pId]);

  const handleRefresh = useCallback(() => setRefreshKey((k) => k + 1), []);
  const handleAccountLoaded = useCallback((loaded: EmgProjectPartyAccount | null) => setAccount(loaded), []);

  const validAccount = account && account.partyId === sId && account.projectId === pId ? account : null;

  // One-time action consumption ONLY after account loads & authorization is verified
  useEffect(() => {
    const action = searchParams.get('action');
    if (action !== 'settle' || !validAccount) return;
    const sourceEntityType = searchParams.get('sourceEntityType');
    const sourceEntityId = Number(searchParams.get('sourceEntityId') || 0) || null;
    const invoiceId = Number(searchParams.get('invoiceId') || 0) || null;
    const supplyId = Number(searchParams.get('supplyId') || 0) || null;
    const currency = searchParams.get('currency') || 'EGP';
    const actionKey = `${sId}:${pId}:${action}:${sourceEntityType || ''}:${sourceEntityId || ''}:${invoiceId || ''}:${supplyId || ''}`;
    if (consumedActionRef.current === actionKey) return;
    consumedActionRef.current = actionKey;

    if (canPay) {
      const matchedItem = validAccount.items.find(
        (item) =>
          (invoiceId && item.sourceType === 'supplier-invoice' && item.sourceId === invoiceId) ||
          (supplyId && item.sourceType === 'supplier-supply' && item.sourceId === supplyId) ||
          (sourceEntityType && sourceEntityId && item.sourceType === sourceEntityType && item.sourceId === sourceEntityId)
      );
      const currencySummary = validAccount.current.find((c) => c.currency === currency) ?? validAccount.current[0];
      setSettlementContext({
        kind: 'supplier',
        projectId: pId,
        partyId: sId,
        partyName: validAccount.partyName,
        description: matchedItem
          ? `${matchedItem.reference || matchedItem.sourceType} #${matchedItem.sourceId}`
          : invoiceId
            ? `فاتورة مورد #${invoiceId}`
            : supplyId
              ? `توريدة مورد #${supplyId}`
              : `التزام مورد #${sourceEntityId || ''}`,
        currency,
        totalAmount: matchedItem?.amount,
        outstandingAmount: matchedItem
          ? Math.max(0, matchedItem.obligationEffect - matchedItem.settlementEffect) || matchedItem.amount
          : currencySummary?.outstandingLiability ?? undefined,
        invoiceId,
        supplyId,
        sourceEntityType,
        sourceEntityId
      });
    }

    const next = new URLSearchParams(searchParams);
    next.delete('action');
    setSearchParams(next, { replace: true });
  }, [validAccount, canPay, sId, pId, searchParams, setSearchParams]);

  const extraTabs = useMemo<ProjectPartyExtraTab[]>(() => {
    if (!validAccount) return [];
    const tabs: ProjectPartyExtraTab[] = [
      {
        id: 'supplies',
        label: 'التوريدات',
        content: (
          <SupplierDetails
            key={`${sId}-${pId}`}
            fixedSupplierId={sId}
            fixedProjectId={pId}
            controlledTab={0}
            onTabChange={(next) => setActiveTab(next === 2 ? 'add' : next === 1 ? 'payments' : 'supplies')}
            onFinancialMutation={handleRefresh}
          />
        )
      },
      {
        id: 'payments',
        label: 'المدفوعات',
        content: (
          <SupplierDetails
            key={`${sId}-${pId}`}
            fixedSupplierId={sId}
            fixedProjectId={pId}
            controlledTab={1}
            onTabChange={(next) => setActiveTab(next === 2 ? 'add' : next === 1 ? 'payments' : 'supplies')}
            onFinancialMutation={handleRefresh}
          />
        )
      },
      {
        id: 'reservations',
        label: 'الحجوزات والدفعات المقدمة',
        content: (
          <SupplierMaterialReservationsPanel
            key={`${sId}-${pId}-reservations`}
            supplierId={sId}
            projectId={pId}
            supplierName={validAccount.partyName}
            projectName={validAccount.projectName}
            embedded
            onChanged={handleRefresh}
          />
        )
      }
    ];
    if (canSupply || canPay) {
      tabs.push({
        id: 'add',
        label: 'إضافة حركة',
        content: (
          <SupplierDetails
            key={`${sId}-${pId}`}
            fixedSupplierId={sId}
            fixedProjectId={pId}
            controlledTab={2}
            onTabChange={(next) => setActiveTab(next === 2 ? 'add' : next === 1 ? 'payments' : 'supplies')}
            onFinancialMutation={handleRefresh}
          />
        )
      });
    }
    return tabs;
  }, [validAccount, sId, pId, canSupply, canPay, handleRefresh]);

  return (
    <Box sx={{ pb: 4 }}>
      <ProjectPartyAccountView
        kind="supplier"
        partyId={sId}
        projectId={pId}
        refreshKey={refreshKey}
        activeTab={activeTab}
        onActiveTabChange={setActiveTab}
        extraTabs={extraTabs}
        onAccountLoaded={handleAccountLoaded}
      />
      <DirectOperationSettlementDialog
        open={Boolean(settlementContext)}
        context={settlementContext}
        onClose={() => setSettlementContext(null)}
        onSettled={handleRefresh}
      />
    </Box>
  );
}
