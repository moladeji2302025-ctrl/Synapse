// The language model behind the guide, the briefs and document reading. The provider is an open
// decision (PROJECT_CONTEXT §10: the owner prefers a free model), so it is chosen by environment:
//
//   LLM_PROVIDER=anthropic           Claude, through the official SDK. ANTHROPIC_API_KEY,
//                                    LLM_MODEL (default claude-opus-5-5).
//   LLM_PROVIDER=openai_compatible   any chat-completions endpoint with a free tier (Groq,
//                                    Cerebras, OpenRouter, Gemini's compatible endpoint).
//                                    LLM_BASE_URL, LLM_API_KEY, LLM_MODEL, and optionally
//                                    LLM_VISION_MODEL: used instead of LLM_MODEL whenever an image is
//                                    attached (a text-only model rejects images).
//
// Keys are Edge Function secrets only; they never reach a client. Times and facts in replies
// come from the user's own data passed in; the model only words them.
import Anthropic from "npm:@anthropic-ai/sdk";

export type Turn = { role: "user" | "assistant"; content: string };
export type Attachment = { mime: string; base64: string } | { mime: "text/plain"; text: string };

export type Ask = {
  system: string;
  turns: Turn[];
  attachment?: Attachment;
  /** A JSON Schema the reply must follow; the reply is then parsed and returned as an object. */
  schema?: Record<string, unknown>;
  effort?: "low" | "medium" | "high";
  maxTokens?: number;
};

export class LlmError extends Error {}

export const configured = () =>
  provider() === "anthropic" ? Boolean(Deno.env.get("ANTHROPIC_API_KEY")) : Boolean(Deno.env.get("LLM_BASE_URL"));

const provider = () => Deno.env.get("LLM_PROVIDER") ?? "anthropic";

export async function ask(a: Ask): Promise<string> {
  return provider() === "anthropic" ? await askClaude(a) : await askCompatible(a);
}

export async function askJson<T>(a: Ask & { schema: Record<string, unknown> }): Promise<T> {
  const text = await ask(a);
  try {
    return JSON.parse(stripFence(text)) as T;
  } catch {
    throw new LlmError("The reply was not valid JSON");
  }
}

const stripFence = (s: string) => s.trim().replace(/^```(?:json)?\s*/i, "").replace(/```$/, "").trim();

// ---------------------------------------------------------------------------
// Claude
// ---------------------------------------------------------------------------
let client: Anthropic | null = null;

async function askClaude(a: Ask): Promise<string> {
  client ??= new Anthropic(); // reads ANTHROPIC_API_KEY
  const messages: Anthropic.Beta.BetaMessageParam[] = a.turns.map((t) => ({ role: t.role, content: t.content }));
  if (a.attachment && messages.length) {
    const last = messages[messages.length - 1];
    const block = "text" in a.attachment
      ? { type: "document" as const, source: { type: "text" as const, media_type: "text/plain" as const, data: a.attachment.text } }
      : a.attachment.mime === "application/pdf"
      ? { type: "document" as const, source: { type: "base64" as const, media_type: "application/pdf" as const, data: a.attachment.base64 } }
      : { type: "image" as const, source: { type: "base64" as const, media_type: a.attachment.mime as "image/png", data: a.attachment.base64 } };
    last.content = [block, { type: "text", text: String(last.content) }];
  }

  try {
    const response = await client.beta.messages.create({
      model: Deno.env.get("LLM_MODEL") ?? "claude-opus-5-5",
      max_tokens: a.maxTokens ?? 16000,
      system: a.system,
      messages,
      output_config: {
        effort: a.effort ?? "low",
        ...(a.schema ? { format: { type: "json_schema", schema: a.schema } } : {}),
      },
      // If a safety classifier declines, the API retries on a fallback model inside the call.
      betas: ["server-side-fallback-2026-07-01"],
      fallbacks: "default",
    } as Anthropic.Beta.MessageCreateParamsNonStreaming);

    if (response.stop_reason === "refusal") throw new LlmError("The request was declined");
    if (response.stop_reason === "max_tokens") throw new LlmError("The reply was cut off");
    const text = response.content.flatMap((b) => (b.type === "text" ? [b.text] : [])).join("");
    if (!text) throw new LlmError("Empty reply");
    return text;
  } catch (e) {
    if (e instanceof LlmError) throw e;
    if (e instanceof Anthropic.RateLimitError) throw new LlmError("Busy, try again shortly");
    if (e instanceof Anthropic.AuthenticationError) throw new LlmError("The model key is not set up");
    if (e instanceof Anthropic.APIError) throw new LlmError(`Model error ${e.status}`);
    throw e;
  }
}

// ---------------------------------------------------------------------------
// OpenAI-compatible endpoints (the free-tier providers)
// ---------------------------------------------------------------------------
async function askCompatible(a: Ask): Promise<string> {
  const base = Deno.env.get("LLM_BASE_URL")!.replace(/\/$/, "");
  const messages: unknown[] = [{ role: "system", content: a.schema ? `${a.system}\n\nReply with JSON only, following this JSON Schema:\n${JSON.stringify(a.schema)}` : a.system }];
  a.turns.forEach((t, i) => {
    const last = i === a.turns.length - 1;
    if (last && a.attachment) {
      if ("text" in a.attachment) {
        messages.push({ role: t.role, content: `${t.content}\n\n<document>\n${a.attachment.text}\n</document>` });
      } else if (a.attachment.mime.startsWith("image/")) {
        messages.push({ role: t.role, content: [
          { type: "image_url", image_url: { url: `data:${a.attachment.mime};base64,${a.attachment.base64}` } },
          { type: "text", text: t.content },
        ] });
      } else {
        throw new LlmError("This model reads images and text files only");
      }
    } else messages.push({ role: t.role, content: t.content });
  });

  const res = await fetch(`${base}/chat/completions`, {
    method: "POST",
    headers: { "content-type": "application/json", authorization: `Bearer ${Deno.env.get("LLM_API_KEY") ?? ""}` },
    body: JSON.stringify({
      model: a.attachment && "base64" in a.attachment && a.attachment.mime.startsWith("image/")
        ? Deno.env.get("LLM_VISION_MODEL") ?? Deno.env.get("LLM_MODEL")
        : Deno.env.get("LLM_MODEL"),
      messages,
      max_tokens: Math.min(a.maxTokens ?? 4000, 8000),
      ...(a.schema ? { response_format: { type: "json_object" } } : {}),
    }),
  });
  if (res.status === 429) throw new LlmError("Busy, try again shortly");
  if (!res.ok) throw new LlmError(`Model error ${res.status}`);
  const body = await res.json();
  const text = body?.choices?.[0]?.message?.content;
  if (typeof text !== "string" || !text) throw new LlmError("Empty reply");
  return text;
}
