import { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  Chip,
  Skeleton,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Typography
} from '@mui/material';
import MainCard from 'ui-component/cards/MainCard';
import { EmgProjectOutstandingLiability, getEmgProjectOutstandingLiabilities } from 'api/emg';
import { formatEmgMoney } from 'utils/emgFormatting';

export default function ProjectOutstandingLiabilitiesCard({ projectId }: { projectId: number }) {
  const navigate = useNavigate();
  const [rows, setRows] = useState<EmgProjectOutstandingLiability[]>([]);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    let active = true;
    setLoading(true);
    getEmgProjectOutstandingLiabilities(projectId)
      .then((data) => {
        if (active) setRows(data);
      })
      .catch(() => {
        if (active) setRows([]);
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [projectId]);

  if (!loading && rows.length === 0) return null;

  return (
    <MainCard title={`المستحقات القائمة للموردين والمقاولين (${rows.length})`} sx={{ borderRadius: 3 }}>
      {loading ? (
        <Skeleton variant="rounded" height={96} sx={{ borderRadius: 2 }} />
      ) : (
        <TableContainer>
          <Table size="small">
            <TableHead>
              <TableRow>
                <TableCell sx={{ fontWeight: 800 }}>الطرف</TableCell>
                <TableCell sx={{ fontWeight: 800 }}>النوع</TableCell>
                <TableCell align="right" sx={{ fontWeight: 800 }}>
                  المستحق
                </TableCell>
                <TableCell align="center" sx={{ fontWeight: 800 }}>
                  العملة
                </TableCell>
              </TableRow>
            </TableHead>
            <TableBody>
              {rows.map((row) => (
                <TableRow
                  key={`${row.partyType}-${row.partyId}-${row.currency}`}
                  hover
                  onClick={() =>
                    navigate(
                      row.partyType === 'contractor'
                        ? `/emg/contractors/${row.partyId}/projects/${projectId}`
                        : `/emg/suppliers/${row.partyId}/projects/${projectId}`
                    )
                  }
                  sx={{ cursor: 'pointer' }}
                >
                  <TableCell>
                    <Typography variant="body2" sx={{ fontWeight: 700 }}>
                      {row.partyName}
                    </Typography>
                  </TableCell>
                  <TableCell>
                    <Chip
                      size="small"
                      variant="outlined"
                      color={row.partyType === 'contractor' ? 'secondary' : 'primary'}
                      label={row.partyType === 'contractor' ? 'مقاول' : 'مورد'}
                      sx={{ fontWeight: 700 }}
                    />
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800, color: 'warning.dark', fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
                    {formatEmgMoney(row.outstandingAmount, row.currency === 'EGP' ? 'ج.م' : row.currency)}
                  </TableCell>
                  <TableCell align="center">
                    <Chip size="small" label={row.currency} sx={{ fontWeight: 700 }} />
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </TableContainer>
      )}
    </MainCard>
  );
}
