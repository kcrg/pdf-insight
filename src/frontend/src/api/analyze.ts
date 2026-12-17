import { readAnalysis, type AnalysisResult } from "./analysisSchema";
import { getResponseError, type AnalysisError } from "./errors";

export type AnalysisOutcome =
  | { kind: "success"; result: AnalysisResult; json: string }
  | { kind: "error"; error: AnalysisError };

export async function analyzePdf(
  file: File,
  signal: AbortSignal,
): Promise<AnalysisOutcome> {
  const form = new FormData();
  form.append("file", file);

  const origin = import.meta.env.VITE_API_URL?.trim().replace(/\/+$/, "") ?? "";
  let response: Response;
  let json: string;
  try {
    response = await fetch(origin + "/api/analyze", {
      method: "POST",
      body: form,
      signal,
      credentials: "omit",
      redirect: "error",
      headers: { Accept: "application/json" },
    });
    json = await response.text();
  } catch {
    signal.throwIfAborted();
    return { kind: "error", error: "network_error" };
  }

  signal.throwIfAborted();
  if (!response.ok) {
    let body: unknown;
    try {
      body = JSON.parse(json);
    } catch {
      body = undefined;
    }
    return { kind: "error", error: getResponseError(response.status, body) };
  }

  const result = readAnalysis(json);
  return result
    ? { kind: "success", result, json }
    : { kind: "error", error: "unexpected_response" };
}
