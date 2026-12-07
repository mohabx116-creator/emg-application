import { useState } from 'react';
import { useParams } from 'react-router-dom';
import { Box } from '@mui/material';
import type { EmgProjectPartyAccount } from 'api/emg';
import ProjectPartyAccountView from './ProjectPartyAccountView';
import SupplierMaterialReservationsPanel from './SupplierMaterialReservationsPanel';
import SupplierDetails from '../SupplierDetails';

export default function SupplierProjectAccountPage() {
  const { supplierId, projectId } = useParams();
  const sId = Number(supplierId);
  const pId = Number(projectId);
  const [refreshKey, setRefreshKey] = useState(0);
  const [account, setAccount] = useState<EmgProjectPartyAccount | null>(null);

  const handleRefresh = () => setRefreshKey((k) => k + 1);

  return (
    <Box sx={{ pb: 4 }}>
      <ProjectPartyAccountView
        kind="supplier"
        partyId={sId}
        projectId={pId}
        refreshKey={refreshKey}
        onAccountLoaded={setAccount}
      />

      {account && (
        <>
          <SupplierMaterialReservationsPanel
            supplierId={sId}
            projectId={pId}
            supplierName={account.partyName}
            projectName={account.projectName}
            onChanged={handleRefresh}
          />

          <SupplierDetails
            fixedSupplierId={sId}
            fixedProjectId={pId}
            onFinancialMutation={handleRefresh}
          />
        </>
      )}
    </Box>
  );
}
