import type { AnalysisError } from "../api/errors";

const maxPdfBytes = 10_000_000;
const sizeFormat = new Intl.NumberFormat("en", { maximumFractionDigits: 1 });

export function validatePdf(file: File): AnalysisError | undefined {
  if (
    file.type !== "application/pdf" &&
    !file.name.toLowerCase().endsWith(".pdf")
  ) {
    return "unsupported_file";
  }

  if (file.size === 0) {
    return "file_required";
  }

  if (file.size > maxPdfBytes) {
    return "file_too_large";
  }
}

export function formatFileSize(bytes: number) {
  if (bytes >= 1_000_000) {
    return sizeFormat.format(bytes / 1_000_000) + " MB";
  }
  if (bytes >= 1_000) {
    return sizeFormat.format(bytes / 1_000) + " KB";
  }
  return sizeFormat.format(bytes) + " B";
}
