import { getApiUrl } from "@/lib/api-config";
import { apiFetch, formatApiError, isHtmlResponse, readApiJson } from "@/lib/api-fetch";

/**
 * ERP Account → Master → Ledger → Bulk Copy Ledger (ERP.FrmCopyLedger).
 * "Master Company" rows come from CommonLedgerMaster; other companies from LedgerMaster.
 * Rights: LoginRights.LedgerMasterDisplay (view) / LedgerMasterCreat (copy) /
 * LedgerMasterUpdate (edit) / UpLedgerName (rename).
 */
export const MASTER_COMPANY = "Master Company";

export type CopyLedgerCompany = {
  name: string;
  companyId: number;
  isMaster: boolean;
};

export type CopyLedgerSetup = {
  username: string;
  masterCompanyName: string;
  companies: CopyLedgerCompany[];
  canDisplay: boolean;
  canCreate: boolean;
  /** LoginRights.LedgerMasterUpdate (access_id 406). */
  canUpdate: boolean;
  /** LoginRights.UpLedgerName (access_id 410) — needed to change a ledger's name. */
  canRename: boolean;
  sourceNotes?: string;
};

export type CopyLedgerRow = {
  srNo: number;
  companyName: string;
  ledgerName: string;
  groupName: string;
  gstin: string;
  category: string;
  mainCategory: string;
  repName: string;
  existsInTarget: boolean;
};

export type CopyLedgerTargetRow = {
  companyName: string;
  ledgerName: string;
  groupName: string;
};

export type CopyLedgerList = {
  fromCompany: string;
  toCompany: string;
  totalCount: number;
  truncated: boolean;
  ledgers: CopyLedgerRow[];
  targetLedgers: CopyLedgerTargetRow[];
};

export type CopyLedgerRequest = {
  username: string;
  fromCompany: string;
  toCompany?: string | null;
  copyToAll: boolean;
  srNos: number[];
};

export type CopyLedgerResult = {
  copiedCount: number;
  skippedCount: number;
  message: string;
  companies: { companyName: string; copiedCount: number; skippedCount: number }[];
};

export type CopyLedgerGroupOption = {
  groupName: string;
  category: string;
  mainCategory: string;
  ledgerCount: number;
};

export type CopyLedgerFieldLimits = {
  ledgerName: number;
  groupName: number;
  category: number;
  mainCategory: number;
  gstin: number;
  repName: number;
  /** Max length per optional text field, keyed by `CreateLedgerTextField`. */
  fields: Partial<Record<CreateLedgerTextField, number>>;
};

export type CopyLedgerAddLookups = {
  groups: CopyLedgerGroupOption[];
  categories: string[];
  mainCategories: string[];
  repNames: string[];
  titles: string[];
  cities: string[];
  states: string[];
  countries: string[];
  taxTypes: string[];
  invoiceTypes: string[];
  accountTypes: string[];
  bankNames: string[];
  paymentTerms: string[];
  tdsDeductees: string[];
  tdsSections: string[];
  natureOfPayments: string[];
  methodsOfCalculation: string[];
  ledgerTypes: string[];
  msmeClasses: string[];
  blockNames: string[];
  schedule6Heads: string[];
  maxLengths: CopyLedgerFieldLimits;
};

/** Optional text columns of CommonLedgerMaster (camelCase of the API property). */
export type CreateLedgerTextField =
  | "aliasCompanyName"
  | "title"
  | "houseNo"
  | "landmark1"
  | "landmark2"
  | "address"
  | "city"
  | "state"
  | "country"
  | "pinCode"
  | "contactName"
  | "contactNo"
  | "telNo2"
  | "faxNo"
  | "email"
  | "emailCc"
  | "website"
  | "panNo"
  | "tinNo"
  | "cstNo"
  | "eccNo"
  | "exciseNo"
  | "iecCode"
  | "msmeNumber"
  | "serviceTax"
  | "vatClass"
  | "taxType"
  | "typeOfInvoice"
  | "bankName"
  | "bankAccNo"
  | "accType"
  | "ifscCode"
  | "micrCode"
  | "branchName"
  | "branchCode"
  | "ibanCode"
  | "swiftCode"
  | "natureOfPayment"
  | "tdsDeductee"
  | "sectionCode"
  | "bsrCode"
  | "methodOfCalculation"
  | "paymentTerms"
  | "vendorCode"
  | "companyCode"
  | "ledgerType"
  | "blockName"
  | "underSchedule6";

/** Yes/No flags; the API stores them as ERP 'yes'/'no' or 1/0 per column. */
export type CreateLedgerFlagField =
  | "vatIncluded"
  | "assessableValue"
  | "isGovComp"
  | "isTds"
  | "isTcsApp"
  | "isBillWise"
  | "isHold"
  | "isInterCompany"
  | "isMrn"
  | "isInvoice"
  | "isInventory"
  | "isCostCenter"
  | "isAccClose"
  | "isCashFlowAllow"
  | "isPnlAc"
  | "isAddDepreciation";

export type CreateLedgerRequest = {
  username: string;
  ledgerName: string;
  groupName: string;
  category: string;
  mainCategory: string;
  gstin?: string;
  repName?: string;
  tdsRate?: number | null;
  percentageOfCalculation?: number | null;
  /** yyyy-MM-dd */
  fromDate?: string | null;
  /** yyyy-MM-dd */
  toDate?: string | null;
  copyToCompanies: string[];
  copyToAll: boolean;
} & Partial<Record<CreateLedgerTextField, string>> &
  Partial<Record<CreateLedgerFlagField, boolean>>;

