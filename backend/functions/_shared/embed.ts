// Text embeddings for the guide's retrieval, from any OpenAI-compatible /embeddings endpoint
// (EMBEDDING_BASE_URL, EMBEDDING_API_KEY, EMBEDDING_MODEL; Edge Function secrets only). The
// column is vector(1536), so the model must give, or be asked for, 1536 dimensions
// (EMBEDDING_DIMENSIONS_PARAM=false stops the request from asking, for endpoints that refuse it).
// Retrieval is optional: with no endpoint set, the guide works from the day's context alone.

export const DIMENSIONS = 1536;

export const embeddingsConfigured = () =>
  Boolean(Deno.env.get("EMBEDDING_BASE_URL") && Deno.env.get("EMBEDDING_API_KEY") && Deno.env.get("EMBEDDING_MODEL"));

/** One vector per text, in order. Throws when the endpoint fails or the size is wrong. */
export async function embed(texts: string[]): Promise<number[][]> {
  if (!texts.length) return [];
  const base = Deno.env.get("EMBEDDING_BASE_URL")!.replace(/\/+$/, "");
  const res = await fetch(`${base}/embeddings`, {
    method: "POST",
    headers: { "content-type": "application/json", authorization: `Bearer ${Deno.env.get("EMBEDDING_API_KEY")}` },
    body: JSON.stringify({
      model: Deno.env.get("EMBEDDING_MODEL"),
      input: texts.map((t) => t.slice(0, 4000)),
      ...(Deno.env.get("EMBEDDING_DIMENSIONS_PARAM") === "false" ? {} : { dimensions: DIMENSIONS }),
    }),
    signal: AbortSignal.timeout(30_000),
  });
  if (!res.ok) throw new Error(`embedding endpoint answered ${res.status}`);
  const body = await res.json() as { data?: { index?: number; embedding: number[] }[] };
  const rows = (body.data ?? []).slice().sort((a, b) => (a.index ?? 0) - (b.index ?? 0)).map((d) => d.embedding);
  if (rows.length !== texts.length || rows.some((v) => !Array.isArray(v) || v.length !== DIMENSIONS)) {
    throw new Error(`embedding endpoint returned the wrong shape (need ${DIMENSIONS} dimensions)`);
  }
  return rows;
}

/** pgvector's text form, which PostgREST casts to vector. */
export const asVector = (v: number[]) => `[${v.join(",")}]`;
