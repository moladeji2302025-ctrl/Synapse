// The companion's two safety filters, kept apart from the handler so they can be tested.

export const MAX_TEXT = 6000;

export type Step = { kind: "invoke" | "set_value" | "focus" | "open_url"; target: string; value: string | null };

/** Long digit runs (card numbers, codes, phone numbers) are masked before the model sees them. */
export function scrub(text: string): string {
  return text.replace(/\d[\d \-]{3,}\d/g, (m) => (m.replace(/\D/g, "").length >= 4 ? "•••" : m)).slice(0, MAX_TEXT);
}

/** Keeps only plan steps that are allowed and name a control present in the text. */
export function safePlan(plan: Step[], text: string): Step[] {
  return plan.slice(0, 8).filter((s) => {
    if (s.kind === "open_url") return /^https:\/\//.test(s.target);
    if (!s.target || !text.includes(s.target)) return false;
    return s.kind !== "set_value" || (typeof s.value === "string" && s.value.length <= 500);
  });
}

