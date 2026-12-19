import { useCallback, useEffect, useRef, useState } from 'react';
import { Icon } from './Icon';
import { GridField } from './GridField';
import { useMotionAllowed } from '../lib/gridwarp';

/*
 * The start page's working example of what FindBack does: pick something people lose, watch its lost report get
 * paired with a found report, and read why. Every pairing is an example (labelled as such); the reasons use the same
 * wording the real matches use. The board surface is the ruled grid that bends under the pointer.
 *
 * Motion: one short sequence per item (lost slip, a check of found reports, found slip, reasons). It plays by itself
 * until someone picks an item, pauses while the pointer or keyboard focus is on the board or the board is off screen,
 * and is skipped entirely with reduced motion or "Animations: off" (everything is shown at once). Changing item never
 * cuts: the shown pairing fades out first, and rapid picks settle on the last one chosen.
 */

export interface BoardItem {
  id: string;
  label: string;
  /** Word used in the headline: "Lost your …?" */
  word: string;
  /** "Someone may have found …" */
  them: 'it' | 'them';
  lost: Slip;
  found: Slip;
  why: string[];
}
interface Slip { ref: string; title: string; where: string }

export const BOARD_ITEMS: BoardItem[] = [
  {
    id: 'wallet', label: 'Wallet', word: 'wallet', them: 'it',
    lost: { ref: 'L-000042', title: 'Black leather wallet', where: 'Central Library, 3 Nov' },
    found: { ref: 'F-000017', title: 'Black wallet, brown stitching', where: 'Library front desk, 5 Nov' },
    why: ['Same category', 'Found 2 days later', 'About 300 m apart', 'Same brand'],
  },
  {
    id: 'keys', label: 'Keys', word: 'keys', them: 'them',
    lost: { ref: 'L-000291', title: 'Two keys on a yellow lanyard', where: 'Sports Complex, 12 Nov' },
    found: { ref: 'F-000188', title: 'Keys with a yellow lanyard', where: 'Gym front desk, 12 Nov' },
    why: ['Same category', 'Found the same day', 'About 150 m apart', 'Same colour'],
  },
  {
    id: 'earbuds', label: 'Earbuds', word: 'earbuds', them: 'them',
    lost: { ref: 'L-000355', title: 'White earbuds case, star sticker', where: 'Student Union Building, 21 Nov' },
    found: { ref: 'F-000240', title: 'Earbuds case, sticker on the lid', where: 'Main Street bus stop, 22 Nov' },
    why: ['Same category', 'Found 1 day later', 'About 600 m apart', 'Same marks'],
  },
  {
    id: 'phone', label: 'Phone', word: 'phone', them: 'it',
    lost: { ref: 'L-000318', title: 'Blue Samsung phone, cracked corner', where: 'Science Block, 14 Nov' },
    found: { ref: 'F-000207', title: 'Phone in a blue case', where: 'Science Block reception, 15 Nov' },
    why: ['Same category', 'Found 1 day later', 'Same building', 'Same colour'],
  },
  {
    id: 'card', label: 'ID card', word: 'ID card', them: 'it',
    lost: { ref: 'L-000367', title: 'Student ID card', where: 'City Market, 20 Nov' },
    found: { ref: 'F-000251', title: 'ID card in a clear sleeve', where: 'Market office, 20 Nov' },
    why: ['Same card number, never shown', 'Found the same day', 'About 100 m apart', 'Same category'],
  },
  {
    id: 'bottle', label: 'Bottle', word: 'water bottle', them: 'it',
    lost: { ref: 'L-000329', title: 'Green steel bottle, lots of stickers', where: 'Riverside Park, 18 Nov' },
    found: { ref: 'F-000214', title: 'Steel water bottle with stickers', where: 'Park café, 19 Nov' },
    why: ['Same category', 'Found 1 day later', 'About 200 m apart', 'Same colour and marks'],
  },
];

