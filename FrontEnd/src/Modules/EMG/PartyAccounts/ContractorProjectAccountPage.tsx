import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useParams, useSearchParams } from 'react-router-dom';
import { Box } from '@mui/material';
import type { EmgProjectPartyAccount } from 'api/emg';
import useAuth from 'hooks/useAuth';
import DirectOperationSettlementDialog, { type DirectSettlementContext } from 'ui-component/emg/DirectOperationSettlementDialog';
import ProjectPartyAccountView, { type ProjectPartyExtraTab } from './ProjectPartyAccountView';
import ContractorStatements from '../contractorstatements';

export default function ContractorProjectAccountPage() {
  const { contractorId, projectId } = useParams();
  const cId = Number(contractorId);
  const pId = Number(projectId);
  const [searchParams, setSearchParams] = useSearchParams();
  const { user } = useAuth();
  const canPay = Boolean(
    user?.permissions?.includes('suppliers.payments-create') ||
    user?.permissions?.includes('suppliers.manage') ||
    user?.permissions?.includes('site-movements.create')
  );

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
  }, [cId, pId]);

  const handleRefresh = useCallback(() => setRefreshKey((k) => k + 1), []);
  const handleAccountLoaded = useCallback((loaded: EmgProjectPartyAccount | null) => setAccount(loaded), []);

  const validAccount = account && account.partyId === cId && account.projectId === pId ? account : null;

  // One-time action consumption ONLY after account loads & authorization is verified
  useEffect(() => {
    const action = searchParams.get('action');
    if (action !== 'settle' || !validAccount) return;
    const sourceEntityType = searchParams.get('sourceEntityType');
    const sourceEntityId = Number(searchParams.get('sourceEntityId') || 0) || null;
    const statementId = Number(searchParams.get('statementId') || 0) || null;
    const currency = searchParams.get('currency') || 'EGP';
    const actionKey = `${cId}:${pId}:${action}:${sourceEntityType || ''}:${sourceEntityId || ''}:${statementId || ''}`;
    if (consumedActionRef.current === actionKey) return;
    consumedActionRef.current = actionKey;

    if (canPay) {
      const matchedItem = validAccount.items.find(
        (item) =>
          (statementId && item.sourceType === 'contractor-statement' && item.sourceId === statementId) ||
          (sourceEntityType && sourceEntityId && item.sourceType === sourceEntityType && item.sourceId === sourceEntityId)
      );
      const currencySummary = validAccount.current.find((c) => c.currency === currency) ?? validAccount.current[0];
      setSettlementContext({
        kind: 'contractor',
        projectId: pId,
        partyId: cId,
        partyName: validAccount.partyName,
        description: matchedItem
          ? `${matchedItem.reference || matchedItem.sourceType} #${matchedItem.sourceId}`
          : statementId
            ? `مستخلص مقاول #${statementId}`
            : `التزام مقاول #${sourceEntityId || ''}`,
        currency,
        totalAmount: matchedItem?.amount,
        outstandingAmount: matchedItem
          ? Math.max(0, matchedItem.obligationEffect - matchedItem.settlementEffect) || matchedItem.amount
          : currencySummary?.outstandingLiability ?? undefined,
        contractorStatementId: statementId,
        siteMovementId: sourceEntityType === 'site-movement' ? sourceEntityId : null,
        sourceEntityType: sourceEntityType === 'site-movement' ? null : sourceEntityType,
        sourceEntityId: sourceEntityType === 'site-movement' ? null : sourceEntityId
      });
    }

    const next = new URLSearchParams(searchParams);
    next.delete('action');
    setSearchParams(next, { replace: true });
  }, [validAccount, canPay, cId, pId, searchParams, setSearchParams]);

  const extraTabs = useMemo<ProjectPartyExtraTab[]>(() => {
    if (!validAccount) return [];
    const renderEmbeddedTab = (tabIndex: number) => (
      <ContractorStatements
        key={`${cId}-${pId}`}
        fixedContractorId={cId}
        fixedProjectId={pId}
        controlledTab={tabIndex}
        onFinancialMutation={handleRefresh}
      />
    );
    return [
      { id: 'overview', label: 'نظرة عامة على الحساب', content: renderEmbeddedTab(0) },
      { id: 'statements', label: 'الكشوف', content: renderEmbeddedTab(1) },
      { id: 'contracts', label: 'العقود وبنود الأعمال', content: renderEmbeddedTab(2) },
      { id: 'payments', label: 'المدفوعات', content: renderEmbeddedTab(3) }
    ];
  }, [validAccount, cId, pId, handleRefresh]);

  return (
    <Box sx={{ pb: 4 }}>
      <ProjectPartyAccountView
        kind="contractor"
        partyId={cId}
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
