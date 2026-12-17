import { getApiUrl } from "@/lib/api-config";

export type IndiaMartIndentSearchRow = {
  indentNo: string;
  indentDate?: string | null;
  companyName?: string | null;
  lineCount: number;
};

export type IndiaMartIndentLineRow = {
  indentNo: string;
  indentSubCode: string;
  itemCode?: string | null;
  itemDesc?: string | null;
  qty: number;
  unit?: string | null;
  purpose?: string | null;
  companyName?: string | null;
};

export type IndiaMartRfqJobStatus = {
  index: number;
  indentNo: string;
  indentSubCode: string;
  productName: string;
  quantity: number;
  quantityUnit: string;
  status: string;
  message?: string | null;
};

export type IndiaMartBatchStatus = {
  batchId: string;
  status: string;
  message: string;
  needsOtp: boolean;
  jobs: IndiaMartRfqJobStatus[];
};

export type QueuedRfqJob = {
  indentNo: string;
  indentSubCode: string;
  productName: string;
  quantity: number;
  quantityUnit: string;
  specificationNotes?: string;
  widthNote?: string;
};

export type IndiaMartBuyerProfile = {
  buyerName: string;
  mobile: string;
  city: string;
  companyName: string;
};

/** Log in and land on Post Requirement (user completes OTP on their device). */
export const INDIA_MART_BUYER_POST_URL = "https://buyer.indiamart.com/login?tabname=postbl";

export const INDIA_MART_BUYER_HOME_URL = "https://buyer.indiamart.com/";

export function buildRfqNotes(job: QueuedRfqJob, buyer: IndiaMartBuyerProfile): string {
  const parts: string[] = [];
  if (job.specificationNotes?.trim()) parts.push(job.specificationNotes.trim());
  if (job.widthNote?.trim()) parts.push(job.widthNote.trim());
  parts.push(`Indent ${job.indentNo}, line ${job.indentSubCode}.`);
  if (buyer.companyName.trim()) parts.push(`Company: ${buyer.companyName.trim()}.`);
  if (buyer.city.trim()) parts.push(`City: ${buyer.city.trim()}.`);
  if (buyer.buyerName.trim()) parts.push(`Contact: ${buyer.buyerName.trim()}.`);
  if (buyer.mobile.trim()) parts.push(`Mobile: ${buyer.mobile.trim()}.`);
  return parts.join(" ");
}

export function formatAssistJobBlock(job: QueuedRfqJob, buyer: IndiaMartBuyerProfile, index: number): string {
  return [
    `--- Requirement ${index + 1} of 4 ---`,
    `Product / service: ${job.productName}`,
    `Quantity: ${job.quantity} ${job.quantityUnit}`,
    `Notes: ${buildRfqNotes(job, buyer)}`,
    "",
    "On IndiaMART: enter the product name → Next → quantity & unit → specs (optional) → delivery notes → Get Quotes.",
  ].join("\n");
}

export function formatAssistPack(jobs: QueuedRfqJob[], buyer: IndiaMartBuyerProfile): string {
  const header = [
    "IndiaMART requirements (from PO Portal)",
    buyer.companyName ? `Company: ${buyer.companyName}` : "",
    buyer.city ? `City: ${buyer.city}` : "",
    buyer.buyerName ? `Contact: ${buyer.buyerName}` : "",
    buyer.mobile ? `Mobile: ${buyer.mobile}` : "",
    "",
  ]
    .filter(Boolean)
    .join("\n");

  return header + jobs.map((j, i) => formatAssistJobBlock(j, buyer, i)).join("\n\n");
}

function str(value: unknown) {
  return typeof value === "string" ? value : "";
}

function num(value: unknown) {
  const n = Number(value);
  return Number.isFinite(n) ? n : 0;
}

function pascalKey(key: string) {
  if (!key) return key;
  return key.charAt(0).toLowerCase() + key.slice(1);
}

function rowFrom(payload: Record<string, unknown>): Record<string, unknown> {
  const out: Record<string, unknown> = {};
  for (const [k, v] of Object.entries(payload)) out[pascalKey(k)] = v;
  return out;
}

function indentSearchFrom(payload: Record<string, unknown>): IndiaMartIndentSearchRow {
  const p = rowFrom(payload);
  return {
    indentNo: str(p.indentNo),
    indentDate: (p.indentDate as string | null) ?? null,
    companyName: (p.companyName as string | null) ?? null,
    lineCount: num(p.lineCount),
  };
}

function indentLineFrom(payload: Record<string, unknown>): IndiaMartIndentLineRow {
  const p = rowFrom(payload);
  return {
    indentNo: str(p.indentNo),
    indentSubCode: str(p.indentSubCode),
    itemCode: (p.itemCode as string | null) ?? null,
    itemDesc: (p.itemDesc as string | null) ?? null,
    qty: num(p.qty),
    unit: (p.unit as string | null) ?? null,
    purpose: (p.purpose as string | null) ?? null,
    companyName: (p.companyName as string | null) ?? null,
  };
}

