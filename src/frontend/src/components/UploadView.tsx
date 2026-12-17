import {
  IconAlertCircle,
  IconArrowRight,
  IconFileTypePdf,
  IconLoader2,
  IconLock,
  IconRefresh,
  IconUpload,
  IconX,
} from "@tabler/icons-react";
import { useRef, useState } from "react";
import type { DragEvent, RefObject } from "react";
import { canRetry, errorMessages } from "../api/errors";
import type { AnalysisError } from "../api/errors";
import { formatFileSize } from "../lib/pdfFile";
import { HistoryButton } from "./HistoryDialog";

export type UploadState =
  | { kind: "idle" }
  | { kind: "ready"; file: File; canceled?: boolean }
  | { kind: "loading"; file: File }
  | { kind: "error"; error: AnalysisError; file?: File };

type UploadViewProps = {
  state: UploadState;
  primaryAction: RefObject<HTMLButtonElement | null>;
  onSelect: (files: FileList) => void;
  onAnalyze: (file: File) => void;
  onCancel: (file: File) => void;
  onRemove: () => void;
  onHistory: () => void;
};

export function UploadView({
  state,
  primaryAction,
  onSelect,
  onAnalyze,
  onCancel,
  onRemove,
  onHistory,
}: UploadViewProps) {
  const inputRef = useRef<HTMLInputElement>(null);
  const dragDepth = useRef(0);
  const [dragging, setDragging] = useState(false);
  const loading = state.kind === "loading";
  const file = state.kind === "idle" ? undefined : state.file;
  const retry = state.kind === "error" && canRetry(state.error);
  const showFile = file && (state.kind !== "error" || retry);
  const choose = () => inputRef.current?.click();

  function dragEnter(event: DragEvent) {
    if (!loading && event.dataTransfer.types.includes("Files")) {
      dragDepth.current++;
      setDragging(true);
    }
  }

  function dragLeave() {
    dragDepth.current = Math.max(0, dragDepth.current - 1);
    if (dragDepth.current === 0) {
      setDragging(false);
    }
  }

  function drop(event: DragEvent) {
    event.preventDefault();
    dragDepth.current = 0;
    setDragging(false);
    if (!loading) {
      onSelect(event.dataTransfer.files);
    }
  }

  return (
    <>
      <div className="page-heading">
        <h1>Analyze a PDF</h1>
        <HistoryButton onClick={onHistory} />
      </div>
      <div className="upload-workbench">
        <input
          ref={inputRef}
          type="file"
          accept=".pdf,application/pdf"
          aria-label="Choose a PDF file"
          hidden
          disabled={loading}
          onChange={(event) => {
            if (event.currentTarget.files) {
              onSelect(event.currentTarget.files);
            }
            event.currentTarget.value = "";
          }}
        />
        <div
          className={"drop-area" + (dragging && !loading ? " is-dragging" : "")}
          onDragEnter={dragEnter}
          onDragLeave={dragLeave}
          onDragOver={(event) => {
            if (event.dataTransfer.types.includes("Files")) {
              event.preventDefault();
              event.dataTransfer.dropEffect = loading ? "none" : "copy";
            }
          }}
          onDrop={drop}
        >
          {showFile ? (
            <div className="selected-content">
              <div className="file-row">
                <span className="file-icon">
                  <IconFileTypePdf aria-hidden="true" size={24} stroke={1.6} />
                </span>
                <div className="file-details">
                  <p className="file-name">{file.name}</p>
                  <p className="meta-text">{formatFileSize(file.size)}</p>
                </div>
                {!loading && (
                  <button
                    type="button"
                    className="button icon-button"
                    aria-label="Remove PDF"
                    title="Remove PDF"
                    onClick={onRemove}
                  >
                    <IconX aria-hidden="true" />
                  </button>
                )}
              </div>
              {state.kind === "error" && <ErrorMessage error={state.error} />}
              {loading ? (
                <div className="upload-actions">
                  <span className="analysis-status" role="status">
                    <IconLoader2 className="spinner" aria-hidden="true" />
                    Analyzing…
                  </span>
                  <button
                    ref={primaryAction}
                    type="button"
                    className="button"
                    onClick={() => onCancel(file)}
                  >
                    Cancel
                  </button>
                </div>
              ) : (
                <>
                  {state.kind === "ready" && state.canceled && (
                    <p className="meta-text" role="status">
                      Analysis canceled.
                    </p>
                  )}
                  <div className="upload-actions">
                    <button type="button" className="button" onClick={choose}>
                      Change PDF
                    </button>
                    <button
                      ref={primaryAction}
                      type="button"
                      className="button button-primary"
                      onClick={() => onAnalyze(file)}
                    >
                      {retry ? (
                        <IconRefresh aria-hidden="true" />
                      ) : (
                        <IconArrowRight aria-hidden="true" />
                      )}
                      {retry ? "Try again" : "Analyze PDF"}
                    </button>
                  </div>
                </>
              )}
            </div>
          ) : (
            <div className="empty-content">
              <span className="upload-icon">
                <IconUpload aria-hidden="true" size={27} stroke={1.6} />
              </span>
              <div>
                <p className="drop-title">Drop a PDF here</p>
                <p className="meta-text">PDF only, up to 10 MB</p>
              </div>
              {state.kind === "error" && <ErrorMessage error={state.error} />}
              <button
                ref={primaryAction}
                type="button"
                className="button button-primary"
                onClick={choose}
              >
                Choose PDF
              </button>
            </div>
          )}
        </div>
        <p className="privacy-note">
          <IconLock aria-hidden="true" size={17} stroke={1.7} />
          <span>
            Your PDF is uploaded for processing. When OCR is on, scans are read
            by local Ollama. Extracted text is sent to OpenRouter for analysis.
            When history is on, results are saved in this browser.
          </span>
        </p>
      </div>
    </>
  );
}

function ErrorMessage({ error }: { error: AnalysisError }) {
  return (
    <p className="error-message" role="alert">
      <IconAlertCircle aria-hidden="true" size={19} stroke={1.8} />
      {errorMessages[error]}
    </p>
  );
}
