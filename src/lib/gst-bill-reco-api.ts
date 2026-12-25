import { getApiUrl } from "@/lib/api-config";

export type GstBillRecoRow = {
  status: string;
  companyName: string;
  voucherType: string;
  voucherNo: string;
  voucherDate: string | null;
  refNo: string;
  billDate: string | null;
  twoBBillDate: string | null;
  dateDiffers: boolean;
  matchReason: string;
  twoBBillNo: string;
  billNo: string;
  ledger: string;
  party: string;
  gstNo: string;
  grossAmount: number | null;
  erpTaxable: number | null;
  twoBTaxable: number | null;
  difference: number;
  totalC: number | null;
  otherAll: number | null;
  cgst: number | null;
  sgst: number | null;
  igst: number | null;
  twoBIgst: number | null;
  twoBCgstSgst: number | null;
  monthAsPer2B: string;
  twoBPeriod: string;
  documentType: string;
  attachmentCount: number;
  dmsRefType: string;
  dmsRefEntryNo: string;
  erpVouchers: GstErpVoucherRef[];
  ledgers: Record<string, number | null>;
  decisionKey: string;
  decision: "" | GstRecoDecision;
  decisionBy: string;
  decisionReason: string;
};

export type GstRecoDecision = "Matched" | "Mismatch" | "Missing";

export type GstErpVoucherRef = {
  source: string;
  companyName: string;
  voucherType: string;
  voucherNo: string;
  voucherDate: string | null;
  refNo: string;
};

export type GstErpVoucherDetail = {
  editable: boolean;
  billNo: string | null;
  title: string;
  header: { label: string; value: string | number | null }[];
  sections: {
    title: string;
    columns: { name: string; numeric: boolean; total: boolean }[];
    rows: (string | number | null)[][];
  }[];
};

export type GstBillRecoResult = {
  companyName: string;
  dateFrom: string;
  dateTo: string;
  amountTolerance: number;
  buyerGstin: string | null;
  companyGstin: string | null;
  warning: string | null;
  twoBRows: number;
  savedRows: number;
  erpRows: number;
  matched: number;
  potentialMatch: number;
  mismatch: number;
  missingInErp: number;
  missingIn2B: number;
  dateDifference: number;
  rows: GstBillRecoRow[];
};

export type GstPortalStep = {
  sessionId: string;
  status: "captcha" | "otp" | "error" | "complete";
  gstin: string;
  captchaImage: string;
  message: string;
  result: GstBillRecoResult | null;
};

function str(value: unknown): string {
  return value == null ? "" : String(value);
}

function num(value: unknown): number | null {
  if (value == null || value === "") return null;
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : null;
}

function rowFrom(raw: Record<string, unknown>): GstBillRecoRow {
  const ledgersRaw = raw.ledgers;
  const ledgers: Record<string, number | null> = {};
  if (ledgersRaw && typeof ledgersRaw === "object") {
    for (const [key, value] of Object.entries(ledgersRaw as Record<string, unknown>))
      ledgers[key] = num(value);
  }
  return {
    status: str(raw.status),
    companyName: str(raw.companyName),
    voucherType: str(raw.voucherType),
    voucherNo: str(raw.voucherNo),
    voucherDate: raw.voucherDate == null ? null : str(raw.voucherDate),
    refNo: str(raw.refNo),
    billDate: raw.billDate == null ? null : str(raw.billDate),
    twoBBillDate: raw.twoBBillDate == null ? null : str(raw.twoBBillDate),
    dateDiffers: raw.dateDiffers === true,
    matchReason: str(raw.matchReason),
    twoBBillNo: str(raw.twoBBillNo),
    billNo: str(raw.billNo),
    ledger: str(raw.ledger),
    party: str(raw.party),
    gstNo: str(raw.gstNo),
    grossAmount: num(raw.grossAmount),
    erpTaxable: num(raw.erpTaxable),
    twoBTaxable: num(raw.twoBTaxable),
    difference: num(raw.difference) ?? 0,
    totalC: num(raw.totalC),
    otherAll: num(raw.otherAll),
    cgst: num(raw.cgst),
    sgst: num(raw.sgst),
    igst: num(raw.igst),
    twoBIgst: num(raw.twoBIgst),
    twoBCgstSgst: num(raw.twoBCgstSgst),
    monthAsPer2B: str(raw.monthAsPer2B),
    twoBPeriod: str(raw.twoBPeriod),
    documentType: str(raw.documentType),
    attachmentCount: num(raw.attachmentCount) ?? 0,
    dmsRefType: str(raw.dmsRefType),
    dmsRefEntryNo: str(raw.dmsRefEntryNo),
    decisionKey: str(raw.decisionKey),
    decision: (["Matched", "Mismatch", "Missing"].includes(str(raw.decision)) ? str(raw.decision) : "") as GstBillRecoRow["decision"],
    decisionBy: str(raw.decisionBy),
    decisionReason: str(raw.decisionReason),
    erpVouchers: Array.isArray(raw.erpVouchers)
      ? (raw.erpVouchers as Record<string, unknown>[]).map((voucher) => ({
          source: str(voucher.source),
          companyName: str(voucher.companyName),
          voucherType: str(voucher.voucherType),
          voucherNo: str(voucher.voucherNo),
          voucherDate: voucher.voucherDate == null ? null : str(voucher.voucherDate),
          refNo: str(voucher.refNo),
        }))
      : [],
    ledgers,
  };
}

