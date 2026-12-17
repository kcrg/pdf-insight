import { describe, expect, it } from "vitest";
import { formatJson, getExportName } from "../src/lib/jsonExport";
import { validatePdf } from "../src/lib/pdfFile";

describe("PDF selection", () => {
  it("accepts exactly 10 MB including when the browser does not report a MIME type", () => {
    expect(
      validatePdf(new File([new Uint8Array(10_000_000)], "scan.PDF")),
    ).toBeUndefined();
    expect(
      validatePdf(new File([new Uint8Array(10_000_001)], "scan.PDF")),
    ).toBe("file_too_large");
  });

  it("rejects empty PDFs and unsupported files", () => {
    expect(validatePdf(new File([], "scan.pdf"))).toBe("file_required");
    expect(
      validatePdf(new File(["text"], "notes.txt", { type: "text/plain" })),
    ).toBe("unsupported_file");
  });
});

describe("JSON export", () => {
  it("formats JSON without changing numeric tokens or escaped text in strings", () => {
    const source =
      '{"value":1234567890123456789.1200,"text":"Quote: \\" and [ spaces ]","empty": [  ]}';

    expect(formatJson(source)).toBe(
      '{\n  "value": 1234567890123456789.1200,\n  "text": "Quote: \\" and [ spaces ]",\n  "empty": []\n}',
    );
    expect(JSON.parse(formatJson(source))).toEqual(JSON.parse(source));
  });

  it("retains the document name with a safe JSON extension", () => {
    expect(getExportName("Umowa Łódź.PDF")).toBe("Umowa Łódź.analysis.json");
    expect(getExportName("dir/name?.pdf")).toBe("dir_name_.analysis.json");
  });
});
