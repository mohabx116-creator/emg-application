import { useState } from 'react';
import { Box, Button, Card, CardContent, Stack, Typography } from '@mui/material';
import { Link } from 'react-router-dom';

export type ProjectPortfolioItem = {
  id: number;
  name: string;
  hasFundingConflict: boolean;
};

type ProjectPortfolioListProps = {
  projects: ProjectPortfolioItem[];
  totalProjectCount: number;
  activeProjectCount: number;
  closedProjectCount: number;
};

/** Shared portfolio review list used by administrator and general-manager dashboards. */
export default function ProjectPortfolioList({
  projects,
  totalProjectCount,
  activeProjectCount,
  closedProjectCount
}: ProjectPortfolioListProps) {
  const [expanded, setExpanded] = useState(false);
  const visibleProjects = expanded ? projects : projects.slice(0, 6);
  const hasMore = projects.length > 6;

  return (
    <Card
      data-testid="dashboard-project-portfolio"
      variant="outlined"
      dir="rtl"
      sx={{ mt: 1.5, borderRadius: 2.5, borderColor: 'warning.light', bgcolor: 'warning.lighter' }}
    >
      <CardContent sx={{ p: { xs: 1.5, sm: 2 }, '&:last-child': { pb: { xs: 1.5, sm: 2 } } }}>
        <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'flex-start', sm: 'center' }} spacing={1} sx={{ mb: 1.25 }}>
          <Box>
            <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
              بيانات التمويل تحتاج مراجعة
            </Typography>
            <Typography variant="caption" color="text.secondary" sx={{ display: 'block' }}>
              {projects.length} مشروعاً يحتاج مراجعة · إجمالي المشاريع المصرح بها {totalProjectCount} ({activeProjectCount} نشط، {closedProjectCount} مغلق)
            </Typography>
          </Box>
          <Button component={Link} to="/emg/projects" size="small" variant="outlined" sx={{ flexShrink: 0, fontWeight: 700 }}>
            عرض كل المشاريع
          </Button>
        </Stack>

        <Box
          component="ul"
          sx={{
            display: 'grid',
            gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, minmax(0, 1fr))', lg: 'repeat(3, minmax(0, 1fr))' },
            gap: 1,
            listStyle: 'none',
            p: 0,
            m: 0
          }}
        >
          {visibleProjects.map((project) => (
            <Box component="li" key={project.id} sx={{ minWidth: 0 }}>
              <Button
                component={Link}
                to={`/emg/projects/${project.id}`}
                variant="text"
                sx={{
                  width: '100%',
                  minWidth: 0,
                  minHeight: 48,
                  px: 1.25,
                  py: 0.75,
                  justifyContent: 'flex-start',
                  textAlign: 'start',
                  flexDirection: 'column',
                  alignItems: 'flex-start',
                  color: 'text.primary',
                  bgcolor: 'background.paper',
                  border: 1,
                  borderColor: 'divider',
                  borderRadius: 1.5,
                  whiteSpace: 'normal',
                  overflowWrap: 'anywhere',
                  lineHeight: 1.45,
                  '&:hover': { borderColor: 'primary.main', bgcolor: 'action.hover' }
                }}
              >
                <Typography component="span" variant="body2" sx={{ fontWeight: 700, overflowWrap: 'anywhere' }}>
                  {project.name}
                </Typography>
                {project.hasFundingConflict && (
                  <Typography component="span" variant="caption" color="warning.dark">
                    تعارض فعلي في إسناد التمويل التاريخي
                  </Typography>
                )}
              </Button>
            </Box>
          ))}
        </Box>

        {hasMore && (
          <Button size="small" onClick={() => setExpanded((value) => !value)} sx={{ mt: 1, fontWeight: 700 }}>
            {expanded ? 'عرض عدد أقل' : `عرض باقي المشاريع (${projects.length - 6})`}
          </Button>
        )}
      </CardContent>
    </Card>
  );
}
