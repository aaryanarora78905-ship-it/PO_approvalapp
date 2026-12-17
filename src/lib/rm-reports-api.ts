import { getApiUrl } from "@/lib/api-config";

export type RmReportCell = string | number | boolean | null;

export type RmReportTable = {
  name: string;
  columns: string[];
  rows: RmReportCell[][];
};

export type RmAutoMailReportResult = {
  title: string;
  procedure: string;
  generatedAt: string;
  tables: RmReportTable[];
};

async function readReport(path: string, fallback: string): Promise<RmAutoMailReportResult> {
  const response = await fetch(getApiUrl(path));
  const payload = (await response.json()) as unknown;
  if (!response.ok) {
    const message =
      payload && typeof payload === "object" && "message" in payload
        ? String((payload as { message?: string }).message)
        : "";
    throw new Error(message || fallback);
  }
  return payload as RmAutoMailReportResult;
}

export function getRmStockReport(): Promise<RmAutoMailReportResult> {
  return readReport("/api/rm-reports/stock", "Failed to load RM Stock Report");
}

export function getWeeklyRmConsumedReport(): Promise<RmAutoMailReportResult> {
  return readReport("/api/rm-reports/weekly-consumed", "Failed to load Weekly RM Consumed Report");
}

export function formatRmCell(value: RmReportCell): string {
  if (value == null || value === "") return "";
  if (typeof value === "number" && Number.isFinite(value)) {
    return value.toLocaleString("en-IN", {
      minimumFractionDigits: Number.isInteger(value) ? 0 : 2,
      maximumFractionDigits: 3,
    });
  }
  const text = String(value).trim();
  if (!text) return "";
  const numeric = Number(text.replace(/,/g, ""));
  if (text !== "" && Number.isFinite(numeric) && /^-?\d+(\.\d+)?$/.test(text.replace(/,/g, ""))) {
    return numeric.toLocaleString("en-IN", {
      minimumFractionDigits: Number.isInteger(numeric) ? 0 : 2,
      maximumFractionDigits: 3,
    });
  }
  return text;
}

export function downloadRmReportCsv(filename: string, tables: { title: string; columns: string[]; rows: string[][] }[]) {
  const lines: string[] = [];
  for (const table of tables) {
    if (lines.length) lines.push("");
    lines.push(csvEscape(table.title));
    lines.push(table.columns.map(csvEscape).join(","));
    for (const row of table.rows) lines.push(row.map(csvEscape).join(","));
  }
  const blob = new Blob(["\uFEFF" + lines.join("\r\n")], { type: "text/csv;charset=utf-8" });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = filename;
  a.click();
  URL.revokeObjectURL(url);
}

function csvEscape(value: string): string {
  if (/[",\r\n]/.test(value)) return `"${value.replace(/"/g, '""')}"`;
  return value;
}
