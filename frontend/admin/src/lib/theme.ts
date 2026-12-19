import { useEffect, useState } from 'react';

/*
 * Light or dark. With no choice made, the page follows the system setting (the CSS media query). A choice from the
 * top-bar button is stored and set as <html data-theme>, which overrides the system in both directions.
 * public/theme-init.js applies a stored choice before the first paint, so the page does not flash the wrong colours.
 *
 * Switching cross-fades the whole page: a View Transition where the browser has them, otherwise a short colour
 * transition on every element (html.theme-fading in styles.css). Clicks during a fade only move the target, and the
 * page fades on to the last choice once the current fade ends, so fast clicking never makes it jump. With the system's
 * reduced-motion setting the switch is instant. Same code and storage key as frontend/web/src/lib/theme.ts; the two apps run on
 * different origins, so each keeps its own choice.
 */
export type Theme = 'light' | 'dark';

const STORAGE_KEY = 'findback-theme';
/** Keep in step with the fade duration in styles.css. */
const FADE_MS = 450;
const systemDark = () => window.matchMedia('(prefers-color-scheme: dark)');

function storedTheme(): Theme | null {
  try {
    const v = localStorage.getItem(STORAGE_KEY);
    return v === 'light' || v === 'dark' ? v : null;
  } catch {
    return null;
  }
}

function activeTheme(): Theme {
  return storedTheme() ?? (systemDark().matches ? 'dark' : 'light');
}

/** The theme the page shows right now. */
function shownTheme(): Theme {
  return (document.documentElement.dataset.theme as Theme | undefined) ?? activeTheme();
}

/** The last theme asked for with the button; the page is showing it or fading towards it. */
let target: Theme | null = null;
let fading = false;

function apply(theme: Theme) {
  document.documentElement.dataset.theme = theme;
  try {
    localStorage.setItem(STORAGE_KEY, theme);
  } catch {
    /* private mode: the choice lasts for this page only */
  }
  window.dispatchEvent(new CustomEvent('findback:theme', { detail: theme }));
}

type TransitionDocument = Document & { startViewTransition?: (update: () => void) => { finished: Promise<void> } };

/**
 * While a View Transition runs, the browser sends every click to <html> instead of the element under the pointer, so
 * a second click on the switch would be lost. Such a click on a switch's area ([data-theme-toggle]) still counts.
 * (Clicks that reach the switch itself, and keyboard presses, go through its own handler as usual.)
 */
function clickDuringFade(e: MouseEvent) {
  if (e.target !== document.documentElement) return;
  for (const el of document.querySelectorAll<HTMLElement>('[data-theme-toggle]')) {
    const r = el.getBoundingClientRect();
    if (e.clientX >= r.left && e.clientX <= r.right && e.clientY >= r.top && e.clientY <= r.bottom) {
      setTheme((target ?? shownTheme()) === 'dark' ? 'light' : 'dark');
      return;
    }
  }
}

function step() {
  if (fading || target === null || target === shownTheme()) return;
  const theme = target;
  if (window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
    apply(theme);
    return;
  }
  fading = true;
  const doc = document as TransitionDocument;
  if (typeof doc.startViewTransition === 'function') {
    document.addEventListener('click', clickDuringFade);
    const done = () => {
      document.removeEventListener('click', clickDuringFade);
      fading = false;
      step();
    };
    doc.startViewTransition(() => apply(theme)).finished.then(done, done);
  } else {
    const root = document.documentElement;
    root.classList.add('theme-fading');
    apply(theme);
    window.setTimeout(() => {
      root.classList.remove('theme-fading');
      fading = false;
      step();
    }, FADE_MS);
  }
}

export function setTheme(theme: Theme) {
  target = theme;
  window.dispatchEvent(new CustomEvent('findback:theme-target', { detail: theme }));
  step();
}

/** The theme in use (or being faded to), updated by the button or, with no stored choice, by the system setting. */
export function useTheme(): Theme {
  const [theme, set] = useState<Theme>(() => target ?? shownTheme());
  useEffect(() => {
    const update = () => set(target ?? shownTheme());
    const m = systemDark();
    m.addEventListener('change', update);
    window.addEventListener('findback:theme', update);
    window.addEventListener('findback:theme-target', update);
    return () => {
      m.removeEventListener('change', update);
      window.removeEventListener('findback:theme', update);
      window.removeEventListener('findback:theme-target', update);
    };
  }, []);
  return theme;
}
