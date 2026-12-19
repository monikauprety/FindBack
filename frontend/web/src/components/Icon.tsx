import type { SVGProps } from 'react';

/**
 * FindBack's own line icon set (24 × 24, 1.75 stroke, square-ish joins). Drawn for this project rather than taken
 * from a stock pack so the marks match the luggage-tag and ledger motifs.
 */
const PATHS = {
  tag: 'M3 12V5.5A1.5 1.5 0 0 1 4.5 4H11l9 9-7 7-9-9zM7.5 8.5h.01',
  search: 'M10.5 17a6.5 6.5 0 1 0 0-13 6.5 6.5 0 0 0 0 13zM15.5 15.5 21 21',
  bell: 'M6 16V11a6 6 0 0 1 12 0v5l1.5 2h-15zM10 20.5a2 2 0 0 0 4 0',
  user: 'M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM4.5 20.5c1.2-3.6 4-5.5 7.5-5.5s6.3 1.9 7.5 5.5',
  plus: 'M12 5v14M5 12h14',
  ledger: 'M5 3.5h12a1.5 1.5 0 0 1 1.5 1.5v15.5H6.5A1.5 1.5 0 0 1 5 19zM8.5 8h7M8.5 11.5h7M8.5 15h4',
  pin: 'M12 21s-6.5-6-6.5-11a6.5 6.5 0 0 1 13 0c0 5-6.5 11-6.5 11zM12 12a2 2 0 1 0 0-4 2 2 0 0 0 0 4z',
  calendar: 'M4.5 6.5h15v13h-15zM4.5 10h15M8.5 4v4M15.5 4v4',
  check: 'M5 12.5l4.5 4.5L19 7',
  cross: 'M6.5 6.5l11 11M17.5 6.5l-11 11',
  back: 'M10 6l-6 6 6 6M4 12h16',
  camera: 'M4 8h3.5l1.5-2.5h6L16.5 8H20v11H4zM12 16.5a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7z',
  image: 'M4 5h16v14H4zM4 16l5-5 4 4 2.5-2.5L20 17M15.5 9.5h.01',
  mail: 'M3.5 6h17v12h-17zM3.5 6.5 12 13l8.5-6.5',
  phone: 'M7 3.5h3l1.5 4-2 1.5a10 10 0 0 0 5.5 5.5l1.5-2 4 1.5v3A2 2 0 0 1 18.5 19 15.5 15.5 0 0 1 5 5.5 2 2 0 0 1 7 3.5z',
  flag: 'M5.5 21V4M5.5 4.5h11l-2 4 2 4h-11',
  shield: 'M12 3l7.5 3v5.5c0 4.5-3.2 8.2-7.5 9.5-4.3-1.3-7.5-5-7.5-9.5V6z',
  hash: 'M9 4 7.5 20M16.5 4 15 20M4.5 9h15M4 15h15',
  match: 'M8 8.5a3.5 3.5 0 1 0 0 7M16 8.5a3.5 3.5 0 1 1 0 7M8 12h8',
  clock: 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18zM12 7.5V12l3 2',
  text: 'M5 6.5h14M5 10.5h14M5 14.5h9M5 18.5h6',
  layers: 'M12 4l8.5 4.5L12 13 3.5 8.5zM3.5 12.5 12 17l8.5-4.5',
  logout: 'M14 4.5H5v15h9M10 12h10.5M17 8.5l3.5 3.5-3.5 3.5',
  trash: 'M5 7h14M9.5 7V4.5h5V7M7 7l1 13h8l1-13',
  edit: 'M4.5 19.5l1-4.5L15 5.5l3.5 3.5-9.5 9.5zM13 7.5l3.5 3.5',
  arrow: 'M5 12h14M13 6l6 6-6 6',
  sun: 'M12 16a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM12 2.5v2.5M12 19v2.5M2.5 12H5M19 12h2.5M5.3 5.3l1.8 1.8M16.9 16.9l1.8 1.8M5.3 18.7l1.8-1.8M16.9 7.1l1.8-1.8',
  moon: 'M19.5 14.5A8 8 0 0 1 9.5 4.5a8 8 0 1 0 10 10z',
} as const;

export type IconName = keyof typeof PATHS;

export function Icon({ name, size = 20, title, ...rest }: { name: IconName; size?: number; title?: string } & SVGProps<SVGSVGElement>) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth={1.75}
      strokeLinecap="square"
      strokeLinejoin="miter"
      aria-hidden={title ? undefined : true}
      role={title ? 'img' : undefined}
      {...rest}
    >
      {title ? <title>{title}</title> : null}
      <path d={PATHS[name]} />
    </svg>
  );
}

/** The FindBack mark: a luggage tag whose hole doubles as a magnifier lens. */
export function Mark({ size = 30 }: { size?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 32 32" aria-hidden="true">
      <path d="M4 9.5 10 3.5h16.5a1.5 1.5 0 0 1 1.5 1.5v22a1.5 1.5 0 0 1-1.5 1.5H10l-6-6z" fill="var(--ink)" />
      <circle cx="12.5" cy="16" r="4.2" fill="none" stroke="var(--tag)" strokeWidth="2.4" />
      <path d="M15.6 19.1 19.5 23" stroke="var(--tag)" strokeWidth="2.6" strokeLinecap="square" />
      <path d="M19.5 9.5h5M19.5 13h5" stroke="var(--paper)" strokeWidth="1.6" />
    </svg>
  );
}
