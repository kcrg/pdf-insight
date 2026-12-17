// Only reformat whitespace outside JSON strings, preserving the original numeric precision.
export function formatJson(json: string) {
  let depth = 0;
  const indent = () => "\n" + "  ".repeat(depth);

  return json.replace(
    /"(?:\\.|[^"\\])*"|\{\s*\}|\[\s*\]|[{}[\],:]|\s+/gs,
    (token) => {
      switch (token) {
        case "{":
        case "[":
          depth++;
          return token + indent();
        case "}":
        case "]":
          depth--;
          return indent() + token;
        case ",":
          return token + indent();
        case ":":
          return ": ";
        default:
          return token[0] === '"' ? token : token.replace(/\s/g, "");
      }
    },
  );
}

export function getExportName(fileName: string) {
  const base = fileName
    .replace(/\.pdf$/i, "")
    .replace(/[<>:"/\\|?*\p{Cc}]/gu, "_")
    .trim()
    .replace(/\.+$/, "");
  return base ? base + ".analysis.json" : "analysis.json";
}

export function downloadJson(json: string, fileName: string) {
  const url = URL.createObjectURL(
    new Blob([formatJson(json)], { type: "application/json;charset=utf-8" }),
  );
  const link = document.createElement("a");
  link.href = url;
  link.download = getExportName(fileName);
  link.hidden = true;
  document.body.append(link);
  link.click();
  link.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}