/** Drawings of the things people lose most. Ink outlines, flat fills from the palette, 48 × 48. */
export function ItemArt({ id, size = 36 }: { id: string; size?: number }) {
  const common = { width: size, height: size, viewBox: '0 0 48 48', 'aria-hidden': true, className: 'item-art', fill: 'none', stroke: 'currentColor', strokeWidth: 2.2, strokeLinejoin: 'round' as const, strokeLinecap: 'round' as const };
  switch (id) {
    case 'phone':
      return (
        <svg {...common}>
          <rect x="13" y="5" width="22" height="38" rx="5" className="f-pen" />
          <rect x="16.5" y="10" width="15" height="25" rx="1.5" className="f-paper" />
          <path d="M28 10l-3 5 3 3-2.5 4.5" />
          <path d="M21.5 39h5" />
        </svg>
      );
    case 'keys':
      return (
        <svg {...common}>
          <path d="M9 6c0 6 3 9 7 11" />
          <circle cx="17" cy="20" r="7.5" className="f-sun" />
          <circle cx="17" cy="20" r="2.4" className="f-paper" />
          <path d="M22.5 25.5 38 41" strokeWidth="4" />
          <path d="M31.5 34.5l3.5-3.5M35.5 38.5l3-3" strokeWidth="3" />
        </svg>
      );
    case 'wallet':
      return (
        <svg {...common}>
          <rect x="6" y="12" width="36" height="26" rx="6" className="f-ink" />
          <path d="M6 19h29" className="s-paper" />
          <rect x="29" y="22" width="13" height="10" rx="3" className="f-paper" />
          <circle cx="34" cy="27" r="1.6" className="f-ink" stroke="none" />
        </svg>
      );
    case 'earbuds':
      return (
        <svg {...common}>
          <rect x="9" y="14" width="30" height="24" rx="11" className="f-paper" />
          <path d="M9 24h30" />
          <circle cx="24" cy="31" r="1.5" className="f-ink" stroke="none" />
          <path d="M31.5 15.5l1.3 2.7 3 .4-2.2 2 .6 3-2.7-1.4-2.7 1.4.6-3-2.2-2 3-.4z" className="f-lost" strokeWidth="1.4" />
        </svg>
      );
    case 'card':
      return (
        <svg {...common}>
          <path d="M20 11V6h8v5" />
          <rect x="5" y="11" width="38" height="27" rx="4" className="f-paper" />
          <rect x="9" y="16" width="11" height="13" rx="2" className="f-found" />
          <path d="M24 18h14M24 23h14M24 28h8M9 33.5h29" />
        </svg>
      );
    case 'bottle':
      return (
        <svg {...common}>
          <rect x="19" y="3.5" width="10" height="6.5" rx="2" className="f-ink" />
          <path d="M17 15a5 5 0 0 1 5-5h4a5 5 0 0 1 5 5v24a5 5 0 0 1-5 5h-4a5 5 0 0 1-5-5z" className="f-found" />
          <circle cx="24" cy="25" r="4.2" className="f-sun" />
          <path d="M20 36.5l3-2.5 3 2.5" />
        </svg>
      );
    default:
      return null;
  }
}

type Phase = 'lost' | 'checking' | 'found' | 'why';
const STEP_MS: Record<Exclude<Phase, 'why'>, number> = { lost: 520, checking: 1000, found: 480 };
const HOLD_MS = 4600; // how long a finished pairing stays before the next one plays by itself
const LEAVE_MS = 450; // the shown pairing fades out before the next one comes in (matches .board-pair in CSS)
const MIN_SHOW_MS = 700; // a pairing stays at least this long, however fast items are picked
const NEXT: Record<Phase, Phase> = { lost: 'checking', checking: 'found', found: 'why', why: 'why' };

/**
 * The board plus the headline state it drives. `onItem` reports the item shown, so the hero headline can follow it.
 */
