import { useEffect, ReactElement } from 'react';
import router from 'routes';

// ==============================|| NAVIGATION SCROLL TO TOP ||============================== //

function resetScrollTop() {
  window.scrollTo({ top: 0, left: 0, behavior: 'auto' });
  if (document.documentElement) {
    document.documentElement.scrollTop = 0;
  }
  if (document.body) {
    document.body.scrollTop = 0;
  }
  const mainEl = document.querySelector('main');
  if (mainEl && mainEl.scrollTop > 0) {
    mainEl.scrollTop = 0;
  }
}

export default function NavigationScroll({ children }: { children: ReactElement | null }) {
  useEffect(() => {
    resetScrollTop();
    let lastPathname = router.state.location.pathname;

    const unsubscribe = router.subscribe((state) => {
      if (state.navigation.state !== 'idle') return;
      const nextPathname = state.location.pathname;
      if (nextPathname === lastPathname) return;
      lastPathname = nextPathname;

      // Preserve browser Back/Forward scroll restoration on POP navigations.
      if (state.historyAction === 'POP') return;
      requestAnimationFrame(() => resetScrollTop());
    });

    return () => {
      unsubscribe();
    };
  }, []);

  return children || null;
}
