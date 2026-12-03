// Line icons for the rail (24px grid, 1.8 stroke, round caps).
const PATHS: Record<string, string> = {
  today: 'M3 10.5 12 3l9 7.5V20a1 1 0 0 1-1 1h-5v-6h-6v6H4a1 1 0 0 1-1-1z',
  tasks: 'M13 2 4 14h7l-1 8 9-12h-7z',
  activity: 'M3 12h4l3-8 4 16 3-8h4',
  devices: 'M4 5h12v9H4zM2 18h16M19 8h3v11h-3z',
  guide: 'M4 5h16v11H9l-5 4z',
  documents: 'M7 3h7l5 5v13H7zM14 3v5h5M10 13h6M10 17h6',
  account: 'M12 12a4 4 0 1 0 0-8 4 4 0 0 0 0 8zM4 21a8 8 0 0 1 16 0',
};

export function Icon({ name }: { name: string }) {
  return (
    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.8} strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      <path d={PATHS[name] ?? ''} />
    </svg>
  );
}