function jobFrom(payload: Record<string, unknown>): IndiaMartRfqJobStatus {
  const p = rowFrom(payload);
  return {
    index: num(p.index),
    indentNo: str(p.indentNo),
    indentSubCode: str(p.indentSubCode),
    productName: str(p.productName),
    quantity: num(p.quantity),
    quantityUnit: str(p.quantityUnit),
    status: str(p.status),
    message: (p.message as string | null) ?? null,
  };
}

function batchFrom(payload: Record<string, unknown>): IndiaMartBatchStatus {
  const p = rowFrom(payload);
  const jobsRaw = Array.isArray(payload.Jobs) ? payload.Jobs : Array.isArray(p.jobs) ? p.jobs : [];
  return {
    batchId: str(p.batchId),
    status: str(p.status),
    message: str(p.message),
    needsOtp: Boolean(p.needsOtp),
    jobs: jobsRaw.map((j) => jobFrom(j as Record<string, unknown>)),
  };
}

async function readError(response: Response) {
  try {
    const body = (await response.json()) as { message?: string };
    if (body?.message) return body.message;
  } catch {
    /* ignore */
  }
  return `${response.status} ${response.statusText}`;
}

export function mapErpUnitToIndiaMart(unit?: string | null) {
  const u = (unit ?? "").trim().toUpperCase();
  if (u === "MTR" || u === "METER" || u === "METERS") return "meter";
  if (u === "PCS" || u === "PC" || u === "PIECE" || u === "PIECES" || u === "NOS") return "Piece";
  if (u === "ROLL" || u === "ROLLS") return "Roll";
  if (u === "KG" || u === "KGS") return "Kgs";
  return unit?.trim() || "Piece";
}

export function suggestProductName(itemDesc?: string | null) {
  const text = (itemDesc ?? "").trim();
  if (!text) return "Industrial material";
  if (text.length <= 80) return text;
  return `${text.slice(0, 80).trimEnd()}…`;
}

export async function searchIndiaMartIndents(query: string): Promise<IndiaMartIndentSearchRow[]> {
  const q = new URLSearchParams({ q: query });
  const response = await fetch(getApiUrl(`/api/indiamart-sourcing/indents?${q}`));
  if (!response.ok) throw new Error(await readError(response));
  const data = await response.json();
  return Array.isArray(data) ? data.map((row) => indentSearchFrom(row as Record<string, unknown>)) : [];
}

export async function fetchIndiaMartIndentLines(indentNo: string): Promise<IndiaMartIndentLineRow[]> {
  const q = new URLSearchParams({ indentNo });
  const response = await fetch(getApiUrl(`/api/indiamart-sourcing/indents/lines?${q}`));
  if (!response.ok) throw new Error(await readError(response));
  const data = await response.json();
  return Array.isArray(data) ? data.map((row) => indentLineFrom(row as Record<string, unknown>)) : [];
}

export async function startIndiaMartBatch(input: {
  username: string;
  buyerName: string;
  mobile: string;
  city: string;
  companyName: string;
  jobs: QueuedRfqJob[];
}): Promise<IndiaMartBatchStatus> {
  const response = await fetch(getApiUrl("/api/indiamart-sourcing/batch/start"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({
      username: input.username,
      buyerName: input.buyerName,
      mobile: input.mobile,
      city: input.city,
      companyName: input.companyName,
      jobs: input.jobs.map((j) => ({
        indentNo: j.indentNo,
        indentSubCode: j.indentSubCode,
        productName: j.productName,
        quantity: j.quantity,
        quantityUnit: j.quantityUnit,
        specificationNotes: j.specificationNotes ?? "",
        widthNote: j.widthNote ?? "",
      })),
    }),
  });
  if (!response.ok) throw new Error(await readError(response));
  return batchFrom((await response.json()) as Record<string, unknown>);
}

export async function submitIndiaMartOtp(batchId: string, otp: string, username: string) {
  const response = await fetch(getApiUrl("/api/indiamart-sourcing/batch/otp"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ batchId, otp, username }),
  });
  if (!response.ok) throw new Error(await readError(response));
  return batchFrom((await response.json()) as Record<string, unknown>);
}

export async function getIndiaMartBatchStatus(batchId: string, username: string) {
  const q = new URLSearchParams({ username });
  const response = await fetch(getApiUrl(`/api/indiamart-sourcing/batch/${batchId}?${q}`));
  if (!response.ok) throw new Error(await readError(response));
  return batchFrom((await response.json()) as Record<string, unknown>);
}