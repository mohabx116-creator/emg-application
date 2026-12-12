import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import Button from '@mui/material/Button';
import { IconArrowBackUp, IconCash, IconExternalLink } from '@tabler/icons-react';
import useAuth from 'hooks/useAuth';
import { hasPermission } from 'Modules/EMG/roleAccess';
import DirectOperationSettlementDialog, { type DirectSettlementContext } from './DirectOperationSettlementDialog';
import OperationReturnDialog from './OperationReturnDialog';

export type OperationFinancialActionsProps = {
  projectId: number;
  entityType: 'site-movement' | 'finishing' | 'excavation' | 'concrete' | 'steel' | 'supplier-supply' | 'supplier-invoice' | 'contractor-statement';
  entityId: number;
  description: string;
  totalAmount: number;
  outstandingAmount?: number;
  currency?: string;
  accountCategory?: string;
  status?: string;
  supplierId?: number | null;
  contractorId?: number | null;
  partyName?: string;
  invoiceId?: number | null;
  hideAccountLink?: boolean;
  onMutated?: () => void;
};

export default function OperationFinancialActions({
  projectId,
  entityType,
  entityId,
  description,
  totalAmount,
  outstandingAmount,
  currency = 'EGP',
  accountCategory,
  status,
  supplierId,
  contractorId,
  partyName,
  invoiceId,
  hideAccountLink = false,
  onMutated
}: OperationFinancialActionsProps) {
  const navigate = useNavigate();
  const { user } = useAuth();
  const [settleOpen, setSettleOpen] = useState(false);
  const [returnOpen, setReturnOpen] = useState(false);

  const isActive = status !== 'ملغى';
  const canPay = hasPermission(user, 'suppliers.payments-create');
  const canReturn = hasPermission(user, 'transactions.correct');
  const canViewReports = hasPermission(user, 'reports.view') || hasPermission(user, 'suppliers.view');
  const isReturnableType =
    entityType === 'site-movement' ||
    entityType === 'finishing' ||
    entityType === 'excavation' ||
    entityType === 'concrete' ||
    entityType === 'steel';
  const canReturnThis = isActive && canReturn && isReturnableType && totalAmount > 0;

  const canSettleThis =
    isActive &&
    canPay &&
    totalAmount > 0 &&
    (outstandingAmount === undefined || outstandingAmount > 0) &&
    (Boolean(supplierId) || Boolean(contractorId) || entityType === 'site-movement');

  const accountUrl = supplierId
    ? `/emg/suppliers/${supplierId}/projects/${projectId}?sourceType=${encodeURIComponent(entityType)}&sourceId=${entityId}`
    : contractorId
      ? `/emg/contractors/${contractorId}/projects/${projectId}?sourceType=${encodeURIComponent(entityType)}&sourceId=${entityId}`
      : null;

  const buildSettlementContext = (): DirectSettlementContext => {
    if (entityType === 'site-movement' && !supplierId && !contractorId) {
      return {
        kind: 'site-movement',
        projectId,
        description,
        currency,
        totalAmount,
        outstandingAmount,
        siteMovementId: entityId
      };
    }
    if (supplierId) {
      return {
        kind: 'supplier',
        projectId,
        partyId: supplierId,
        partyName,
        description,
        currency,
        totalAmount,
        outstandingAmount,
        invoiceId: entityType === 'supplier-invoice' ? entityId : invoiceId ?? null,
        supplyId: entityType === 'supplier-supply' ? entityId : null,
        sourceEntityType: entityType === 'supplier-supply' || entityType === 'supplier-invoice' ? null : entityType,
        sourceEntityId: entityType === 'supplier-supply' || entityType === 'supplier-invoice' ? null : entityId
      };
    }
    return {
      kind: 'contractor',
      projectId,
      partyId: contractorId,
      partyName,
      description,
      currency,
      totalAmount,
      outstandingAmount,
      siteMovementId: entityType === 'site-movement' ? entityId : null,
      contractorStatementId: entityType === 'contractor-statement' ? entityId : null,
      sourceEntityType: entityType === 'contractor-statement' || entityType === 'site-movement' ? null : entityType,
      sourceEntityId: entityType === 'contractor-statement' || entityType === 'site-movement' ? null : entityId
    };
  };

  if (!canSettleThis && !canReturnThis && (hideAccountLink || !accountUrl || !canViewReports)) {
    return null;
  }

  return (
    <>
      {canSettleThis && (
        <Button
          size="small"
          variant="outlined"
          color="success"
          startIcon={<IconCash size={14} />}
          onClick={() => setSettleOpen(true)}
          sx={{ whiteSpace: 'nowrap' }}
        >
          تسجيل سداد
        </Button>
      )}
      {canReturnThis && (
        <Button
          size="small"
          variant="outlined"
          color="warning"
          startIcon={<IconArrowBackUp size={14} />}
          onClick={() => setReturnOpen(true)}
          sx={{ whiteSpace: 'nowrap' }}
        >
          مرتجع عمل
        </Button>
      )}
      {!hideAccountLink && accountUrl && canViewReports && (
        <Button
          size="small"
          variant="text"
          startIcon={<IconExternalLink size={14} />}
          onClick={() => navigate(accountUrl)}
          sx={{ whiteSpace: 'nowrap' }}
        >
          عرض الحركة في كشف الحساب
        </Button>
      )}

      {settleOpen && (
        <DirectOperationSettlementDialog
          open={settleOpen}
          context={buildSettlementContext()}
          onClose={() => setSettleOpen(false)}
          onSettled={() => {
            setSettleOpen(false);
            onMutated?.();
          }}
        />
      )}
      {returnOpen && isReturnableType && (
        <OperationReturnDialog
          open={returnOpen}
          entityType={entityType}
          entityId={entityId}
          description={description}
          totalAmount={totalAmount}
          currency={currency}
          onClose={() => setReturnOpen(false)}
          onReturned={() => {
            setReturnOpen(false);
            onMutated?.();
          }}
        />
      )}
    </>
  );
}
