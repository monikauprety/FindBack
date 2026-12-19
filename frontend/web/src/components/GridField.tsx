import { useEffect, useRef, useState } from 'react';
import { gridMotionPreference, setGridMotionPreference, startGridWarp } from '../lib/gridwarp';

/**
 * The ruled mat under the match board. CSS draws the grid (always present, also with motion off); with a mouse and
 * motion allowed, a canvas draws the same lines so they can bend toward the pointer. Never takes pointer events.
 */
export function GridField() {
  const canvas = useRef<HTMLCanvasElement>(null);
  useEffect(() => (canvas.current ? startGridWarp(canvas.current) : undefined), []);
  return (
    <div className="board-mat" aria-hidden="true">
      <canvas ref={canvas} className="grid-canvas" hidden />
    </div>
  );
}

/** Footer switch for the start page's animations. Not shown when the system already asks for reduced motion. */
export function GridMotionToggle() {
  const [on, setOn] = useState(gridMotionPreference);
  const [reduced, setReduced] = useState(() => window.matchMedia('(prefers-reduced-motion: reduce)').matches);
  useEffect(() => {
    const m = window.matchMedia('(prefers-reduced-motion: reduce)');
    const f = () => setReduced(m.matches);
    m.addEventListener('change', f);
    return () => m.removeEventListener('change', f);
  }, []);
  if (reduced) return null;
  return (
    <button type="button" className="linklike" aria-pressed={on} onClick={() => { setGridMotionPreference(!on); setOn(!on); }}>
      Animations: {on ? 'on' : 'off'}
    </button>
  );
}
