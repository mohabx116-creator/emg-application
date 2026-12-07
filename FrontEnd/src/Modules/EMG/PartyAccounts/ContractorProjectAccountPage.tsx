import { useState } from 'react';
import { useParams } from 'react-router-dom';
import { Box } from '@mui/material';
import type { EmgProjectPartyAccount } from 'api/emg';
import ProjectPartyAccountView from './ProjectPartyAccountView';
import ContractorStatements from '../contractorstatements';

export default function ContractorProjectAccountPage() {
  const { contractorId, projectId } = useParams();
  const cId = Number(contractorId);
  const pId = Number(projectId);
  const [refreshKey, setRefreshKey] = useState(0);
  const [account, setAccount] = useState<EmgProjectPartyAccount | null>(null);

  const handleRefresh = () => setRefreshKey((k) => k + 1);

  return (
    <Box sx={{ pb: 4 }}>
      <ProjectPartyAccountView
        kind="contractor"
        partyId={cId}
        projectId={pId}
        refreshKey={refreshKey}
        onAccountLoaded={setAccount}
      />

      {account && (
        <ContractorStatements
          fixedContractorId={cId}
          fixedProjectId={pId}
          onFinancialMutation={handleRefresh}
        />
      )}
    </Box>
  );
}
