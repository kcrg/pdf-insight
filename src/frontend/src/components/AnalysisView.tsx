import {
  IconAlertCircle,
  IconBraces,
  IconDownload,
  IconPlus,
} from "@tabler/icons-react";
import { useState } from "react";
import type { RefObject } from "react";
import type { AnalysisResult } from "../api/analysisSchema";
import { downloadJson, formatJson } from "../lib/jsonExport";
import { HistoryButton } from "./HistoryDialog";

const typeNames = {
  faktura: "Invoice",
  umowa: "Contract",
  oferta: "Offer",
  raport: "Report",
  inne: "Other",
} satisfies Record<AnalysisResult["document"]["type"], string>;

const dateFormat = new Intl.DateTimeFormat("en", {
  dateStyle: "medium",
  timeZone: "UTC",
});
const numberFormat = new Intl.NumberFormat("en");
const languageNames = new Intl.DisplayNames("en", {
  type: "language",
  fallback: "none",
});

type AnalysisViewProps = {
  result: AnalysisResult;
  json: string;
  headingRef: RefObject<HTMLHeadingElement | null>;
  onRestart: () => void;
  onHistory: () => void;
};

function displayDate(date: string) {
  return dateFormat.format(new Date(date + "T00:00:00Z"));
}

function displayAmount(value: string) {
  const decimal = /^(-?)(\d+)(\.\d+)?$/.exec(value);
  if (!decimal) {
    return value;
  }

  const [, sign, integer, fraction = ""] = decimal;
  return sign + numberFormat.format(BigInt(integer)) + fraction;
}

export function AnalysisView({
  result,
  json,
  headingRef,
  onRestart,
  onHistory,
}: AnalysisViewProps) {
  const [previewOf, setPreviewOf] = useState<string | null>(null);
  const jsonVisible = previewOf === json;
  const { document, summary, keyPoints, entities, amounts, dates, keywords } =
    result;
  const language = document.language ?? undefined;

  return (
    <>
      <div className="result-toolbar">
        <div className="result-toolbar-actions">
          <button type="button" className="button" onClick={onRestart}>
            <IconPlus aria-hidden="true" />
            New analysis
          </button>
          <HistoryButton onClick={onHistory} />
        </div>
        <div className="result-toolbar-actions">
          <button
            type="button"
            className="button json-toggle"
            aria-expanded={jsonVisible}
            aria-controls="analysis-json"
            onClick={() => setPreviewOf(jsonVisible ? null : json)}
          >
            <IconBraces aria-hidden="true" />
            {jsonVisible ? "Hide JSON" : "View JSON"}
          </button>
          <button
            type="button"
            className="button button-primary"
            onClick={() => downloadJson(json, document.fileName)}
          >
            <IconDownload aria-hidden="true" />
            Download JSON
          </button>
        </div>
      </div>
      <section
        id="analysis-json"
        className="json-panel"
        hidden={!jsonVisible}
        aria-labelledby="json-heading"
      >
        <h2 id="json-heading">Analysis JSON</h2>
        {jsonVisible && <JsonPreview json={json} />}
      </section>
      <article className="result-sheet" aria-labelledby="analysis-heading">
        <div className="result-top">
          <h1
            id="analysis-heading"
            ref={headingRef}
            tabIndex={-1}
            lang={document.title ? language : undefined}
          >
            {document.title ?? document.fileName}
          </h1>
          {document.title && (
            <p className="result-filename meta-text">{document.fileName}</p>
          )}
          <dl className="document-meta">
            <div>
              <dt>Type</dt>
              <dd>{typeNames[document.type]}</dd>
            </div>
            <div>
              <dt>Pages</dt>
              <dd>{numberFormat.format(document.pages)}</dd>
            </div>
            <div>
              <dt>Language</dt>
              <dd>
                {language
                  ? (languageNames.of(language) ?? language)
                  : "Unknown"}
              </dd>
            </div>
            <div>
              <dt>Document date</dt>
              <dd>
                {document.date ? (
                  <time dateTime={document.date}>
                    {displayDate(document.date)}
                  </time>
                ) : (
                  "Not found"
                )}
              </dd>
            </div>
          </dl>
          {result.warnings?.includes("partial_document") && (
            <p className="result-warning" role="status">
              <IconAlertCircle aria-hidden="true" size={19} stroke={1.8} />
              This analysis is partial. Text in scanned images was skipped
              because OCR is off.
            </p>
          )}
        </div>
        <section className="result-section">
          <h2>Summary</h2>
          <p className="summary" lang={language}>
            {summary}
          </p>
        </section>
        <section className="result-section">
          <h2>Key points</h2>
          <ul className="key-points" lang={language}>
            {keyPoints.map((point, index) => (
              <li key={index}>{point}</li>
            ))}
          </ul>
        </section>
        <div className="result-detail-grid">
          <section className="result-section">
            <h2>Organizations</h2>
            <TextList items={entities.organizations} language={language} />
          </section>
          <section className="result-section">
            <h2>People</h2>
            <TextList items={entities.people} language={language} />
          </section>
        </div>
        <div className="result-detail-grid">
          <section className="result-section">
            <h2>Amounts</h2>
            {amounts.length ? (
              <dl className="detail-list">
                {amounts.map(({ value, currency, context }, index) => (
                  <div key={index}>
                    <dt>
                      {currency} {displayAmount(value)}
                    </dt>
                    <dd lang={language}>{context}</dd>
                  </div>
                ))}
              </dl>
            ) : (
              <p className="meta-text">None found</p>
            )}
          </section>
          <section className="result-section">
            <h2>Dates</h2>
            {dates.length ? (
              <dl className="detail-list">
                {dates.map(({ date, context }, index) => (
                  <div key={index}>
                    <dt>
                      <time dateTime={date}>{displayDate(date)}</time>
                    </dt>
                    <dd lang={language}>{context}</dd>
                  </div>
                ))}
              </dl>
            ) : (
              <p className="meta-text">None found</p>
            )}
          </section>
        </div>
        <section className="result-section">
          <h2>Keywords</h2>
          {keywords.length ? (
            <ul className="keywords" lang={language}>
              {keywords.map((keyword, index) => (
                <li key={index}>{keyword}</li>
              ))}
            </ul>
          ) : (
            <p className="meta-text">None found</p>
          )}
        </section>
      </article>
    </>
  );
}

function TextList({ items, language }: { items: string[]; language?: string }) {
  return items.length ? (
    <ul className="text-list" lang={language}>
      {items.map((item, index) => (
        <li key={index}>{item}</li>
      ))}
    </ul>
  ) : (
    <p className="meta-text">None found</p>
  );
}

function JsonPreview({ json }: { json: string }) {
  const [formatted] = useState(() => formatJson(json));
  return (
    <pre tabIndex={0} aria-label="Formatted JSON">
      <code>{formatted}</code>
    </pre>
  );
}