export function formatMoney(value: number | null | undefined): string {
  if (value == null || Number.isNaN(value)) return "";
  return value.toLocaleString("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
}

export function formatIsoDate(value: string | null | undefined): string {
  if (!value) return "";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return value.slice(0, 10);
  return date.toLocaleDateString("en-IN", { day: "2-digit", month: "short", year: "numeric" });
}

async function readError(response: Response): Promise<string> {
  try {
    const payload = (await response.json()) as { message?: string };
    if (payload?.message) return payload.message;
  } catch {
    /* response was not JSON */
  }
  return "GST bill reconciliation failed.";
}

export async function getGstBillCompanies(username: string): Promise<string[]> {
  const response = await fetch(getApiUrl(`/api/gst-bill-reco/companies?username=${encodeURIComponent(username)}`));
  if (!response.ok) throw new Error(await readError(response));
  const payload = (await response.json()) as unknown;
  return Array.isArray(payload) ? payload.map((name) => str(name).trim()).filter(Boolean) : [];
}

export async function runGstBillReco(
  input: {
    file: File;
    companyName: string;
    dateFrom: string;
    dateTo: string;
    amountTolerance: number;
    username: string;
  },
  signal?: AbortSignal,
): Promise<GstBillRecoResult> {
  const body = new FormData();
  body.append("username", input.username);
  body.append("file", input.file);
  body.append("companyName", input.companyName);
  body.append("dateFrom", input.dateFrom);
  body.append("dateTo", input.dateTo);
  body.append("amountTolerance", String(input.amountTolerance));
  const response = await fetch(getApiUrl("/api/gst-bill-reco/run"), { method: "POST", body, signal });
  if (!response.ok) throw new Error(await readError(response));
  const payload = (await response.json()) as Record<string, unknown>;
  return resultFrom(payload);
}

function resultFrom(payload: Record<string, unknown>): GstBillRecoResult {
  const rows = Array.isArray(payload.rows) ? payload.rows.map((row) => rowFrom(row as Record<string, unknown>)) : [];
  return {
    companyName: str(payload.companyName),
    dateFrom: str(payload.dateFrom),
    dateTo: str(payload.dateTo),
    amountTolerance: num(payload.amountTolerance) ?? 0,
    buyerGstin: payload.buyerGstin == null ? null : str(payload.buyerGstin),
    companyGstin: payload.companyGstin == null ? null : str(payload.companyGstin),
    warning: payload.warning == null ? null : str(payload.warning),
    twoBRows: num(payload.twoBRows) ?? 0,
    savedRows: num(payload.savedRows) ?? 0,
    erpRows: num(payload.erpRows) ?? 0,
    matched: num(payload.matched) ?? 0,
    potentialMatch: num(payload.potentialMatch) ?? rows.filter((row) => row.status === "Potential match").length,
    mismatch: num(payload.mismatch) ?? 0,
    missingInErp: num(payload.missingInErp) ?? 0,
    missingIn2B: num(payload.missingIn2B) ?? rows.filter((row) => row.status === "Missing in 2B").length,
    dateDifference: num(payload.dateDifference) ?? rows.filter((row) => row.status === "Matched" && row.dateDiffers).length,
    rows,
  };
}

function portalStepFrom(payload: Record<string, unknown>): GstPortalStep {
  const resultPayload = payload.result;
  return {
    sessionId: str(payload.sessionId),
    status: str(payload.status) as GstPortalStep["status"],
    gstin: str(payload.gstin),
    captchaImage: str(payload.captchaImage),
    message: str(payload.message),
    result: resultPayload && typeof resultPayload === "object"
      ? resultFrom(resultPayload as Record<string, unknown>)
      : null,
  };
}

async function postPortal(path: string, body: Record<string, unknown>): Promise<GstPortalStep> {
  const response = await fetch(getApiUrl(`/api/gst-bill-reco/portal/${path}`), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(await readError(response));
  return portalStepFrom((await response.json()) as Record<string, unknown>);
}

export function startGstPortalFetch(input: {
  companyName: string;
  dateFrom: string;
  dateTo: string;
  amountTolerance: number;
  username: string;
}): Promise<GstPortalStep> {
  return postPortal("start", input);
}

export function submitGstPortalCaptcha(
  sessionId: string,
  captcha: string,
  username: string,
): Promise<GstPortalStep> {
  return postPortal("captcha", { sessionId, captcha, username });
}

export function submitGstPortalOtp(
  sessionId: string,
  otp: string,
  username: string,
): Promise<GstPortalStep> {
  return postPortal("otp", { sessionId, otp, username });
}

export async function getGstErpVoucher(voucher: GstErpVoucherRef, username: string): Promise<GstErpVoucherDetail> {
  const query = new URLSearchParams({
    username,
    source: voucher.source,
    companyName: voucher.companyName,
    voucherType: voucher.voucherType,
    voucherNo: voucher.voucherNo,
    voucherDate: (voucher.voucherDate ?? "").slice(0, 10),
    refNo: voucher.refNo,
  });
  const response = await fetch(getApiUrl(`/api/gst-bill-reco/voucher?${query}`));
  if (!response.ok) throw new Error(await readError(response));
  return (await response.json()) as GstErpVoucherDetail;
}

export type GstJournalActionResult = { message: string; newJournalNo: string | null; year: string };

async function postJournalAction(
  path: "bill-no" | "reverse",
  voucher: GstErpVoucherRef,
  input: { username: string; newBillNo?: string; reversalDate?: string; reason?: string },
): Promise<GstJournalActionResult> {
  const response = await fetch(getApiUrl(`/api/gst-bill-reco/journal/${path}`), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      ...input,
      companyName: voucher.companyName,
      journalType: voucher.voucherType,
      journalNo: voucher.voucherNo,
      voucherDate: (voucher.voucherDate ?? "").slice(0, 10),
    }),
  });
  if (!response.ok) throw new Error(await readError(response));
  return (await response.json()) as GstJournalActionResult;
}

