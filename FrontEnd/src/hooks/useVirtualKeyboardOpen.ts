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
 * Detects whether a mobile virtual keyboard is open on iOS Safari and Android Chrome.
 * Always returns false when `enabled` is false (desktop/tablet).
 */
export default function useVirtualKeyboardOpen(enabled: boolean): boolean {
  const [keyboardOpen, setKeyboardOpen] = useState(false);

  useEffect(() => {
    if (!enabled || typeof window === 'undefined') {
      setKeyboardOpen(false);
      return;
    }

    let baselineHeight = window.visualViewport?.height ?? window.innerHeight;
    let blurTimer: number | undefined;

    const clearBlurTimer = () => {
      if (blurTimer !== undefined) {
        window.clearTimeout(blurTimer);
        blurTimer = undefined;
      }
    };

    const syncFromViewport = () => {
      const vvHeight = window.visualViewport?.height ?? window.innerHeight;
      if (vvHeight > baselineHeight) {
        baselineHeight = vvHeight;
      }
      const heightDelta = baselineHeight - vvHeight;
      const shrunk = heightDelta > 120 || (baselineHeight > 0 && vvHeight < baselineHeight * 0.8);
      const editableFocused = isEditableElement(document.activeElement);
      setKeyboardOpen(shrunk || editableFocused);
    };

    const onFocusIn = (event: FocusEvent) => {
      clearBlurTimer();
      if (isEditableElement(event.target)) {
        setKeyboardOpen(true);
      }
    };

    const onFocusOut = () => {
      clearBlurTimer();
      // Small settle delay avoids footer flicker when moving focus directly between two inputs.
      blurTimer = window.setTimeout(() => {
        const editableFocused = isEditableElement(document.activeElement);
        const vvHeight = window.visualViewport?.height ?? window.innerHeight;
        const shrunk = baselineHeight - vvHeight > 120;
        setKeyboardOpen(editableFocused || shrunk);
      }, 140);
    };

    const onOrientationChange = () => {
      baselineHeight = window.visualViewport?.height ?? window.innerHeight;
      syncFromViewport();
    };

    document.addEventListener('focusin', onFocusIn, true);
    document.addEventListener('focusout', onFocusOut, true);
    window.addEventListener('orientationchange', onOrientationChange);
    window.visualViewport?.addEventListener('resize', syncFromViewport);

    return () => {
      clearBlurTimer();
      document.removeEventListener('focusin', onFocusIn, true);
      document.removeEventListener('focusout', onFocusOut, true);
      window.removeEventListener('orientationchange', onOrientationChange);
      window.visualViewport?.removeEventListener('resize', syncFromViewport);
    };
  }, [enabled]);

  return keyboardOpen;
}