export type CreateLedgerResult = {
  srNo: number;
  ledgerName: string;
  copiedCount: number;
  skippedCount: number;
  message: string;
  companies: { companyName: string; copiedCount: number; skippedCount: number }[];
};

/** One ledger as loaded into the Edit Ledger form. `companyId` 0 = Master Company (CommonLedgerMaster). */
export type LedgerDetail = Omit<
  CreateLedgerRequest,
  "username" | "copyToCompanies" | "copyToAll"
> & {
  srno: number;
  companyId: number;
  companyName: string;
  isMasterCompany: boolean;
  /** ISO date-time, e.g. 2025-04-01T00:00:00 */
  fromDate?: string | null;
  toDate?: string | null;
};

export type UpdateLedgerRequest = Omit<CreateLedgerRequest, "copyToCompanies" | "copyToAll"> & {
  srno: number;
  companyId: number;
};

export type UpdateLedgerResult = {
  srno: number;
  companyId: number;
  companyName: string;
  ledgerName: string;
  oldLedgerName: string;
  renamed: boolean;
  message: string;
};

/** Gateway / proxy statuses (incl. Cloudflare 520–524) that mean the API did not answer in time. */
const SLOW_SERVER_STATUSES = new Set([502, 503, 504, 520, 521, 522, 523, 524]);

function jsonMessage(raw: string): string | null {
  try {
    const parsed = JSON.parse(raw);
    const msg =
      (typeof parsed?.message === "string" && parsed.message.trim()) ||
      (typeof parsed?.error === "string" && parsed.error.trim()) ||
      (typeof parsed?.title === "string" && parsed.title.trim());
    return msg && !isHtmlResponse(msg) ? msg : null;
  } catch {
    return null;
  }
}

/** Keeps the API's `{ message }`; otherwise names the HTTP status so failures are not silent. */
function ledgerApiError(status: number, body: string, fallback: string): string {
  const raw = body.trim();
  const msg = raw && !isHtmlResponse(raw) ? jsonMessage(raw) : null;
  if (msg) return msg;

  const base = fallback.replace(/\.\s*$/, "");
  if (SLOW_SERVER_STATUSES.has(status)) {
    return `${base} (HTTP ${status}): the server took too long to respond. Please retry.`;
  }
  const withStatus = `${base} (HTTP ${status}). Please retry.`;
  if (!raw || isHtmlResponse(raw)) return withStatus;
  return formatApiError(status, raw, withStatus);
}

async function readOrThrow<T>(res: Response, fallback: string): Promise<T> {
  if (!res.ok) {
    const text = await res.text().catch(() => "");
    throw new Error(ledgerApiError(res.status, text, fallback));
  }
  return readApiJson<T>(res, fallback);
}

export async function getCopyLedgerSetup(
  username: string,
  signal?: AbortSignal,
): Promise<CopyLedgerSetup> {
  const res = await apiFetch(
    getApiUrl(`/api/copy-ledger/setup?username=${encodeURIComponent(username)}`),
    { signal },
  );
  return readOrThrow<CopyLedgerSetup>(res, "Could not load companies.");
}

export async function getCopyLedgerList(
  params: {
    fromCompany: string;
    toCompany?: string;
    commonIncExp: boolean;
    search?: string;
    username: string;
  },
  signal?: AbortSignal,
): Promise<CopyLedgerList> {
  const qs = new URLSearchParams({
    fromCompany: params.fromCompany,
    toCompany: params.toCompany ?? "",
    commonIncExp: String(params.commonIncExp),
    search: params.search ?? "",
    username: params.username,
  });
  const res = await apiFetch(getApiUrl(`/api/copy-ledger/ledgers?${qs.toString()}`), { signal });
  return readOrThrow<CopyLedgerList>(res, "Could not load ledgers.");
}

export async function copyLedgers(request: CopyLedgerRequest): Promise<CopyLedgerResult> {
  const res = await apiFetch(getApiUrl("/api/copy-ledger/copy"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(request),
  });
  return readOrThrow<CopyLedgerResult>(res, "Copy failed.");
}

export async function getCopyLedgerAddLookups(
  username: string,
  signal?: AbortSignal,
): Promise<CopyLedgerAddLookups> {
  const res = await apiFetch(
    getApiUrl(`/api/copy-ledger/add-lookups?username=${encodeURIComponent(username)}`),
    { signal },
  );
  return readOrThrow<CopyLedgerAddLookups>(res, "Could not load ledger groups.");
}

export async function createLedger(request: CreateLedgerRequest): Promise<CreateLedgerResult> {
  const res = await apiFetch(getApiUrl("/api/copy-ledger/create"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(request),
  });
  return readOrThrow<CreateLedgerResult>(res, "Could not create ledger.");
}

export async function getLedgerDetail(
  username: string,
  companyId: number,
  srno: number,
  signal?: AbortSignal,
): Promise<LedgerDetail> {
  const qs = new URLSearchParams({
    username,
    companyId: String(companyId),
    srno: String(srno),
  });
  const res = await apiFetch(getApiUrl(`/api/copy-ledger/detail?${qs.toString()}`), { signal });
  return readOrThrow<LedgerDetail>(res, "Could not load ledger.");
}

export async function updateLedger(request: UpdateLedgerRequest): Promise<UpdateLedgerResult> {
  const res = await apiFetch(getApiUrl("/api/copy-ledger/update"), {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(request),
  });
  return readOrThrow<UpdateLedgerResult>(res, "Could not save ledger.");
}
