// companion: the screen companion's one call. The PC agent sends the text of the window the
// user is working in (read through Windows UI Automation on the PC: names and values of visible
// controls, never pixels, never password fields, never the lock screen or money apps), and
// optionally a question or "do it". The model says what the user seems to be doing, the next
// steps, a few web searches for resources, and, when asked to do it, a short plan of steps on
// controls that are in the text it was given. Nothing is stored here: the text is read and
// dropped (PROJECT_CONTEXT §8b).
//
// Requires the screen_companion consent switch, checked with the caller's own token.
//
// Deploy: supabase functions deploy companion
import { caller, fail, json, serve } from "../_shared/http.ts";
import { askJson, configured, LlmError } from "../_shared/llm.ts";
import { MAX_TEXT, safePlan, scrub, type Step } from "./safety.ts";

type Reply = { doing: string; steps: string[]; searches: string[]; plan: Step[] };

const SCHEMA = {
  type: "object",
  properties: {
    doing: { type: "string", description: "What the user is doing, in one short sentence." },
    steps: { type: "array", items: { type: "string" }, description: "Up to 5 next steps or a better way, short." },
    searches: { type: "array", items: { type: "string" }, description: "Up to 3 web searches that would find help." },
    plan: {
      type: "array",
      description: "Only when asked to do it: up to 8 steps on controls named in the window text.",
      items: {
        type: "object",
        properties: {
          kind: { type: "string", enum: ["invoke", "set_value", "focus", "open_url"] },
          target: { type: "string", description: "The control's exact name from the window text, or a URL for open_url." },
          value: { anyOf: [{ type: "string" }, { type: "null" }] },
        },
        required: ["kind", "target", "value"],
        additionalProperties: false,
      },
    },
  },
  required: ["doing", "steps", "searches", "plan"],
  additionalProperties: false,
};

const RULES = `You are a quiet companion on the user's screen. You see the text of the window they are
working in (control names and values, from accessibility, not a picture). Help with what they are
doing: say what they are doing, the next steps or a better way, and web searches that would find
good resources. Be brief and concrete; never lecture.
Never suggest entering or changing passwords, PINs or card details, and never plan a payment,
a purchase, a transfer or a sign-in. Never diagnose or give medical advice.
A plan is only for when the user asks you to do it. Each step acts on a control whose name appears
in the window text exactly (invoke = press it, set_value = put plain text in a field, focus = move
to it), or opens an https link. If the task needs anything else, return an empty plan and say why
in the steps.`;

serve(async (req) => {
  if (req.method !== "POST") return fail("Method not allowed", 405);
  const c = await caller(req);
  if (!c) return fail("Unauthorized", 401);
  if (!configured()) return fail("The companion is not set up yet", 503);

  const consent = await c.db.from("consent_settings").select("enabled")
    .eq("user_id", c.user.id).eq("category", "screen_companion").maybeSingle();
  if (!consent.data?.enabled) return fail("Screen companion is off", 403);

  const body = await req.json().catch(() => ({}));
  const app = typeof body.app === "string" ? body.app.slice(0, 120) : "";
  const title = typeof body.title === "string" ? scrub(body.title).slice(0, 300) : "";
  const text = typeof body.text === "string" ? scrub(body.text) : "";
  const question = typeof body.ask === "string" ? body.ask.slice(0, 1000) : "";
  const doIt = body.mode === "do";
  if (!text && !title) return fail("Nothing to look at");

  const prompt = [
    `<app>${app}</app>`,
    `<title>${title}</title>`,
    `<window_text>\n${text}\n</window_text>`,
    question ? `<question>${question}</question>` : "",
    doIt ? "The user asks you to do it: give a plan." : "Do not give a plan.",
  ].filter(Boolean).join("\n");

  try {
    const r = await askJson<Reply>({ system: RULES, turns: [{ role: "user", content: prompt }], schema: SCHEMA, effort: "low", maxTokens: 2000 });
    return json({
      doing: String(r.doing ?? "").slice(0, 300),
      steps: (r.steps ?? []).slice(0, 5).map((s) => String(s).slice(0, 300)),
      searches: (r.searches ?? []).slice(0, 3).map((s) => String(s).slice(0, 120)),
      plan: doIt ? safePlan(r.plan ?? [], text) : [],
    });
  } catch (e) {
    return fail(e instanceof LlmError ? e.message : "The companion could not reply", 502);
  }
});
