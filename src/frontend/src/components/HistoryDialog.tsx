import { IconClock, IconX } from "@tabler/icons-react";
import { useEffect, useLayoutEffect, useRef, useState } from "react";
import {
  browserHistoryStorage,
  clearAnalysisHistory,
  historyChanged,
  isHistoryStorageEvent,
  readAnalysisHistory,
  setAnalysisHistoryEnabled,
  updateBrowserHistory,
  type HistoryEntry,
} from "../lib/analysisHistory";

const timeFormat = new Intl.DateTimeFormat("en", {
  dateStyle: "medium",
  timeStyle: "short",
});

type HistoryDialogProps = {
  analysisInProgress: boolean;
  onClose: () => void;
  onSelect: (entry: HistoryEntry) => void;
};

export function HistoryButton({ onClick }: { onClick: () => void }) {
  return (
    <button
      type="button"
      className="button"
      aria-haspopup="dialog"
      onClick={onClick}
    >
      <IconClock aria-hidden="true" />
      History
    </button>
  );
}

export function HistoryDialog({
  analysisInProgress,
  onClose,
  onSelect,
}: HistoryDialogProps) {
  const dialog = useRef<HTMLDialogElement>(null);
  const [snapshot, setSnapshot] = useState(() =>
    readAnalysisHistory(browserHistoryStorage()),
  );
  const [storageError, setStorageError] = useState("");
  const [updating, setUpdating] = useState(false);

  useLayoutEffect(() => {
    if (dialog.current && !dialog.current.open) {
      dialog.current.showModal();
    }
  }, []);

  useEffect(() => {
    function refresh() {
      setSnapshot(readAnalysisHistory(browserHistoryStorage()));
    }
    function onStorage(event: StorageEvent) {
      if (isHistoryStorageEvent(event)) {
        refresh();
      }
    }

    window.addEventListener("storage", onStorage);
    window.addEventListener(historyChanged, refresh);
    return () => {
      window.removeEventListener("storage", onStorage);
      window.removeEventListener(historyChanged, refresh);
    };
  }, []);

  async function setEnabled(enabled: boolean) {
    setUpdating(true);
    setSnapshot((previous) => ({ ...previous, enabled }));
    const updated = await updateBrowserHistory((storage) =>
      setAnalysisHistoryEnabled(storage, enabled),
    );
    setStorageError(updated ? "" : "Could not change the history setting.");
    setSnapshot(readAnalysisHistory(browserHistoryStorage()));
    setUpdating(false);
  }

  async function clearHistory() {
    setUpdating(true);
    const cleared = await updateBrowserHistory(clearAnalysisHistory);
    setStorageError(cleared ? "" : "Could not clear history.");
    setSnapshot(readAnalysisHistory(browserHistoryStorage()));
    setUpdating(false);
  }

  return (
    <dialog
      className="history-dialog"
      ref={dialog}
      aria-labelledby="history-heading"
      aria-describedby="history-description"
      onClose={onClose}
    >
      <div className="history-header">
        <h2 id="history-heading">Analysis history</h2>
        <button
          type="button"
          className="button icon-button"
          aria-label="Close history"
          onClick={() => dialog.current?.close()}
        >
          <IconX aria-hidden="true" />
        </button>
      </div>
      <p className="meta-text" id="history-description">
        Up to 10 results are kept in this browser. Turning off saving keeps
        existing results.
      </p>
      {snapshot.available ? (
        <>
          <div className="history-controls">
            <label className="history-setting">
              <input
                type="checkbox"
                checked={snapshot.enabled}
                disabled={updating}
                onChange={(event) => setEnabled(event.currentTarget.checked)}
              />
              Save new analyses
            </label>
            <button
              type="button"
              className="button"
              disabled={updating || !snapshot.hasStoredData}
              onClick={clearHistory}
            >
              Clear history
            </button>
          </div>
          {storageError && (
            <p className="error-message" role="alert">
              {storageError}
            </p>
          )}
          {snapshot.entries.length > 0 ? (
            <>
              {analysisInProgress && (
                <p className="meta-text">
                  Finish or cancel the current analysis to open a saved result.
                </p>
              )}
              <ul className="history-list">
                {snapshot.entries.map((entry, index) => (
                  <li key={entry.savedAt + "-" + index}>
                    <button
                      type="button"
                      className="history-entry"
                      disabled={analysisInProgress}
                      onClick={() => {
                        dialog.current?.close();
                        onSelect(entry);
                      }}
                    >
                      <span className="file-name">
                        {entry.result.document.fileName}
                      </span>
                      <time className="meta-text" dateTime={entry.savedAt}>
                        {timeFormat.format(new Date(entry.savedAt))}
                      </time>
                    </button>
                  </li>
                ))}
              </ul>
            </>
          ) : (
            <p className="meta-text" role="status">
              No saved analyses.
            </p>
          )}
        </>
      ) : (
        <p className="meta-text" role="status">
          History storage is unavailable in this browser.
        </p>
      )}
    </dialog>
  );
}
