import { getApiUrl } from "@/lib/api-config";
import { apiFetch, formatApiError, readApiJson } from "@/lib/api-fetch";

/**
 * ERP Account → Master → Ledger → Bulk Copy Ledger (ERP.FrmCopyLedger).
 * "Master Company" rows come from CommonLedgerMaster; other companies from LedgerMaster.
 * Rights: LoginRights.LedgerMasterDisplay (view) / LedgerMasterCreat (copy).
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

async function readOrThrow<T>(res: Response, fallback: string): Promise<T> {
  if (!res.ok) {
    const text = await res.text().catch(() => "");
    throw new Error(formatApiError(res.status, text, fallback));
  }
  return readApiJson<T>(res, fallback);
}

export async function getCopyLedgerSetup(username: string, signal?: AbortSignal): Promise<CopyLedgerSetup> {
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
