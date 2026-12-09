import { useEffect, useState } from 'react';

const NON_TEXT_INPUT_TYPES = new Set([
  'button',
  'checkbox',
  'color',
  'file',
  'hidden',
  'image',
  'radio',
  'range',
  'reset',
  'submit'
]);

function isEditableElement(target: EventTarget | null): boolean {
  if (!(target instanceof HTMLElement)) return false;
  if (target.isContentEditable) return true;
  if (target.tagName === 'TEXTAREA') return true;
  if (target.tagName === 'INPUT') {
    const type = ((target as HTMLInputElement).type || 'text').toLowerCase();
    return !NON_TEXT_INPUT_TYPES.has(type);
  }
  return false;
}

/**
 * Detects whether a mobile virtual keyboard is actually open on iOS Safari and Android Chrome
 * using `window.visualViewport` height shrinkage (never hides the footer when no virtual keyboard
 * is open, such as desktop, hardware keyboards, or when the keyboard is dismissed via Back/Done).
 */
export default function useVirtualKeyboardOpen(enabled: boolean): boolean {
  const [keyboardOpen, setKeyboardOpen] = useState(false);

  useEffect(() => {
    if (!enabled || typeof window === 'undefined' || !window.visualViewport) {
      setKeyboardOpen(false);
      return;
    }

    const vv = window.visualViewport;
    let baselineHeight = Math.max(window.innerHeight, vv.height);
    let settleTimer: number | undefined;

    const clearSettleTimer = () => {
      if (settleTimer !== undefined) {
        window.clearTimeout(settleTimer);
        settleTimer = undefined;
      }
    };

    const syncFromViewport = () => {
      const currentHeight = vv.height;
      if (currentHeight > baselineHeight) {
        baselineHeight = currentHeight;
      }
      const heightDelta = baselineHeight - currentHeight;
      const shrunk = heightDelta > 120 || (baselineHeight > 0 && currentHeight < baselineHeight * 0.8);
      setKeyboardOpen(shrunk && isEditableElement(document.activeElement));
    };

    const scheduleSync = () => {
      clearSettleTimer();
      syncFromViewport();
      // Re-check after iOS Safari / Android Chrome keyboard animation settles.
      settleTimer = window.setTimeout(syncFromViewport, 180);
    };

    const onOrientationChange = () => {
      baselineHeight = Math.max(window.innerHeight, vv.height);
      scheduleSync();
    };

    vv.addEventListener('resize', syncFromViewport);
    vv.addEventListener('scroll', syncFromViewport);
    document.addEventListener('focusin', scheduleSync, true);
    document.addEventListener('focusout', scheduleSync, true);
    window.addEventListener('orientationchange', onOrientationChange);

    return () => {
      clearSettleTimer();
      vv.removeEventListener('resize', syncFromViewport);
      vv.removeEventListener('scroll', syncFromViewport);
      document.removeEventListener('focusin', scheduleSync, true);
      document.removeEventListener('focusout', scheduleSync, true);
      window.removeEventListener('orientationchange', onOrientationChange);
    };
  }, [enabled]);

  return keyboardOpen;
}
