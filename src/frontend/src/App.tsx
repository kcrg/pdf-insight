import { useEffect, useRef, useState } from "react";
import type { DragEvent } from "react";
import { analyzePdf } from "./api/analyze";
import type { AnalysisOutcome } from "./api/analyze";
import { AnalysisView } from "./components/AnalysisView";
import { HistoryDialog } from "./components/HistoryDialog";
import { ThemeToggle } from "./components/ThemeToggle";
import { UploadView } from "./components/UploadView";
import type { UploadState } from "./components/UploadView";
import {
  historyChanged,
  saveAnalysisToHistory,
  updateBrowserHistory,
} from "./lib/analysisHistory";
import { validatePdf } from "./lib/pdfFile";

type State = UploadState | Extract<AnalysisOutcome, { kind: "success" }>;

export function App() {
  const [state, setState] = useState<State>({ kind: "idle" });
  const [historyOpen, setHistoryOpen] = useState(false);
  const activeRequest = useRef<AbortController | null>(null);
  const focusRequested = useRef(false);
  const primaryAction = useRef<HTMLButtonElement>(null);
  const resultHeading = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    if (focusRequested.current) {
      focusRequested.current = false;
      (state.kind === "success"
        ? resultHeading.current
        : primaryAction.current
      )?.focus();
    }
  }, [state]);

  useEffect(
    () => () => {
      const current = activeRequest.current;
      activeRequest.current = null;
      current?.abort();
    },
    [],
  );

  function show(next: State) {
    focusRequested.current = true;
    setState(next);
  }

  function selectFiles(files: FileList) {
    if (activeRequest.current || files.length === 0) {
      return;
    }
    if (files.length !== 1) {
      show({ kind: "error", error: "multiple_files" });
      return;
    }

    const file = files[0];
    const error = validatePdf(file);
    show(error ? { kind: "error", error } : { kind: "ready", file });
  }

  async function startAnalysis(file: File) {
    if (activeRequest.current) {
      return;
    }

    const request = new AbortController();
    activeRequest.current = request;
    show({ kind: "loading", file });

    try {
      const outcome = await analyzePdf(file, request.signal);
      if (activeRequest.current === request) {
        if (outcome.kind === "success") {
          void updateBrowserHistory((storage) =>
            saveAnalysisToHistory(storage, outcome),
          ).then((saved) => {
            if (saved) {
              window.dispatchEvent(new Event(historyChanged));
            }
          });
        }
        show(outcome.kind === "success" ? outcome : { ...outcome, file });
      }
    } catch {
      if (activeRequest.current === request) {
        show({ kind: "error", error: "unexpected_response", file });
      }
    } finally {
      if (activeRequest.current === request) {
        activeRequest.current = null;
      }
    }
  }

  function cancelAnalysis(file: File) {
    const request = activeRequest.current;
    activeRequest.current = null;
    request?.abort();
    show({ kind: "ready", file, canceled: true });
  }

  function preventFileNavigation(event: DragEvent) {
    if (event.dataTransfer.types.includes("Files")) {
      event.preventDefault();
    }
  }

  return (
    <div
      className="app-shell"
      onDragOver={preventFileNavigation}
      onDrop={preventFileNavigation}
    >
      <div className="theme-control">
        <ThemeToggle />
      </div>
      <main
        className={
          state.kind === "success" ? "main main-result" : "main main-upload"
        }
      >
        {state.kind === "success" ? (
          <AnalysisView
            result={state.result}
            json={state.json}
            headingRef={resultHeading}
            onHistory={() => setHistoryOpen(true)}
            onRestart={() => show({ kind: "idle" })}
          />
        ) : (
          <UploadView
            state={state}
            primaryAction={primaryAction}
            onSelect={selectFiles}
            onAnalyze={startAnalysis}
            onCancel={cancelAnalysis}
            onRemove={() => show({ kind: "idle" })}
            onHistory={() => setHistoryOpen(true)}
          />
        )}
      </main>
      {historyOpen && (
        <HistoryDialog
          analysisInProgress={state.kind === "loading"}
          onClose={() => setHistoryOpen(false)}
          onSelect={({ json, result }) =>
            show({ kind: "success", json, result })
          }
        />
      )}
    </div>
  );
}
