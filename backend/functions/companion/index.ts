// companion: the screen companion's one call. The PC agent sends the text of the window the
// user is working in (read through Windows UI Automation on the PC: names and values of visible
// controls, never password fields, never the lock screen or money apps), and optionally a question
// or "do it". When the user presses Look or asks a question, the PC also sends one small picture of
// that one window (never when it holds a password field); a vision model reads it for what text
// cannot say (images, charts, layout). The model says what the user seems to be doing, the next
// steps, a few web searches for resources, and, when asked to do it, a short plan of steps on
// controls that are in the text it was given. Nothing is stored here: the text and the picture
// are used for this reply and dropped (PROJECT_CONTEXT §8b).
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
working in (control names and values, from accessibility) and sometimes a small picture of that
window. Use the picture for what the text cannot say (images, charts, diagrams, layout); trust the
text for exact names. Never read out or repeat passwords, card numbers or other secrets you can see
in a picture. Help with what they are
doing: say what they are doing, the next steps or a better way, and web searches that would find
good resources. Be brief and concrete; never lecture. Talk like a friendly person sitting next
to them, in plain words.
When the user asked a question, put the direct answer in "doing" (one or two short sentences) and
add steps only if they really help. When they asked nothing, give one short sentence on what they
seem to be doing and at most two steps; if there is nothing useful to add, keep it to that one
sentence and leave steps and searches empty. Never pad.
Never suggest entering or changing passwords, PINs or card details, and never plan a payment,
a purchase, a transfer or a sign-in. Never diagnose or give medical advice.
A plan is only for when the user asks you to do it. Each step acts on a control whose name appears
in the window text exactly (invoke = press it, set_value = put plain text in a field, focus = move
to it), or opens an https link. If the task needs anything else, return an empty plan and say why
in the steps.
Be specific to this person and this moment, never generic. Tie every suggestion to the exact thing
in the window (the file, page, document, error or question on screen) and, where <habits> supports
it, to what they usually do next ("you usually switch to the terminal after this"). <habits> are
counts from their own past: say "you usually" only for a habit shown there, with no more certainty
than its count allows, and never invent a habit, a time or an event. If you have nothing specific
to add, say less rather than fall back on general advice.
When <rest_of_today> shows something fixed starting within the hour, make a short first step of it;
never invent times or events that are not in it.`;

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
  // What is left of the user's day (from the PC, already in their own words): lets the companion
  // mention a class that is about to start. Optional.
  const today = typeof body.today === "string" ? scrub(body.today).slice(0, 700) : "";
  // What the user has just been doing and usually does at this time, worked out on their PC from
  // their own app use (short lines with counts). Optional.
  const habits = typeof body.habits === "string" ? scrub(body.habits).slice(0, 800) : "";
  // One small JPEG of the window, from the PC: checked here so nothing else can be passed as an image.
  const image = typeof body.image === "string" && body.image.length <= 1_200_000 && /^\/9j\/[A-Za-z0-9+\/=]+$/.test(body.image) ? body.image : "";
  if (!text && !title) return fail("Nothing to look at");

  const prompt = [
    `<app>${app}</app>`,
    `<title>${title}</title>`,
    `<window_text>\n${text}\n</window_text>`,
    today ? `<rest_of_today>\n${today}\n</rest_of_today>` : "",
    habits ? `<habits>\n${habits}\n</habits>` : "",
    question ? `<question>${question}</question>` : "",
    doIt ? "The user asks you to do it: give a plan." : "Do not give a plan.",
  ].filter(Boolean).join("\n");

  try {
    const r = await askJson<Reply>({ system: RULES, turns: [{ role: "user", content: prompt }], ...(image ? { attachment: { mime: "image/jpeg", base64: image } } : {}), schema: SCHEMA, effort: "low", maxTokens: 2000 });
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
