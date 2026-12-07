import { useParams } from 'react-router-dom';
import PartyProjectsTable from './PartyProjectsTable';

export default function SupplierAccountPage() {
  const { supplierId } = useParams();
  return <PartyProjectsTable kind="supplier" partyId={Number(supplierId)} />;
}