export function changeGstJournalBillNo(voucher: GstErpVoucherRef, newBillNo: string, reason: string, username: string) {
  return postJournalAction("bill-no", voucher, { username, newBillNo, reason });
}

export function postGstJournalReversal(voucher: GstErpVoucherRef, reversalDate: string, reason: string, username: string) {
  return postJournalAction("reverse", voucher, { username, reversalDate, reason });
}

async function postDecision(path: "decision" | "decision/undo", body: Record<string, unknown>): Promise<string> {
  const response = await fetch(getApiUrl(`/api/gst-bill-reco/${path}`), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  if (!response.ok) throw new Error(await readError(response));
  return str(((await response.json()) as Record<string, unknown>).message);
}

export function saveGstRecoDecision(groupName: string, row: GstBillRecoRow, decision: GstRecoDecision, reason: string, username: string) {
  return postDecision("decision", {
    username,
    companyName: groupName,
    decisionKey: row.decisionKey,
    decision,
    billNo: row.billNo,
    twoBBillNo: row.twoBBillNo,
    gstNo: row.gstNo,
    reason,
  });
}

export function undoGstRecoDecision(groupName: string, row: GstBillRecoRow, username: string) {
  return postDecision("decision/undo", { username, companyName: groupName, decisionKey: row.decisionKey });
}

export async function runGstBillRecoStored(input: {
  companyName: string;
  dateFrom: string;
  dateTo: string;
  amountTolerance: number;
  username: string;
}): Promise<GstBillRecoResult> {
  const body = new FormData();
  body.append("username", input.username);
  body.append("companyName", input.companyName);
  body.append("dateFrom", input.dateFrom);
  body.append("dateTo", input.dateTo);
  body.append("amountTolerance", String(input.amountTolerance));
  const response = await fetch(getApiUrl("/api/gst-bill-reco/run-stored"), { method: "POST", body });
  if (!response.ok) throw new Error(await readError(response));
  return resultFrom((await response.json()) as Record<string, unknown>);
}

export async function exportStoredGst2B(input: {
  companyName: string;
  dateFrom: string;
  dateTo: string;
  username: string;
}): Promise<Blob> {
  const query = new URLSearchParams({
    username: input.username,
    companyName: input.companyName,
    from: input.dateFrom,
    to: input.dateTo,
  });
  const response = await fetch(getApiUrl(`/api/gst-bill-reco/2b/export?${query}`));
  if (!response.ok) throw new Error(await readError(response));
  return response.blob();
}

export async function exportGstBillReco(rows: GstBillRecoRow[], username: string): Promise<Blob> {
  const response = await fetch(getApiUrl("/api/gst-bill-reco/export"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ rows, username }),
  });
  if (!response.ok) throw new Error(await readError(response));
  return response.blob();
}
