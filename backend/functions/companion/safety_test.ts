import { assertEquals } from "jsr:@std/assert@1";
import { safePlan, scrub } from "./safety.ts";

Deno.test("long digit runs are masked", () => {
  assertEquals(scrub("Card 4111 1111 1111 1111 exp"), "Card ••• exp");
  assertEquals(scrub("Code: 123456"), "Code: •••");
  assertEquals(scrub("Chapter 12 of 30"), "Chapter 12 of 30");
});

Deno.test("a plan keeps only allowed steps on controls in the text", () => {
  const text = ["Button: Save", "Edit: File name", "Button: Export"].join(String.fromCharCode(10));
  const plan = safePlan([
    { kind: "invoke", target: "Save", value: null },
    { kind: "invoke", target: "Delete everything", value: null },
    { kind: "set_value", target: "File name", value: "notes" },
    { kind: "open_url", target: "http://insecure.example", value: null },
    { kind: "open_url", target: "https://learn.microsoft.com", value: null },
  ], text);
  assertEquals(plan.map((s) => s.target), ["Save", "File name", "https://learn.microsoft.com"]);
});
