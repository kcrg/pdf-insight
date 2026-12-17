import { z } from "zod/mini";
import { readAnalysis, type AnalysisResult } from "../api/analysisSchema";

const entriesKey = "pdf-insight.history.v1";
const preferenceKey = "pdf-insight.history-enabled";
export const historyChanged = "pdf-insight:history-changed";

const maxEntries = 10;
const maxStoredCharacters = 1_000_000;
const entrySchema = z.strictObject({
  savedAt: z.iso.datetime(),
  json: z.string(),
});

type StoredEntry = z.infer<typeof entrySchema>;
type HistoryStorage = Pick<Storage, "getItem" | "setItem" | "removeItem">;

export type HistoryEntry = StoredEntry & { result: AnalysisResult };
export type HistorySnapshot = {
  available: boolean;
  enabled: boolean;
  hasStoredData: boolean;
  entries: HistoryEntry[];
};

export function browserHistoryStorage(): HistoryStorage | null {
  try {
    return window.localStorage;
  } catch {
    return null;
  }
}

export function isHistoryStorageEvent(event: StorageEvent) {
  return (
    event.key === null ||
    event.key === entriesKey ||
    event.key === preferenceKey
  );
}

export async function updateBrowserHistory(
  update: (storage: HistoryStorage | null) => boolean,
) {
  const apply = () => update(browserHistoryStorage());
  try {
    return await (navigator.locks
      ? navigator.locks.request(entriesKey, apply)
      : updateWithIndexedDb(apply));
  } catch {
    return false;
  }
}

function updateWithIndexedDb(apply: () => boolean) {
  return new Promise<boolean>((resolve) => {
    const request = indexedDB.open("pdf-insight.history-writes", 1);
    let blocked = false;
    request.onupgradeneeded = () => request.result.createObjectStore("writes");
    request.onerror = () => resolve(false);
    request.onblocked = () => {
      blocked = true;
      resolve(false);
    };
    request.onsuccess = () => {
      const database = request.result;
      try {
        if (blocked) {
          return;
        }

        // A readwrite transaction serializes this synchronous localStorage update across tabs.
        const transaction = database.transaction("writes", "readwrite");
        const turn = transaction.objectStore("writes").get(0);
        let updated = false;
        transaction.oncomplete = () => resolve(updated);
        transaction.onabort = () => resolve(false);
        turn.onsuccess = () => {
          try {
            updated = apply();
          } catch {
            transaction.abort();
          }
        };
      } catch {
        resolve(false);
      } finally {
        database.close();
      }
    };
  });
}

function decodeEntries(raw: string | null) {
  const entries: HistoryEntry[] = [];
  if (!raw || raw.length > maxStoredCharacters) {
    return entries;
  }

  let stored: unknown;
  try {
    stored = JSON.parse(raw);
  } catch {
    return entries;
  }

  if (!Array.isArray(stored)) {
    return entries;
  }

  for (const value of stored) {
    const entry = entrySchema.safeParse(value);
    if (entry.success) {
      const result = readAnalysis(entry.data.json);
      if (result) {
        entries.push({ ...entry.data, result });
      }
    }
    if (entries.length === maxEntries) {
      break;
    }
  }

  return entries;
}

export function readAnalysisHistory(
  storage: HistoryStorage | null,
): HistorySnapshot {
  if (storage) {
    try {
      const raw = storage.getItem(entriesKey);
      return {
        available: true,
        enabled: storage.getItem(preferenceKey) !== "off",
        hasStoredData: raw !== null,
        entries: decodeEntries(raw),
      };
    } catch {
      // Storage access can be blocked even when a Storage object is present.
    }
  }

  return {
    available: false,
    enabled: false,
    hasStoredData: false,
    entries: [],
  };
}

export function setAnalysisHistoryEnabled(
  storage: HistoryStorage | null,
  enabled: boolean,
) {
  if (!storage) {
    return false;
  }
  try {
    storage.setItem(preferenceKey, enabled ? "on" : "off");
    return true;
  } catch {
    return false;
  }
}

export function clearAnalysisHistory(storage: HistoryStorage | null) {
  if (!storage) {
    return false;
  }
  try {
    storage.removeItem(entriesKey);
    return true;
  } catch {
    return false;
  }
}

export function saveAnalysisToHistory(
  storage: HistoryStorage | null,
  analysis: { json: string },
) {
  try {
    if (
      !storage ||
      storage.getItem(preferenceKey) === "off" ||
      analysis.json.length > maxStoredCharacters
    ) {
      return false;
    }

    const newest = { savedAt: new Date().toISOString(), json: analysis.json };
    if (JSON.stringify([newest]).length > maxStoredCharacters) {
      return false;
    }

    const previous = decodeEntries(storage.getItem(entriesKey)).slice(
      0,
      maxEntries - 1,
    );
    const entries = [
      newest,
      ...previous.map(({ json, savedAt }) => ({ json, savedAt })),
    ];
    let payload = JSON.stringify(entries);
    while (payload.length > maxStoredCharacters) {
      entries.pop();
      payload = JSON.stringify(entries);
    }

    storage.setItem(entriesKey, payload);
    return true;
  } catch {
    return false;
  }
}
