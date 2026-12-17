import { afterEach, describe, expect, it, vi } from "vitest";
import example from "../../../docs/examples/analysis-response.json";
import { analyzePdf } from "../src/api/analyze";

const pdf = new File(["%PDF-1.4"], "document.pdf", { type: "application/pdf" });

afterEach(() => {
  vi.unstubAllGlobals();
  vi.unstubAllEnvs();
});

describe("analyzePdf", () => {
  it("uses the configured API origin, uploads one file and keeps the original response JSON", async () => {
    const raw = JSON.stringify(example).replace(
      "12500",
      "12500.00000000000000000001",
    );
    const fetch = vi.fn<typeof globalThis.fetch>(async () => new Response(raw));
    vi.stubGlobal("fetch", fetch);
    vi.stubEnv("VITE_API_URL", "https://api.example.test/");
    const signal = new AbortController().signal;

    const outcome = await analyzePdf(pdf, signal);

    expect(fetch).toHaveBeenCalledOnce();
    expect(fetch).toHaveBeenCalledWith(
      "https://api.example.test/api/analyze",
      expect.objectContaining({ method: "POST", signal }),
    );
    const init = fetch.mock.calls[0]?.[1] as RequestInit;
    expect(Array.from((init.body as FormData).entries())).toEqual([
      ["file", pdf],
    ]);
    expect(init.headers).toEqual({ Accept: "application/json" });
    expect(outcome).toEqual({
      kind: "success",
      result: {
        ...example,
        amounts: [
          { ...example.amounts[0], value: "12500.00000000000000000001" },
        ],
      },
      json: raw,
    });
  });

  it("rejects a successful response with a missing contract field", async () => {
    vi.stubGlobal(
      "fetch",
      async () =>
        new Response(JSON.stringify({ ...example, dates: undefined })),
    );

    expect(await analyzePdf(pdf, new AbortController().signal)).toEqual({
      kind: "error",
      error: "unexpected_response",
    });
  });

  it("keeps the partial document warning in the validated result and exported JSON", async () => {
    const result = { ...example, warnings: ["partial_document"] };
    const json = JSON.stringify(result);
    vi.stubGlobal("fetch", async () => new Response(json));

    expect(await analyzePdf(pdf, new AbortController().signal)).toEqual({
      kind: "success",
      result: {
        ...result,
        amounts: [{ ...result.amounts[0], value: "12500" }],
      },
      json,
    });
  });

  it.each([
    [
      422,
      '{"code":"pdf_password_required","message":"Private detail"}',
      "pdf_password_required",
    ],
    [413, "<html>Proxy diagnostic</html>", "file_too_large"],
    [429, "", "rate_limit_exceeded"],
    [429, '{"code":"rate_limit_exceeded"}', "rate_limit_exceeded"],
    [503, '{"code":"ai_provider_busy"}', "ai_provider_busy"],
    [504, "<html>Upstream</html>", "analysis_timeout"],
    [502, '{"code":"unknown_code"}', "unexpected_response"],
  ])(
    "maps HTTP %s to a known error without exposing server text",
    async (status, body, error) => {
      vi.stubGlobal("fetch", async () => new Response(body, { status }));

      expect(await analyzePdf(pdf, new AbortController().signal)).toEqual({
        kind: "error",
        error,
      });
    },
  );

  it("distinguishes a network failure from a cancelled request", async () => {
    vi.stubGlobal("fetch", async () => {
      throw new TypeError("network");
    });
    const request = new AbortController();
    expect(await analyzePdf(pdf, request.signal)).toEqual({
      kind: "error",
      error: "network_error",
    });

    request.abort();
    await expect(analyzePdf(pdf, request.signal)).rejects.toMatchObject({
      name: "AbortError",
    });
  });
});