export function MatchBoard({ onItem }: { onItem?: (item: BoardItem) => void }) {
  const animate = useMotionAllowed();
  // `index` is the pairing on the board; `target` is the one asked for. Picks only move the target, and the board
  // follows at its own pace: the shown pairing stays for MIN_SHOW_MS, fades out over LEAVE_MS, and then the latest
  // pick comes in. Quick clicks therefore glide to the last item chosen instead of restarting the motion each time.
  const [index, setIndex] = useState(0);
  const [target, setTarget] = useState(0);
  const targetRef = useRef(0);
  const shownAt = useRef(0);
  const [leaving, setLeaving] = useState(false);
  const [phase, setPhase] = useState<Phase>(animate ? 'lost' : 'why');
  const [autoplay, setAutoplay] = useState(true);
  const [paused, setPaused] = useState(false);
  const board = useRef<HTMLElement>(null);
  const item = BOARD_ITEMS[index];
  const pending = target !== index;

  useEffect(() => { onItem?.(item); }, [item, onItem]);

  // Walk through the phases of the current pairing (not while it fades out).
  useEffect(() => {
    if (!animate) { setPhase('why'); return; }
    if (phase === 'why' || leaving) return;
    const t = window.setTimeout(() => setPhase(NEXT[phase]), STEP_MS[phase]);
    return () => window.clearTimeout(t);
  }, [phase, animate, leaving]);

  const pick = useCallback((n: number) => {
    targetRef.current = n;
    setTarget(n);
  }, []);

  // Move from the shown pairing to the one asked for.
  useEffect(() => {
    if (!animate) {
      if (pending) { setIndex(targetRef.current); setPhase('why'); }
      setLeaving(false);
      return;
    }
    if (!leaving) {
      if (!pending) return;
      const wait = Math.max(0, MIN_SHOW_MS - (performance.now() - shownAt.current));
      const t = window.setTimeout(() => setLeaving(true), wait);
      return () => window.clearTimeout(t);
    }
    // Picked the shown item again while it was fading: bring it back instead of replaying it.
    if (!pending) { setLeaving(false); return; }
    const t = window.setTimeout(() => {
      shownAt.current = performance.now();
      setIndex(targetRef.current);
      setPhase('lost');
      setLeaving(false);
    }, LEAVE_MS);
    return () => window.clearTimeout(t);
  }, [pending, leaving, animate]);

  // Play the next pairing by itself until someone picks an item.
  useEffect(() => {
    if (!animate || !autoplay || paused || phase !== 'why' || pending || leaving) return;
    const t = window.setTimeout(() => pick((index + 1) % BOARD_ITEMS.length), HOLD_MS);
    return () => window.clearTimeout(t);
  }, [animate, autoplay, paused, phase, index, pending, leaving, pick]);

  // Pause while the board is off screen or the tab is hidden.
  useEffect(() => {
    const el = board.current;
    if (!el) return;
    let visible = true;
    const update = () => setPaused(!visible || document.hidden);
    const io = typeof IntersectionObserver === 'function' ? new IntersectionObserver(([e]) => { visible = e.isIntersecting; update(); }) : null;
    io?.observe(el);
    document.addEventListener('visibilitychange', update);
    return () => { io?.disconnect(); document.removeEventListener('visibilitychange', update); };
  }, []);

  const hold = (on: boolean) => { if (on) setPaused(true); else setPaused(document.hidden); };
  const foundShown = phase === 'found' || phase === 'why';

  return (
    <section
      ref={board}
      className="board"
      data-phase={phase}
      data-leaving={leaving ? 'true' : undefined}
      data-motion={animate ? 'on' : 'off'}
      aria-labelledby="board-h"
      onPointerEnter={(e) => { if (e.pointerType === 'mouse') hold(true); }}
      onPointerLeave={(e) => { if (e.pointerType === 'mouse') hold(false); }}
      onFocus={() => hold(true)}
      onBlur={(e) => { if (!e.currentTarget.contains(e.relatedTarget as Node | null)) hold(false); }}
    >
      <GridField />
      <div className="board-inner">
        <div className="board-top">
          <h2 id="board-h" className="board-title">Try it: what went missing?</h2>
          <span className="board-example">Example</span>
        </div>
        <div className="board-picker" role="group" aria-label="Pick an item">
          {BOARD_ITEMS.map((it, n) => (
            <button key={it.id} type="button" className="pick" aria-pressed={n === target} onClick={() => { setAutoplay(false); pick(n); }}>
              <ItemArt id={it.id} />
              <span>{it.label}</span>
            </button>
          ))}
        </div>

        <div className="board-pair" aria-live={autoplay ? 'off' : 'polite'}>
          <svg className="board-string" viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true">
            {foundShown ? <path key={`s-${item.id}`} d="M18 58 C 26 122, 70 124, 82 80" pathLength={1} vectorEffect="non-scaling-stroke" /> : null}
          </svg>
          <article key={`l-${item.id}`} className="slip slip-lost">
            <p className="slip-head"><span className="stamp stamp-lost">Lost</span><span className="slip-ref">{item.lost.ref}</span></p>
            <p className="slip-title">{item.lost.title}</p>
            <p className="slip-where">{item.lost.where}</p>
          </article>
          {foundShown ? (
            <article key={`f-${item.id}`} className="slip slip-found">
              <p className="slip-head"><span className="stamp stamp-found">Found</span><span className="slip-ref">{item.found.ref}</span></p>
              <p className="slip-title">{item.found.title}</p>
              <p className="slip-where">{item.found.where}</p>
            </article>
          ) : (
            <div className="slip-waiting" aria-hidden={phase !== 'checking'}>
              {phase === 'checking' ? <span>Checking found reports<span className="dots" aria-hidden="true"><i /><i /><i /></span></span> : null}
            </div>
          )}
        </div>

        <div className="board-why">
          {phase === 'why' ? (
            <>
              <h3>Suggested to both of them because:</h3>
              <ul>
                {item.why.map((w, n) => (
                  <li key={`${item.id}-${w}`} style={{ ['--i' as string]: n }}><span className="tick"><Icon name="check" size={14} /></span>{w}</li>
                ))}
              </ul>
            </>
          ) : null}
        </div>
        <p className="board-note">A suggestion is not proof. Before any contact details are shared, the finder checks a detail only the owner would know.</p>
      </div>
    </section>
  );
}
