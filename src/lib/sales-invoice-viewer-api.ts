import { getApiUrl } from "@/lib/api-config";

export type SalesInvoiceType = "domestic" | "export";
export type SalesInvoiceTypeFilter = "all" | SalesInvoiceType;

export interface SalesInvoiceCompany {
  id: number;
  name: string;
  code: string;
}

export interface SalesInvoiceSearchRow {
  type: SalesInvoiceType;
  invNo: string;
  displayNo: string;
  suffix: string;
  companyId: number;
  companyName: string;
  invDate: string;
  buyerName: string;
  typeOfInvoice: string;
  amount: number;
  currency: string;
  currencySymbol: string;
  merchant: boolean;
  cancelled: boolean;
}

export interface SalesInvoiceSearchResult {
  items: SalesInvoiceSearchRow[];
  fromDate: string;
  toDate: string;
  allTime: boolean;
  limit: number;
  truncated: boolean;
}

export interface SalesInvoiceParty {
  name: string;
  address: string;
  gstNo: string;
  panNo: string;
}

export interface SalesInvoiceField {
  label: string;
  value: string;
}

export interface SalesInvoiceLine {
  srNo: number;
  packages: string;
  commodity: string;
  description: string;
  hsn: string;
  uom: string;
  qty: number;
  rate: number;
  amount: number;
  netWt: number;
  grossWt: number;
  cgstRate: number;
  cgstAmt: number;
  sgstRate: number;
  sgstAmt: number;
  igstRate: number;
  igstAmt: number;
}

export interface SalesInvoiceTotals {
  totalQty: number;
  netWt: number;
  grossWt: number;
  taxable: number;
  cgst: number;
  sgst: number;
  igst: number;
  freight: number;
  tcsPercent: number;
  tcs: number;
  grandTotal: number;
  taxIncluded: boolean;
  amountInWords: string;
}

export interface SalesInvoiceDetail {
  type: SalesInvoiceType;
  invNo: string;
  displayNo: string;
  suffix: string;
  merchant: boolean;
  companyId: number;
  companyName: string;
  companyAddress: string;
  companyGstNo: string;
  companyIec: string;
  groupTag: string;
  invDate: string;
  typeOfInvoice: string;
  cancelled: boolean;
  currency: string;
  currencySymbol: string;
  exchangeRate: number;
  buyer: SalesInvoiceParty;
  consignee: SalesInvoiceParty;
  notifier: string;
  shipping: SalesInvoiceField[];
  references: SalesInvoiceField[];
  lines: SalesInvoiceLine[];
  totals: SalesInvoiceTotals;
  remarks: string;
  declaration: string;
  terms: string;
  bankDetails: string;
}

/** Identifies one invoice for the detail / PDF endpoints. */
export interface SalesInvoiceKey {
  type: SalesInvoiceType;
  invNo: string;
  companyId: number;
  suffix?: string;
  merchant?: boolean;
  displayNo?: string;
}

const BASE = "/api/sales-invoice-viewer";

async function readError(response: Response, fallback: string): Promise<string> {
  try {
    const payload = (await response.json()) as { message?: string };
    return payload.message || fallback;
  } catch {
    return fallback;
  }
}

async function getJson<T>(path: string, fallback: string, signal?: AbortSignal): Promise<T> {
  const response = await fetch(getApiUrl(path), { signal });
  if (!response.ok) throw new Error(await readError(response, fallback));
  return (await response.json()) as T;
}

function keyParams(key: SalesInvoiceKey): URLSearchParams {
  const params = new URLSearchParams({ type: key.type, invNo: key.invNo });
  if (key.companyId) params.set("companyId", String(key.companyId));
  if (key.suffix) params.set("suffix", key.suffix);
  if (key.type === "domestic" && key.merchant !== undefined) params.set("merchant", String(key.merchant));
  return params;
}

export function rowKey(row: SalesInvoiceSearchRow): SalesInvoiceKey {
  return {
    type: row.type,
    invNo: row.invNo,
    companyId: row.companyId,
    suffix: row.suffix,
    merchant: row.merchant,
    displayNo: row.displayNo,
  };
}

export function getSalesInvoiceCompanies(): Promise<SalesInvoiceCompany[]> {
  return getJson<SalesInvoiceCompany[]>(`${BASE}/companies`, "Failed to load companies");
}

export function searchSalesInvoices(
  filters: {
    type: SalesInvoiceTypeFilter;
    companyId?: string;
    search?: string;
    fromDate?: string;
    toDate?: string;
    limit?: number;
  },
  signal?: AbortSignal,
): Promise<SalesInvoiceSearchResult> {
  const params = new URLSearchParams({ type: filters.type, limit: String(filters.limit ?? 100) });
  if (filters.companyId) params.set("companyId", filters.companyId);
  if (filters.search?.trim()) params.set("search", filters.search.trim());
  if (filters.fromDate) params.set("fromDate", filters.fromDate);
  if (filters.toDate) params.set("toDate", filters.toDate);
  return getJson<SalesInvoiceSearchResult>(`${BASE}/search?${params}`, "Failed to search invoices", signal);
}

export function getSalesInvoiceDetail(key: SalesInvoiceKey, signal?: AbortSignal): Promise<SalesInvoiceDetail> {
  return getJson<SalesInvoiceDetail>(`${BASE}/detail?${keyParams(key)}`, "Failed to load invoice", signal);
}

export async function downloadSalesInvoicePdf(key: SalesInvoiceKey): Promise<string> {
  const response = await fetch(getApiUrl(`${BASE}/pdf?${keyParams(key)}`));
  if (!response.ok) throw new Error(await readError(response, "Failed to download PDF"));
  const blob = await response.blob();
  const disposition = response.headers.get("content-disposition") ?? "";
  const fallback = `${key.type}-invoice-${(key.displayNo || key.invNo).replace(/[^\w.-]+/g, "-")}.pdf`;
  const fileName = disposition.match(/filename="?([^";]+)"?/i)?.[1] || fallback;
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = fileName;
  document.body.appendChild(a);
  a.click();
  a.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 10_000);
  return fileName;
}

export function isInr(currency: string): boolean {
  const c = (currency || "").trim().toLowerCase();
  return !c || c === "inr" || c.startsWith("rs") || c === "₹";
}

export function formatInvoiceAmount(amount: number, currency: string): string {
  const formatted = new Intl.NumberFormat("en-IN", {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  }).format(amount || 0);
  return isInr(currency) ? `₹ ${formatted}` : `${currency.trim().toUpperCase()} ${formatted}`;
}

export function formatQty(value: number, digits = 3): string {
  return new Intl.NumberFormat("en-IN", { maximumFractionDigits: digits }).format(value || 0);
}

export function formatInvoiceDate(iso: string): string {
  if (!iso) return "—";
  const d = new Date(`${iso.slice(0, 10)}T00:00:00`);
  if (Number.isNaN(d.getTime())) return iso;
  return d.toLocaleDateString("en-GB", { day: "2-digit", month: "short", year: "numeric" });
}
