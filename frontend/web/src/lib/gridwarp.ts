import { useEffect, useState } from 'react';

/*
 * The match board's surface: a ruled grid that bends toward the pointer.
 *
 * The start page's example board (components/MatchBoard.tsx) sits on a ruled grid. While a mouse or pen is over the
 * board, the same lines are drawn toward the pointer, as if the mat sagged a little under it, and they ease back to
 * straight when the pointer rests or leaves. Nothing is revealed, highlighted or added: only the existing lines move.
 *
 * The displacement is a smooth Gaussian pull (`pull`). It is continuous everywhere, so lines far from the pointer do
 * not ripple, and its strength is kept below the fold limit, so lines never cross or kink.
 *
 * - One <canvas> per board, plain DOM. No React state, so pointer movement never re-renders the app.
 * - Frames are drawn only while the lines are moving; a still board costs nothing.
 * - Touch screens get the static grid (a tap or scroll does nothing).
 * - prefers-reduced-motion, the footer switch "Animations: off", or no 2D canvas: the canvas is hidden and the
 *   identical CSS grid shows.
 */

export const GRID = 32; // default; the live value is read from --grid on the board
export const SIGMA = 64; // px: width of the sag around the pointer
export const DEPTH = 0.24; // pull strength; must stay below 1 or lines fold (see pull)
export const REACH = Math.round(SIGMA * 4.2); // beyond this the pull is under 0.01 px, so lines are drawn straight
const STEP = 3; // sampling step along a line inside the bent stretch, px
const IDLE_MS = 1400; // a resting pointer lets the lines settle
// Easing time constants (ms): the sag drifts after the pointer and fades in and out softly.
const FOLLOW_MS = 110;
const RISE_MS = 260;
const FALL_MS = 620;
const STORAGE_KEY = 'findback.gridMotion';
const ENABLED_CLASS = 'grid-live';

/**
 * How far a point at distance r from the pointer moves toward it, in px.
 * Largest at r = SIGMA (DEPTH·SIGMA·e^-½ ≈ 9 px). The mapped distance r - pull(r) has slope
 * 1 - DEPTH·(1 - r²/σ²)·e^(-r²/2σ²) ≥ 1 - DEPTH > 0, so the order of points along a line never changes.
 */
export function pull(r: number): number {
  return DEPTH * r * Math.exp(-(r * r) / (2 * SIGMA * SIGMA));
}

/** Offset that centres the grid in a box, so the board's edges cut the outer cells evenly. */
export function centredOffset(size: number, grid = GRID): number {
  return ((size % grid) / 2 + grid) % grid;
}

export function gridMotionPreference(): boolean {
  try {
    return localStorage.getItem(STORAGE_KEY) !== 'off';
  } catch {
    return true;
  }
}

export function setGridMotionPreference(on: boolean) {
  try {
    localStorage.setItem(STORAGE_KEY, on ? 'on' : 'off');
  } catch {
    /* private mode: the choice lasts for this page only */
  }
  window.dispatchEvent(new CustomEvent('findback:grid-motion', { detail: on }));
}

/** Whether animation may play: the visitor's system setting and the footer switch. */
export function motionAllowed(): boolean {
  return gridMotionPreference() && !window.matchMedia('(prefers-reduced-motion: reduce)').matches;
}

/** React view of motionAllowed(), updated when either setting changes. */
export function useMotionAllowed(): boolean {
  const [allowed, setAllowed] = useState(motionAllowed);
  useEffect(() => {
    const m = window.matchMedia('(prefers-reduced-motion: reduce)');
    const f = () => setAllowed(motionAllowed());
    m.addEventListener('change', f);
    window.addEventListener('findback:grid-motion', f);
    return () => { m.removeEventListener('change', f); window.removeEventListener('findback:grid-motion', f); };
  }, []);
  return allowed;
}

