import { getApiUrl } from "@/lib/api-config";

export type StockAnalysisReportType = 0 | 1 | 2;

export type StockAnalysisReportResponse = {
  columns: string[];
  rows: Record<string, string>[];
  rowCount: number;
  note: string;
};

export type StockAnalysisGodownLine = {
  place: string;
  kg: number;
  note: string | null;
};

export type StockAnalysisRollLine = {
  place: string;
  rollNo: string;
  kg: number;
};

export type StockAnalysisDetailResponse = {
  godowns: StockAnalysisGodownLine[];
  rolls: StockAnalysisRollLine[];
  totalKg: number;
};

function str(v: unknown): string {
  return v == null ? "" : String(v);
}

function num(v: unknown): number {
  const n = Number(v);
  return Number.isFinite(n) ? n : 0;
}

export function formatKg(value: number | string): string {
  const n = typeof value === "string" ? Number(value.replace(/,/g, "")) : value;
  if (!Number.isFinite(n)) return str(value);
  return n.toLocaleString("en-IN", { minimumFractionDigits: 3, maximumFractionDigits: 3 });
}

export async function getStockAnalysisCompanies(): Promise<string[]> {
  const response = await fetch(getApiUrl("/api/stock-analysis/companies"));
  const payload = (await response.json()) as unknown;
  if (!response.ok) {
    const message =
      payload && typeof payload === "object" && "message" in payload
        ? String((payload as { message?: string }).message)
        : "";
    throw new Error(message || "Failed to load companies");
  }
  return Array.isArray(payload) ? payload.map((n) => str(n).trim()).filter(Boolean) : [];
}

export async function queryStockAnalysisReport(
  filters: {
    companyNames: string[];
    dateFrom: string;
    dateTo: string;
    reportType: StockAnalysisReportType;
  },
  signal?: AbortSignal,
): Promise<StockAnalysisReportResponse> {
  const response = await fetch(getApiUrl("/api/stock-analysis/report"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    signal,
    body: JSON.stringify({
      companyNames: filters.companyNames,
      dateFrom: filters.dateFrom,
      dateTo: filters.dateTo,
      reportType: filters.reportType,
    }),
  });
  const payload = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(payload.message) || "Stock analysis report failed");

  const cols = (payload.columns ?? payload.Columns ?? []) as unknown[];
  const rawRows = (payload.rows ?? payload.Rows ?? []) as Array<Record<string, unknown>>;
  const rows = rawRows.map((row) => {
    const out: Record<string, string> = {};
    for (const [k, v] of Object.entries(row)) out[k] = str(v);
    return out;
  });

  return {
    columns: cols.map((c) => str(c)),
    rows,
    rowCount: num(payload.rowCount ?? payload.RowCount) || rows.length,
    note: str(payload.note ?? payload.Note),
  };
}

export async function queryStockAnalysisDetail(
  filters: { companyName: string; itemCode: string; asOf: string },
  signal?: AbortSignal,
): Promise<StockAnalysisDetailResponse> {
  const response = await fetch(getApiUrl("/api/stock-analysis/detail"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    signal,
    body: JSON.stringify({
      companyName: filters.companyName,
      itemCode: filters.itemCode,
      asOf: filters.asOf,
    }),
  });
  const payload = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(payload.message) || "Stock detail failed");

  const godRaw = (payload.godowns ?? payload.Godowns ?? []) as Array<Record<string, unknown>>;
  const rollRaw = (payload.rolls ?? payload.Rolls ?? []) as Array<Record<string, unknown>>;

  return {
    godowns: godRaw.map((g) => ({
      place: str(g.place ?? g.Place),
      kg: num(g.kg ?? g.Kg),
      note: str(g.note ?? g.Note) || null,
    })),
    rolls: rollRaw.map((r) => ({
      place: str(r.place ?? r.Place),
      rollNo: str(r.rollNo ?? r.RollNo),
      kg: num(r.kg ?? r.Kg),
    })),
    totalKg: num(payload.totalKg ?? payload.TotalKg),
  };
}