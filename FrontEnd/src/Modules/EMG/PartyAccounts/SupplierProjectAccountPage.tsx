import { useCallback, useEffect, useMemo, useState } from 'react';
import { useParams, useSearchParams } from 'react-router-dom';
import { Box } from '@mui/material';
import type { EmgProjectPartyAccount } from 'api/emg';
import useAuth from 'hooks/useAuth';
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

  useEffect(() => {
    setAccount(null);
    setActiveTab(searchParams.get('action') === 'settle' ? 'payments' : 'ledger');
    if (searchParams.get('action') === 'settle') {
      const next = new URLSearchParams(searchParams);
      next.delete('action');
      setSearchParams(next, { replace: true });
    }
  }, [sId, pId, searchParams, setSearchParams]);

  const handleRefresh = useCallback(() => setRefreshKey((k) => k + 1), []);
  const handleAccountLoaded = useCallback((loaded: EmgProjectPartyAccount | null) => setAccount(loaded), []);

  const validAccount = account && account.partyId === sId && account.projectId === pId ? account : null;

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
    </Box>
  );
}
