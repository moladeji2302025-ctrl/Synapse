import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { supabase } from './supabase';
import { demo, DEMO } from './demo';

export type Row = Record<string, any>;

/**
 * Loads rows from one table (RLS does the filtering) and, when live, reloads on any change to
 * that table the user is allowed to see (Realtime), or whenever reload() is called.
 */
export function useRows(table: string, build: (q: any) => any = q => q, deps: unknown[] = [], live = false) {
  const [rows, setRows] = useState<Row[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const buildRef = useRef(build);
  buildRef.current = build;

  const reload = useCallback(async () => {
    if (demo) { setRows(DEMO[table] ?? []); setLoading(false); return; }
    const { data, error } = await buildRef.current(supabase.from(table).select('*'));
    if (error) setError(error.message);
    else { setRows(data ?? []); setError(null); }
    setLoading(false);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [table, ...deps]);

  useEffect(() => { reload(); }, [reload]);

  useEffect(() => {
    if (!live || demo) return;
    const ch = supabase.channel(`web-${table}-${Math.random().toString(36).slice(2)}`)
      .on('postgres_changes', { event: '*', schema: 'public', table }, () => reload())
      .subscribe();
    return () => { supabase.removeChannel(ch); };
  }, [table, live, reload]);

  return { rows, loading, error, reload };
}

/** Place id -> label, for routines, tasks and the log. */
export function usePlaces() {
  const { rows } = useRows('places', q => q.order('created_at'));
  return useMemo(() => new Map(rows.map(r => [r.id as string, (r.label as string | null) ?? 'Unnamed place'])), [rows]);
}

export function useDevices() {
  return useRows('devices', q => q.order('created_at'));
}
