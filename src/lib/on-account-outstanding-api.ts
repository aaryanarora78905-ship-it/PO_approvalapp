import { getApiUrl } from "@/lib/api-config";

export interface OnAccountCompanyOption {
  id: number;
  name: string;
  /** ERP FactoryInfo.GroupName; null when the company is not part of a group. */
  groupName?: string | null;
}

/** Distinct group company names (FactoryInfo.GroupName), sorted. */
export function onAccountGroupNames(companies: OnAccountCompanyOption[]): string[] {
  const names = new Set<string>();
  for (const c of companies) {
    const g = c.groupName?.trim();
    if (g) names.add(g);
  }
  return Array.from(names).sort((a, b) => a.localeCompare(b));
}

export interface OnAccountOutstandingRow {
  companyId: number;
  companyName: string;
  ledgerId: number;
  ledgerName: string;
  under: string;
  category: string;
  onAccountSum: number;
  ledgerOutstandingSum: number;
  rawBillOutstandingSum: number;
  autoFifoBillOutstanding: number;
  unadjustedOnAccount: number;
  openBillsBeforeFifo: number;
  openBillsAfterFifo: number;
}

export interface OnAccountOutstandingSummary {
  totalLedgers: number;
  totalOnAccountSum: number;
  totalLedgerOutstandingSum: number;
  totalAutoFifoBillOutstanding: number;
}

export interface OnAccountOutstandingResponse {
  companyId: number;
  companyName: string;
  isAllCompanies?: boolean;
  isGroupScope?: boolean;
  /** Selected group name when `isGroupScope`. */
  groupName?: string | null;
  asOnDate: string;
  /** Server time the underlying data was computed (ISO). */
  generatedAt?: string;
  /** True when served from the API's in-memory cache. */
  fromCache?: boolean;
  summary: OnAccountOutstandingSummary;
  rows: OnAccountOutstandingRow[];
}

export type OnAccountCategoryFilter = "all" | "customer" | "supplier";

export interface OnAccountOutstandingParams {
  /** `null` or `0` = All Companies. */
  companyId: number | null;
  /** Group name scope; overrides `companyId`. */
  group?: string | null;
  asOnDate?: string;
  category?: OnAccountCategoryFilter;
  search?: string;
  excludeInterCompany?: boolean;
  onlyWithOnAccount?: boolean;
  /** Bypass the API cache and recompute from the database. */
  refresh?: boolean;
}

export async function getOnAccountCompanies(): Promise<OnAccountCompanyOption[]> {
  const res = await fetch(getApiUrl("/api/on-account-outstanding/companies"));
  if (!res.ok) {
    const err = await res.json().catch(() => ({}));
    throw new Error(err?.message || "Failed to load companies");
  }
  return res.json();
}

export async function getOnAccountOutstanding(
  params: OnAccountOutstandingParams,
): Promise<OnAccountOutstandingResponse> {
  const qs = new URLSearchParams();
  if (params.group) {
    qs.set("group", params.group);
  } else if (params.companyId != null && params.companyId > 0) {
    qs.set("companyId", String(params.companyId));
  }
  if (params.asOnDate) qs.set("asOnDate", params.asOnDate);
  if (params.category) qs.set("category", params.category);
  if (params.search?.trim()) qs.set("search", params.search.trim());
  qs.set("excludeInterCompany", String(params.excludeInterCompany ?? true));
  qs.set("onlyWithOnAccount", String(params.onlyWithOnAccount ?? true));
  if (params.refresh) qs.set("refresh", "true");

  const res = await fetch(getApiUrl(`/api/on-account-outstanding?${qs.toString()}`));
  if (!res.ok) {
    const err = await res.json().catch(() => ({}));
    throw new Error(err?.message || "Failed to load On-Account Outstanding report");
  }
  return res.json();
}

export interface OnAccountClientFilters {
  category: OnAccountCategoryFilter;
  search: string;
  onlyWithOnAccount: boolean;
}

/** Mirrors the API's category rules so filters can be applied to already-loaded rows. */
function matchesCategory(filter: OnAccountCategoryFilter, row: OnAccountOutstandingRow): boolean {
  if (filter === "all") return true;
  const cat = (row.category ?? "").trim().toLowerCase();
  const grp = (row.under ?? "").trim().toLowerCase();
  if (filter === "customer") {
    return cat.includes("customer") || cat.includes("debtor") || grp.includes("debtor") || grp.includes("customer");
  }
  return (
    cat.includes("supplier") ||
    cat.includes("creditor") ||
    cat.includes("vendor") ||
    grp.includes("creditor") ||
    grp.includes("supplier")
  );
}

