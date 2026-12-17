const apiErrors = {
  invalid_request: "Choose one PDF and try again.",
  file_required: "Choose a PDF that contains data.",
  file_too_large: "Choose a PDF that is 10 MB or smaller.",
  invalid_pdf: "Choose a valid PDF. This file may be damaged.",
  pdf_password_required: "Unlock this PDF and upload an unprotected copy.",
  pdf_no_text:
    "This PDF has no readable text. Choose a PDF with selectable text.",
  ocr_limit_exceeded: "Choose a PDF with fewer scanned pages.",
  ocr_unavailable: "Text recognition is temporarily unavailable.",
  ocr_failed: "Text recognition could not read one or more pages.",
  document_too_long: "Choose a shorter PDF.",
  rate_limit_exceeded:
    "The app has reached its analysis limit. Try again later.",
  ai_provider_busy: "The AI provider is busy. Try again later.",
  ai_unavailable: "The analysis service is temporarily unavailable.",
  invalid_ai_result:
    "The analysis service returned an incomplete result. Try again or choose another PDF.",
  analysis_timeout:
    "Analysis took too long. Try again or choose a shorter PDF.",
  internal_error: "Something went wrong during analysis. Try again.",
} as const;

export const errorMessages = {
  ...apiErrors,
  unsupported_file: "Choose a PDF file.",
  multiple_files: "Choose one PDF at a time.",
  network_error:
    "Could not reach the analysis service. Check your connection and try again.",
  unexpected_response: "The server returned a response we could not read.",
} as const;

export type AnalysisError = keyof typeof errorMessages;

const retryableErrors: ReadonlySet<AnalysisError> = new Set([
  "ocr_unavailable",
  "ocr_failed",
  "rate_limit_exceeded",
  "ai_provider_busy",
  "ai_unavailable",
  "invalid_ai_result",
  "analysis_timeout",
  "internal_error",
  "network_error",
  "unexpected_response",
]);

export function canRetry(error: AnalysisError) {
  return retryableErrors.has(error);
}

function isApiError(code: unknown): code is keyof typeof apiErrors {
  return typeof code === "string" && Object.hasOwn(apiErrors, code);
}

export function getResponseError(status: number, body: unknown): AnalysisError {
  if (
    typeof body === "object" &&
    body !== null &&
    "code" in body &&
    isApiError(body.code)
  ) {
    return body.code;
  }

  switch (status) {
    case 413:
      return "file_too_large";
    case 429:
      return "rate_limit_exceeded";
    case 504:
      return "analysis_timeout";
    default:
      return "unexpected_response";
  }
}
