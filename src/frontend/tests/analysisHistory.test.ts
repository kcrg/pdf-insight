import { IDBFactory } from "fake-indexeddb";
import { afterEach, describe, expect, it, vi } from "vitest";
import example from "../../../docs/examples/analysis-response.json";
import { readAnalysis } from "../src/api/analysisSchema";
import {
  clearAnalysisHistory,
  readAnalysisHistory,
  saveAnalysisToHistory,
  setAnalysisHistoryEnabled,
  updateBrowserHistory,
} from "../src/lib/analysisHistory";

const originalJson = JSON.stringify(example).replace(
  "12500",
  "12500.00000000000000000001",
);
const exampleAnalysis = { json: originalJson };

afterEach(() => vi.unstubAllGlobals());

function createStorage() {
  const contents = new Map<string, string>();
  return {
    contents,
    getItem: (key: string) => contents.get(key) ?? null,
    setItem: (key: string, value: string) => {
      contents.set(key, value);
    },
    removeItem: (key: string) => {
      contents.delete(key);
    },
  };
}

describe("local analysis history", () => {
  it("defaults on and restores the original JSON without storing another copy of the parsed result", () => {
    const storage = createStorage();
    expect(readAnalysisHistory(storage).enabled).toBe(true);

    expect(saveAnalysisToHistory(storage, exampleAnalysis)).toBe(true);

    const [entry] = readAnalysisHistory(storage).entries;
    expect(entry.json).toBe(originalJson);
    expect(entry.result).toEqual(readAnalysis(originalJson));
    expect(entry.result.amounts[0].value).toBe("12500.00000000000000000001");
    const [raw] = storage.contents.values();
    expect(Object.keys(JSON.parse(raw)[0])).toEqual(["savedAt", "json"]);
  });

  it("keeps the newest ten results", () => {
    const storage = createStorage();
    for (let index = 0; index < 12; index++) {
      const result = {
        ...example,
        document: { ...example.document, fileName: index + ".pdf" },
      };
      saveAnalysisToHistory(storage, { json: JSON.stringify(result) });
    }

    expect(
      readAnalysisHistory(storage).entries.map(
        ({ result }) => result.document.fileName,
      ),
    ).toEqual([
      "11.pdf",
      "10.pdf",
      "9.pdf",
      "8.pdf",
      "7.pdf",
      "6.pdf",
      "5.pdf",
      "4.pdf",
      "3.pdf",
      "2.pdf",
    ]);
  });

  it("pauses future writes without clearing entries, and can clear separately while paused", () => {
    const storage = createStorage();
    saveAnalysisToHistory(storage, exampleAnalysis);

    expect(setAnalysisHistoryEnabled(storage, false)).toBe(true);
    expect(saveAnalysisToHistory(storage, exampleAnalysis)).toBe(false);
    expect(readAnalysisHistory(storage).entries).toHaveLength(1);

    expect(clearAnalysisHistory(storage)).toBe(true);
    expect(readAnalysisHistory(storage)).toMatchObject({
      enabled: false,
      hasStoredData: false,
      entries: [],
    });
    expect(setAnalysisHistoryEnabled(storage, true)).toBe(true);
    expect(saveAnalysisToHistory(storage, exampleAnalysis)).toBe(true);
  });

  it("skips corrupted records and tolerates blocked storage", () => {
    const storage = createStorage();
    storage.setItem(
      "pdf-insight.history.v1",
      JSON.stringify([
        { savedAt: "invalid date", json: originalJson },
        { savedAt: "2026-03-16T12:00:00.000Z", json: "{}" },
        { savedAt: "2026-03-16T12:00:00.000Z", json: originalJson },
      ]),
    );
    expect(readAnalysisHistory(storage).entries).toHaveLength(1);

    storage.setItem = () => {
      throw new DOMException("Quota", "QuotaExceededError");
    };
    expect(saveAnalysisToHistory(storage, exampleAnalysis)).toBe(false);
    expect(readAnalysisHistory(storage).entries).toHaveLength(1);
    expect(readAnalysisHistory(null).available).toBe(false);
    expect(saveAnalysisToHistory(null, exampleAnalysis)).toBe(false);
  });

  it("caps storage size while keeping recent analyses", () => {
    const storage = createStorage();
    const result = { ...example, summary: "x".repeat(280_000) };
    for (let index = 0; index < 5; index++) {
      expect(
        saveAnalysisToHistory(storage, {
          json: JSON.stringify(result),
        }),
      ).toBe(true);
    }

    const [raw] = storage.contents.values();
    expect(raw.length).toBeLessThanOrEqual(1_000_000);
    expect(readAnalysisHistory(storage).entries).toHaveLength(3);
  });

  it("serializes a save and a clear from separate connections without Web Locks", async () => {
    const storage = createStorage();
    saveAnalysisToHistory(storage, exampleAnalysis);
    vi.stubGlobal("window", { localStorage: storage });
    vi.stubGlobal("navigator", {});
    vi.stubGlobal("indexedDB", new IDBFactory());

    const getItem = storage.getItem;
    let cleared: Promise<boolean> | undefined;
    storage.getItem = (key) => {
      const current = getItem(key);
      if (key === "pdf-insight.history.v1" && !cleared) {
        cleared = updateBrowserHistory(clearAnalysisHistory);
      }
      return current;
    };

    const saved = await updateBrowserHistory((history) =>
      saveAnalysisToHistory(history, exampleAnalysis),
    );

    expect(saved).toBe(true);
    expect(await cleared).toBe(true);
    expect(readAnalysisHistory(storage).entries).toEqual([]);
  });

  it("skips a write if neither cross-tab coordination API is available", async () => {
    const storage = createStorage();
    vi.stubGlobal("window", { localStorage: storage });
    vi.stubGlobal("navigator", {});
    vi.stubGlobal("indexedDB", undefined);

    expect(
      await updateBrowserHistory((history) =>
        saveAnalysisToHistory(history, exampleAnalysis),
      ),
    ).toBe(false);
    expect(storage.contents.size).toBe(0);
  });
});
