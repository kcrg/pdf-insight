import { createElement, createRef } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { expect, it } from "vitest";
import example from "../../../docs/examples/analysis-response.json";
import { readAnalysis } from "../src/api/analysisSchema";
import { AnalysisView } from "../src/components/AnalysisView";

it.each([
  ["9007199254740993", "9,007,199,254,740,993"],
  ["-12345.00000000000000000000000001", "-12,345.00000000000000000000000001"],
])("renders the exact amount %s from the API", (value, formatted) => {
  const json = JSON.stringify(example).replace("12500", value);
  const result = readAnalysis(json);
  expect(result).toBeDefined();
  const markup = renderToStaticMarkup(
    createElement(AnalysisView, {
      result: result!,
      json,
      headingRef: createRef<HTMLHeadingElement>(),
      onRestart() {},
      onHistory() {},
    }),
  );
  expect(markup).toContain(formatted);
});

it("rejects amounts encoded as JSON strings", () => {
  const json = JSON.stringify(example).replace("12500", '"9007199254740993"');
  expect(readAnalysis(json)).toBeUndefined();
});