export function startGridWarp(canvas: HTMLCanvasElement): () => void {
  const ctx = canvas.getContext('2d');
  if (!ctx) return () => undefined;

  const reduced = window.matchMedia('(prefers-reduced-motion: reduce)');
  const dark = window.matchMedia('(prefers-color-scheme: dark)');
  const finePointer = window.matchMedia('(hover: hover) and (pointer: fine)');
  let enabled = false;
  let dpr = 1;
  let width = 0;
  let height = 0;
  let ox = 0;
  let oy = 0;
  let grid = GRID;
  const box = canvas.parentElement!;
  let colors = { v: 'rgba(255,255,255,0.08)', h: 'rgba(255,255,255,0.1)' };
  let raf = 0;
  let last = 0;
  // Pointer target and eased centre (canvas coordinates), current and target strength.
  let tx = -9999, ty = -9999, cx = -9999, cy = -9999;
  let strength = 0;
  let goal = 0;
  let lastMove = 0;

  function readColors() {
    const cs = getComputedStyle(box);
    colors = {
      v: cs.getPropertyValue('--grid-line').trim() || colors.v,
      h: cs.getPropertyValue('--grid-line-h').trim() || colors.h,
    };
  }

  function resize() {
    const r = box.getBoundingClientRect();
    dpr = Math.min(window.devicePixelRatio || 1, 2);
    width = Math.round(r.width);
    height = Math.round(r.height);
    grid = parseFloat(getComputedStyle(box).getPropertyValue('--grid')) || GRID;
    ox = centredOffset(width, grid);
    oy = centredOffset(height, grid);
    // The CSS grid (shown when the canvas is off) uses the same offsets, so switching never shifts the lines.
    box.style.setProperty('--gx', `${ox}px`);
    box.style.setProperty('--gy', `${oy}px`);
    canvas.width = Math.round(width * dpr);
    canvas.height = Math.round(height * dpr);
    draw();
  }

  /** Position of grid point (x, y) after the pull. */
  function warp(x: number, y: number): [number, number] {
    const dx = x - cx;
    const dy = y - cy;
    const r = Math.hypot(dx, dy);
    if (r < 0.001 || r > REACH) return [x, y];
    const k = (strength * pull(r)) / r;
    return [x - dx * k, y - dy * k];
  }

  /** A rule from a to b at fixed c (vertical: x = c), straight except where it passes the pointer. */
  function rule(c: number, a: number, b: number, vertical: boolean) {
    const ptAt = (t: number): [number, number] => (vertical ? warp(c, t) : warp(t, c));
    const off = Math.abs(c - (vertical ? cx : cy));
    if (strength < 0.004 || off > REACH) {
      if (vertical) { ctx!.moveTo(c, a); ctx!.lineTo(c, b); } else { ctx!.moveTo(a, c); ctx!.lineTo(b, c); }
      return;
    }
    const along = vertical ? cy : cx;
    const from = Math.max(a, along - REACH);
    const to = Math.min(b, along + REACH);
    if (vertical) ctx!.moveTo(c, a); else ctx!.moveTo(a, c);
    for (let t = from; t < to; t += STEP) ctx!.lineTo(...ptAt(t));
    ctx!.lineTo(...ptAt(to));
    if (vertical) ctx!.lineTo(c, b); else ctx!.lineTo(b, c);
  }

  function draw() {
    ctx!.setTransform(1, 0, 0, 1, 0, 0);
    ctx!.clearRect(0, 0, canvas.width, canvas.height);
    if (!enabled) return;
    ctx!.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx!.lineWidth = 1;
    ctx!.lineJoin = 'round';
    ctx!.lineCap = 'butt';
    ctx!.beginPath();
    for (let x = ox + 0.5; x < width; x += grid) rule(x, 0, height, true);
    ctx!.strokeStyle = colors.v;
    ctx!.stroke();
    ctx!.beginPath();
    for (let y = oy + 0.5; y < height; y += grid) rule(y, 0, width, false);
    ctx!.strokeStyle = colors.h;
    ctx!.stroke();
  }

  function frame(now: number) {
    raf = 0;
    const dt = Math.min(48, last ? now - last : 16);
    last = now;
    if (now - lastMove > IDLE_MS) goal = 0;
    const follow = 1 - Math.exp(-dt / FOLLOW_MS);
    const settle = 1 - Math.exp(-dt / (goal > strength ? RISE_MS : FALL_MS));
    cx += (tx - cx) * follow;
    cy += (ty - cy) * follow;
    strength += (goal - strength) * settle;
    if (goal === 0 && strength < 0.004) strength = 0;
    draw();
    const moving = Math.abs(goal - strength) > 0.003 || (strength > 0 && Math.hypot(tx - cx, ty - cy) > 0.25);
    if (moving) raf = requestAnimationFrame(frame);
    else last = 0;
  }

  const kick = () => { if (enabled && !raf) raf = requestAnimationFrame(frame); };

  function onMove(e: PointerEvent) {
    if (!enabled || e.pointerType === 'touch') return;
    const box = canvas.getBoundingClientRect();
    const x = e.clientX - box.left;
    const y = e.clientY - box.top;
    const inside = x > -SIGMA && x < width + SIGMA && y > -SIGMA && y < height + SIGMA;
    if (inside) {
      if (strength === 0) { cx = x; cy = y; }
      tx = x;
      ty = y;
      goal = 1;
      lastMove = performance.now();
    } else {
      goal = 0;
    }
    kick();
  }

  function onLeave(e: PointerEvent | FocusEvent) {
    if ('relatedTarget' in e && e.relatedTarget) return;
    goal = 0;
    kick();
  }

  // Scrolling moves the field under a still pointer; let the sag go rather than chase it.
  function onScroll() {
    if (goal > 0) { goal = 0; kick(); }
  }

  function setEnabled(on: boolean) {
    enabled = on && !reduced.matches && finePointer.matches;
    canvas.hidden = !enabled;
    box.classList.toggle(ENABLED_CLASS, enabled);
    if (!enabled) {
      if (raf) cancelAnimationFrame(raf);
      raf = 0;
      strength = goal = 0;
    }
    resize();
  }

  const onPref = (e: Event) => setEnabled((e as CustomEvent<boolean>).detail);
  const onMedia = () => setEnabled(gridMotionPreference());
  const onTheme = () => { readColors(); draw(); };
  const observer = typeof ResizeObserver === 'function' ? new ResizeObserver(() => resize()) : null;

  readColors();
  setEnabled(gridMotionPreference());
  observer?.observe(box);
  window.addEventListener('resize', resize, { passive: true });
  window.addEventListener('pointermove', onMove, { passive: true });
  window.addEventListener('scroll', onScroll, { passive: true });
  document.addEventListener('pointerout', onLeave as EventListener);
  window.addEventListener('blur', onLeave);
  window.addEventListener('findback:grid-motion', onPref);
  reduced.addEventListener('change', onMedia);
  finePointer.addEventListener('change', onMedia);
  dark.addEventListener('change', onTheme);
  window.addEventListener('findback:theme', onTheme);

  return () => {
    if (raf) cancelAnimationFrame(raf);
    observer?.disconnect();
    box.classList.remove(ENABLED_CLASS);
    window.removeEventListener('resize', resize);
    window.removeEventListener('pointermove', onMove);
    window.removeEventListener('scroll', onScroll);
    document.removeEventListener('pointerout', onLeave as EventListener);
    window.removeEventListener('blur', onLeave);
    window.removeEventListener('findback:grid-motion', onPref);
    reduced.removeEventListener('change', onMedia);
    finePointer.removeEventListener('change', onMedia);
    dark.removeEventListener('change', onTheme);
    window.removeEventListener('findback:theme', onTheme);
  };
}