export function filterOnAccountRows(
  rows: OnAccountOutstandingRow[],
  filters: OnAccountClientFilters,
): OnAccountOutstandingRow[] {
  const needle = filters.search.trim().toLowerCase();
  return rows.filter((r) => {
    if (filters.onlyWithOnAccount && r.onAccountSum === 0) return false;
    if (!matchesCategory(filters.category, r)) return false;
    if (needle && !r.ledgerName.toLowerCase().includes(needle) && !r.under.toLowerCase().includes(needle)) {
      return false;
    }
    return true;
  });
}

function round2(n: number): number {
  return Math.round((n + Number.EPSILON) * 100) / 100;
}

export function summarizeOnAccountRows(rows: OnAccountOutstandingRow[]): OnAccountOutstandingSummary {
  let onAccount = 0;
  let ledgerOs = 0;
  let fifo = 0;
  for (const r of rows) {
    onAccount += r.onAccountSum;
    ledgerOs += r.ledgerOutstandingSum;
    fifo += r.autoFifoBillOutstanding;
  }
  return {
    totalLedgers: rows.length,
    totalOnAccountSum: round2(onAccount),
    totalLedgerOutstandingSum: round2(ledgerOs),
    totalAutoFifoBillOutstanding: round2(fifo),
  };
}

const inrFormatter = new Intl.NumberFormat("en-IN", {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
});

export function formatInrAbs(amount: number): string {
  return `₹ ${inrFormatter.format(Math.abs(amount || 0))}`;
}

export function getDrCrSide(amount: number): "Dr" | "Cr" | "" {
  if (Math.abs(amount) < 0.005) return "";
  return amount > 0 ? "Dr" : "Cr";
}

function csvEscape(value: string | number): string {
  const s = String(value ?? "");
  if (/[",\n\r]/.test(s)) {
    return `"${s.replace(/"/g, '""')}"`;
  }
  return s;
}

export function downloadOnAccountCsv(report: OnAccountOutstandingResponse): void {
  const headers = [
    "Company Name",
    "Ledger Name",
    "Under",
    "Category",
    "On Account Sum (INR)",
    "On Account Dr/Cr",
    "Ledger Outstanding Sum (INR)",
    "Ledger O/S Dr/Cr",
    "Auto FIFO Bill Outstanding (INR)",
    "Auto FIFO Dr/Cr",
    "Unadjusted On-Account (INR)",
    "Open Bills Before FIFO",
    "Open Bills After FIFO",
  ];

  const lines = [
    headers.map(csvEscape).join(","),
    ...report.rows.map((r) =>
      [
        r.companyName,
        r.ledgerName,
        r.under,
        r.category,
        r.onAccountSum.toFixed(2),
        getDrCrSide(r.onAccountSum),
        r.ledgerOutstandingSum.toFixed(2),
        getDrCrSide(r.ledgerOutstandingSum),
        r.autoFifoBillOutstanding.toFixed(2),
        getDrCrSide(r.autoFifoBillOutstanding),
        r.unadjustedOnAccount.toFixed(2),
        r.openBillsBeforeFifo,
        r.openBillsAfterFifo,
      ]
        .map(csvEscape)
        .join(","),
    ),
  ];

  const blob = new Blob(["\uFEFF" + lines.join("\r\n")], {
    type: "text/csv;charset=utf-8;",
  });
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  const companyLabel = report.isGroupScope
    ? `group-${report.groupName ?? "companies"}`
    : report.isAllCompanies || report.companyId <= 0
      ? "all-companies"
      : report.companyName || `company-${report.companyId}`;
  const safeCompany = companyLabel
    .replace(/[^a-z0-9]+/gi, "-")
    .replace(/^-+|-+$/g, "")
    .toLowerCase();
  a.href = url;
  a.download = `on-account-outstanding-${safeCompany}-${report.asOnDate}.csv`;
  document.body.appendChild(a);
  a.click();
  document.body.removeChild(a);
  URL.revokeObjectURL(url);
}
