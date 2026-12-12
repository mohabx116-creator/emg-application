import { useSearchParams } from 'react-router-dom';
import { Box, Stack, Tab, Tabs, Typography } from '@mui/material';
import { IconHelmet, IconTruckDelivery } from '@tabler/icons-react';
import PartiesAccountTable from './PartiesAccountTable';

export default function PartiesHubPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const activeTab = searchParams.get('tab') === 'suppliers' ? 'suppliers' : 'contractors';

  const handleTabChange = (_: unknown, next: 'contractors' | 'suppliers') => {
    const updated = new URLSearchParams(searchParams);
    updated.set('tab', next);
    setSearchParams(updated, { replace: true });
  };

  return (
    <Box sx={{ pb: 4 }}>
      <Stack spacing={1.5} sx={{ mb: 2 }}>
        <Box>
          <Typography variant="h2" sx={{ fontWeight: 850 }}>
            المقاولون والموردون
          </Typography>
          <Typography variant="body2" color="text.secondary">
            إدارة حسابات المقاولين والموردين ومتابعة الأرصدة المستحقة حسب المشروع والعملة
          </Typography>
        </Box>

        <Tabs
          value={activeTab}
          onChange={handleTabChange}
          variant="scrollable"
          scrollButtons="auto"
          sx={{ borderBottom: 1, borderColor: 'divider' }}
        >
          <Tab
            value="contractors"
            label="المقاولون"
            icon={<IconHelmet size={18} />}
            iconPosition="start"
            sx={{ fontWeight: 800, minHeight: 46 }}
          />
          <Tab
            value="suppliers"
            label="الموردون"
            icon={<IconTruckDelivery size={18} />}
            iconPosition="start"
            sx={{ fontWeight: 800, minHeight: 46 }}
          />
        </Tabs>
      </Stack>

      {activeTab === 'contractors' ? (
        <PartiesAccountTable
          kind="contractor"
          title="دليل المقاولين"
          subtitle="المقاولون المرتبطون بالمشروعات المصرح بها وأرصدتهم المستحقة حسب العملة"
        />
      ) : (
        <PartiesAccountTable
          kind="supplier"
          title="دليل الموردين"
          subtitle="الموردون المرتبطون بالمشروعات المصرح بها وأرصدتهم المستحقة حسب العملة"
        />
      )}
    </Box>
  );
}
