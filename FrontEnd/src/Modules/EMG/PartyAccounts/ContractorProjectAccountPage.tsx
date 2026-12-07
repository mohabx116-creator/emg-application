import { useCallback, useEffect, useMemo, useState } from 'react';
import { useParams } from 'react-router-dom';
import { Box } from '@mui/material';
import type { EmgProjectPartyAccount } from 'api/emg';
import ProjectPartyAccountView, { type ProjectPartyExtraTab } from './ProjectPartyAccountView';
import ContractorStatements from '../contractorstatements';

export default function ContractorProjectAccountPage() {
  const { contractorId, projectId } = useParams();
  const cId = Number(contractorId);
  const pId = Number(projectId);

  const [refreshKey, setRefreshKey] = useState(0);
  const [activeTab, setActiveTab] = useState('ledger');
  const [account, setAccount] = useState<EmgProjectPartyAccount | null>(null);

  useEffect(() => {
    setAccount(null);
    setActiveTab('ledger');
  }, [cId, pId]);

  const handleRefresh = useCallback(() => setRefreshKey((k) => k + 1), []);
  const handleAccountLoaded = useCallback((loaded: EmgProjectPartyAccount | null) => setAccount(loaded), []);

  const validAccount = account && account.partyId === cId && account.projectId === pId ? account : null;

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
    </Box>
  );
}
