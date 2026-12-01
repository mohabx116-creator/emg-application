import { FormEvent, useEffect, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Card,
  CardActionArea,
  CardContent,
  Checkbox,
  Chip,
  CircularProgress,
  Collapse,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  FormControl,
  FormControlLabel,
  Grid,
  IconButton,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  Step,
  StepLabel,
  Stepper,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import {
  IconArrowLeft,
  IconArrowRight,
  IconCheck,
  IconChevronDown,
  IconChevronUp,
  IconPaint,
  IconPlus,
  IconSettings,
  IconWall,
  IconX
} from '@tabler/icons-react';
import { createEmgProject, EmgProject, EmgProjectType, EmgUser, getEmgUsers } from 'api/emg';
import { withAlpha } from 'utils/colorUtils';

const STRUCTURAL_SECTIONS = ['أعمال الموقع', 'الحفر', 'الخرسانة', 'الحديد'];
const FINISHING_SECTIONS = ['أعمال الموقع', 'الجبس', 'السباكة', 'الكهرباء', 'المحارة', 'الأرضيات'];

type Props = {
  open: boolean;
  isRtl: boolean;
  canSelectAssignee: boolean;
  canCustomCode: boolean;
  canManageSections: boolean;
  onClose: () => void;
  onCreated: (project: EmgProject, assigneeName?: string) => void;
};

export default function ProjectCreateWizard({
  open,
  isRtl,
  canSelectAssignee,
  canCustomCode,
  canManageSections,
  onClose,
  onCreated
}: Props) {
  const theme = useTheme();
  const fullScreen = useMediaQuery(theme.breakpoints.down('sm'));

  const [step, setStep] = useState<0 | 1>(0);
  const [projectType, setProjectType] = useState<EmgProjectType | null>(null);
  const [name, setName] = useState('');
  const [clientName, setClientName] = useState('');
  const [clientIsOwnerAndPayer, setClientIsOwnerAndPayer] = useState(true);
  const [ownerName, setOwnerName] = useState('');
  const [payerName, setPayerName] = useState('');
  const [location, setLocation] = useState('');
  const [officeSharePercentage, setOfficeSharePercentage] = useState('5');
  const [engineerId, setEngineerId] = useState('');
  const [assignees, setAssignees] = useState<EmgUser[] | 'loading' | 'failed'>('loading');

  // Advanced settings (authorized users only)
  const [advancedOpen, setAdvancedOpen] = useState(false);
  const [customCode, setCustomCode] = useState('');
  const [customSectionInput, setCustomSectionInput] = useState('');
  const [extraSections, setExtraSections] = useState<string[]>([]);

  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    setStep(0);
    setProjectType(null);
    setName('');
    setClientName('');
    setClientIsOwnerAndPayer(true);
    setOwnerName('');
    setPayerName('');
    setLocation('');
    setOfficeSharePercentage('5');
    setEngineerId('');
    setAdvancedOpen(false);
    setCustomCode('');
    setCustomSectionInput('');
    setExtraSections([]);
    setError(null);
  }, [open]);

  useEffect(() => {
    if (!open || !canSelectAssignee) return;
    let active = true;
    setAssignees('loading');
    getEmgUsers()
      .then((users) => {
        if (active) {
          setAssignees(
            users.filter((u) => u.isActive && u.roles.some((r) => r === 'engineer' || r === 'project_manager'))
          );
        }
      })
      .catch(() => {
        if (active) setAssignees('failed');
      });
    return () => {
      active = false;
    };
  }, [open, canSelectAssignee]);

  const defaultSections = projectType === 'Finishing' ? FINISHING_SECTIONS : projectType === 'Structural' ? STRUCTURAL_SECTIONS : [];

  const addExtraSection = () => {
    const trimmed = customSectionInput.trim();
    if (!trimmed) return;
    if (defaultSections.includes(trimmed) || extraSections.includes(trimmed)) {
      setCustomSectionInput('');
      return;
    }
    setExtraSections((prev) => [...prev, trimmed]);
    setCustomSectionInput('');
  };

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    if (saving || !projectType) return;

    if (!name.trim()) {
      setError('اسم المشروع مطلوب.');
      return;
    }
    if (!clientName.trim()) {
      setError('اسم العميل مطلوب.');
      return;
    }
    const share = Number(officeSharePercentage);
    if (!Number.isFinite(share) || share < 0 || share > 100) {
      setError('نسبة المكتب يجب أن تكون بين 0 و 100.');
      return;
    }

    setSaving(true);
    setError(null);
    try {
      const selectedAssignee =
        canSelectAssignee && Array.isArray(assignees)
          ? assignees.find((u) => String(u.id) === engineerId)
          : undefined;

      const enabledSections =
        canManageSections && extraSections.length > 0 ? [...defaultSections, ...extraSections] : undefined;

      const created = await createEmgProject({
        name: name.trim(),
        code: canCustomCode && customCode.trim() ? customCode.trim() : null,
        projectType,
        clientName: clientName.trim(),
        ownerName: clientIsOwnerAndPayer ? clientName.trim() : ownerName.trim() || null,
        payerName: clientIsOwnerAndPayer ? clientName.trim() : payerName.trim() || null,
        location: location.trim() || null,
        status: 'نشط',
        officeSharePercentage: share,
        engineerId: selectedAssignee ? selectedAssignee.id : null,
        enabledSections
      });
      onCreated(created, selectedAssignee?.displayName);
      onClose();
    } catch (err: any) {
      const msg = err?.response?.data?.message || err?.message;
      setError(typeof msg === 'string' && msg.trim() ? msg : 'تعذر إنشاء المشروع. يرجى مراجعة البيانات والصلاحيات.');
    } finally {
      setSaving(false);
    }
  };

  const typeCards: Array<{
    type: EmgProjectType;
    title: string;
    subtitle: string;
    sections: string[];
    icon: React.ReactNode;
    accent: string;
  }> = [
    {
      type: 'Structural',
      title: 'مشروع خرسانات',
      subtitle: 'مشاريع الإنشاءات الهيكلية: الحفر، الخرسانة، الحديد، وأعمال الموقع اليومية.',
      sections: STRUCTURAL_SECTIONS,
      icon: <IconWall size={30} stroke={1.8} />,
      accent: theme.vars.palette.primary.main
    },
    {
      type: 'Finishing',
      title: 'مشروع تشطيبات',
      subtitle: 'مشاريع التشطيب المتكامل: الجبس، السباكة، الكهرباء، المحارة، الأرضيات، وأعمال الموقع.',
      sections: FINISHING_SECTIONS,
      icon: <IconPaint size={30} stroke={1.8} />,
      accent: theme.vars.palette.secondary.main
    }
  ];

  return (
    <Dialog
      open={open}
      onClose={() => !saving && onClose()}
      fullWidth
      maxWidth="md"
      fullScreen={fullScreen}
      scroll="paper"
      aria-labelledby="create-project-wizard-title"
    >
      <Box component="form" onSubmit={handleSubmit} dir={isRtl ? 'rtl' : 'ltr'}>
        <DialogTitle
          id="create-project-wizard-title"
          sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', pb: 1.5 }}
        >
          <Box>
            <Typography variant="h3" sx={{ fontWeight: 800 }}>
              إنشاء مشروع جديد
            </Typography>
            <Typography variant="caption" color="text.secondary">
              {step === 0 ? 'الخطوة 1 من 2 — اختر نوع المشروع لتفعيل أقسام التنفيذ المناسبة' : 'الخطوة 2 من 2 — أدخل البيانات الأساسية للمشروع'}
            </Typography>
          </Box>
          <IconButton aria-label="إغلاق" onClick={onClose} disabled={saving} size="small">
            <IconX size={20} />
          </IconButton>
        </DialogTitle>

        <Box sx={{ px: 3, pb: 2 }}>
          <Stepper activeStep={step} alternativeLabel>
            <Step>
              <StepLabel>نوع المشروع</StepLabel>
            </Step>
            <Step>
              <StepLabel>البيانات الأساسية</StepLabel>
            </Step>
          </Stepper>
        </Box>

        <DialogContent dividers sx={{ py: 2.5 }}>
          {error && (
            <Alert severity="error" sx={{ mb: 2, borderRadius: 2 }} onClose={() => setError(null)}>
              {error}
            </Alert>
          )}

          {step === 0 ? (
            <Grid container spacing={2.5}>
              {typeCards.map((card) => {
                const selected = projectType === card.type;
                return (
                  <Grid key={card.type} size={{ xs: 12, sm: 6 }}>
                    <Card
                      variant="outlined"
                      sx={{
                        height: '100%',
                        borderRadius: 3,
                        borderWidth: selected ? 2 : 1,
                        borderColor: selected ? card.accent : 'divider',
                        bgcolor: selected ? withAlpha(card.accent, 0.06) : 'background.paper',
                        boxShadow: selected ? theme.shadows[4] : theme.shadows[1],
                        transition: 'all 160ms ease',
                        '&:hover': {
                          borderColor: card.accent,
                          transform: 'translateY(-2px)',
                          boxShadow: theme.shadows[4]
                        }
                      }}
                    >
                      <CardActionArea
                        onClick={() => {
                          setProjectType(card.type);
                          setExtraSections([]);
                          setError(null);
                        }}
                        sx={{ height: '100%', p: 2.5, display: 'flex', flexDirection: 'column', alignItems: 'stretch', justifyContent: 'flex-start' }}
                      >
                        <CardContent sx={{ p: 0, '&:last-child': { pb: 0 }, width: '100%' }}>
                          <Stack direction="row" justifyContent="space-between" alignItems="flex-start" sx={{ mb: 1.5 }}>
                            <Box
                              sx={{
                                width: 54,
                                height: 54,
                                borderRadius: 2.5,
                                display: 'grid',
                                placeItems: 'center',
                                bgcolor: withAlpha(card.accent, 0.14),
                                color: card.accent
                              }}
                            >
                              {card.icon}
                            </Box>
                            {selected && (
                              <Chip
                                size="small"
                                icon={<IconCheck size={14} />}
                                label="محدد"
                                color={card.type === 'Finishing' ? 'secondary' : 'primary'}
                                sx={{ fontWeight: 700 }}
                              />
                            )}
                          </Stack>

                          <Typography variant="h3" sx={{ fontWeight: 850, mb: 0.75 }}>
                            {card.title}
                          </Typography>
                          <Typography variant="body2" color="text.secondary" sx={{ mb: 2, minHeight: 42 }}>
                            {card.subtitle}
                          </Typography>

                          <Divider sx={{ mb: 1.5 }} />
                          <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700, display: 'block', mb: 1 }}>
                            أقسام التنفيذ الافتراضية:
                          </Typography>
                          <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
                            {card.sections.map((sec) => (
                              <Chip
                                key={sec}
                                size="small"
                                label={sec}
                                variant={selected ? 'filled' : 'outlined'}
                                color={selected ? (card.type === 'Finishing' ? 'secondary' : 'primary') : 'default'}
                                sx={{ fontWeight: 600 }}
                              />
                            ))}
                          </Stack>
                        </CardContent>
                      </CardActionArea>
                    </Card>
                  </Grid>
                );
              })}
            </Grid>
          ) : (
            <Stack spacing={2.25}>
              <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
                <Chip
                  size="small"
                  color={projectType === 'Finishing' ? 'secondary' : 'primary'}
                  label={projectType === 'Finishing' ? 'مشروع تشطيبات' : 'مشروع خرسانات'}
                  sx={{ fontWeight: 800 }}
                />
                <Typography variant="caption" color="text.secondary">
                  سيتم إنشاء كود المشروع تلقائياً، وتفعيل الحالة «نشط»، وتهيئة أقسام التنفيذ دون أي قيود مالية افتراضية.
                </Typography>
              </Stack>

              <Grid container spacing={2}>
                <Grid size={{ xs: 12, sm: 7 }}>
                  <TextField
                    required
                    fullWidth
                    label="اسم المشروع"
                    placeholder="مثال: تشطيب فيلا التجمع الخامس"
                    value={name}
                    onChange={(e) => setName(e.target.value)}
                    disabled={saving}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 5 }}>
                  <TextField
                    required
                    fullWidth
                    label="اسم العميل"
                    placeholder="اسم العميل الرئيسي"
                    value={clientName}
                    onChange={(e) => setClientName(e.target.value)}
                    disabled={saving}
                  />
                </Grid>

                <Grid size={{ xs: 12 }}>
                  <FormControlLabel
                    control={
                      <Checkbox
                        checked={clientIsOwnerAndPayer}
                        onChange={(e) => setClientIsOwnerAndPayer(e.target.checked)}
                        disabled={saving}
                      />
                    }
                    label={<Typography variant="body2" fontWeight={700}>العميل هو المالك والدافع</Typography>}
                  />
                </Grid>

                {!clientIsOwnerAndPayer && (
                  <>
                    <Grid size={{ xs: 12, sm: 6 }}>
                      <TextField
                        fullWidth
                        label="اسم المالك"
                        value={ownerName}
                        onChange={(e) => setOwnerName(e.target.value)}
                        disabled={saving}
                      />
                    </Grid>
                    <Grid size={{ xs: 12, sm: 6 }}>
                      <TextField
                        fullWidth
                        label="اسم الدافع"
                        value={payerName}
                        onChange={(e) => setPayerName(e.target.value)}
                        disabled={saving}
                      />
                    </Grid>
                  </>
                )}

                <Grid size={{ xs: 12, sm: 6 }}>
                  <TextField
                    fullWidth
                    label="موقع المشروع"
                    placeholder="المدينة / المنطقة"
                    value={location}
                    onChange={(e) => setLocation(e.target.value)}
                    disabled={saving}
                  />
                </Grid>

                <Grid size={{ xs: 12, sm: 6 }}>
                  <TextField
                    fullWidth
                    type="number"
                    label="نسبة أتعاب المكتب %"
                    value={officeSharePercentage}
                    onChange={(e) => setOfficeSharePercentage(e.target.value)}
                    disabled={saving}
                    slotProps={{ htmlInput: { min: 0, max: 100, step: 0.01, inputMode: 'decimal' } }}
                  />
                </Grid>

                {canSelectAssignee && (
                  <Grid size={{ xs: 12 }}>
                    {assignees === 'loading' ? (
                      <Typography variant="body2" color="text.secondary">
                        جاري تحميل قائمة المهندسين...
                      </Typography>
                    ) : assignees === 'failed' ? (
                      <Alert severity="warning" sx={{ borderRadius: 2 }}>
                        تعذر تحميل قائمة المهندسين. يمكنك إنشاء المشروع وتعيين المهندس لاحقاً.
                      </Alert>
                    ) : (
                      <FormControl fullWidth disabled={saving}>
                        <InputLabel id="wizard-engineer-label">المهندس المسؤول (اختياري)</InputLabel>
                        <Select
                          labelId="wizard-engineer-label"
                          label="المهندس المسؤول (اختياري)"
                          value={engineerId}
                          onChange={(e) => setEngineerId(e.target.value)}
                        >
                          <MenuItem value="">تعيين لاحقاً</MenuItem>
                          {assignees.map((u) => (
                            <MenuItem key={u.id} value={String(u.id)}>
                              {u.displayName} ({u.userName})
                            </MenuItem>
                          ))}
                        </Select>
                      </FormControl>
                    )}
                  </Grid>
                )}
              </Grid>

              {(canCustomCode || canManageSections) && (
                <Box sx={{ border: '1px solid', borderColor: 'divider', borderRadius: 2.5, p: 1.5 }}>
                  <Button
                    type="button"
                    size="small"
                    color="inherit"
                    startIcon={<IconSettings size={16} />}
                    endIcon={advancedOpen ? <IconChevronUp size={16} /> : <IconChevronDown size={16} />}
                    onClick={() => setAdvancedOpen((prev) => !prev)}
                    sx={{ fontWeight: 700 }}
                  >
                    إعدادات متقدمة (للمستخدمين المصرح لهم)
                  </Button>
                  <Collapse in={advancedOpen}>
                    <Stack spacing={2} sx={{ mt: 2 }}>
                      {canCustomCode && (
                        <TextField
                          fullWidth
                          size="small"
                          label="كود مشروع مخصص (اختياري)"
                          placeholder="اتركه فارغاً لتوليد كود تلقائي فريد PRJ-..."
                          value={customCode}
                          onChange={(e) => setCustomCode(e.target.value)}
                          disabled={saving}
                        />
                      )}
                      {canManageSections && (
                        <Box>
                          <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700, display: 'block', mb: 1 }}>
                            إضافة أقسام تنفيذ مخصصة بجانب الأقسام الافتراضية:
                          </Typography>
                          <Stack direction="row" spacing={1} sx={{ mb: 1 }}>
                            <TextField
                              size="small"
                              fullWidth
                              placeholder="مثال: أعمال لاندسكيب أو ألوميتال"
                              value={customSectionInput}
                              onChange={(e) => setCustomSectionInput(e.target.value)}
                              onKeyDown={(e) => {
                                if (e.key === 'Enter') {
                                  e.preventDefault();
                                  addExtraSection();
                                }
                              }}
                              disabled={saving}
                            />
                            <Button type="button" variant="outlined" onClick={addExtraSection} startIcon={<IconPlus size={15} />}>
                              إضافة
                            </Button>
                          </Stack>
                          <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
                            {defaultSections.map((sec) => (
                              <Chip key={sec} size="small" label={sec} variant="outlined" />
                            ))}
                            {extraSections.map((sec) => (
                              <Chip
                                key={sec}
                                size="small"
                                label={sec}
                                color="secondary"
                                onDelete={() => setExtraSections((prev) => prev.filter((x) => x !== sec))}
                              />
                            ))}
                          </Stack>
                        </Box>
                      )}
                    </Stack>
                  </Collapse>
                </Box>
              )}
            </Stack>
          )}
        </DialogContent>

        <DialogActions sx={{ px: 3, py: 2, justifyContent: 'space-between' }}>
          <Box>
            {step === 1 && (
              <Button
                type="button"
                color="inherit"
                disabled={saving}
                startIcon={isRtl ? <IconArrowRight size={17} /> : <IconArrowLeft size={17} />}
                onClick={() => {
                  setStep(0);
                  setError(null);
                }}
              >
                رجوع لاختيار النوع
              </Button>
            )}
          </Box>
          <Stack direction="row" spacing={1}>
            <Button type="button" onClick={onClose} disabled={saving} color="inherit">
              إلغاء
            </Button>
            {step === 0 ? (
              <Button
                type="button"
                variant="contained"
                disabled={!projectType}
                onClick={() => setStep(1)}
                endIcon={isRtl ? <IconArrowLeft size={17} /> : <IconArrowRight size={17} />}
                sx={{ fontWeight: 700, borderRadius: 2 }}
              >
                التالي
              </Button>
            ) : (
              <Button
                type="submit"
                variant="contained"
                color={projectType === 'Finishing' ? 'secondary' : 'primary'}
                disabled={saving}
                startIcon={saving ? <CircularProgress size={16} color="inherit" /> : <IconCheck size={17} />}
                sx={{ fontWeight: 700, borderRadius: 2, px: 3 }}
              >
                {saving ? 'جاري الإنشاء...' : 'إنشاء المشروع'}
              </Button>
            )}
          </Stack>
        </DialogActions>
      </Box>
    </Dialog>
  );
}
