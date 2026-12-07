import { useParams } from 'react-router-dom';
import PartyProjectsTable from './PartyProjectsTable';

export default function ContractorAccountPage() {
  const { contractorId } = useParams();
  return <PartyProjectsTable kind="contractor" partyId={Number(contractorId)} />;
}
