// material-ui
import LinearProgress from '@mui/material/LinearProgress';
import Box from '@mui/material/Box';

// ==============================|| LOADER ||============================== //

export default function Loader() {
  return (
    <Box sx={{ position: 'fixed', top: 0, left: 0, zIndex: (t) => t.zIndex.drawer + 30, width: '100%' }}>
      <LinearProgress color="primary" />
    </Box>
  );
}
