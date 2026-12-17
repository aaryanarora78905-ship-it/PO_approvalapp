import { getApiUrl } from "@/lib/api-config";

export type MrnLoadMode = "standard" | "withoutPo" | "rollInward";

export type MrnSearchRow = {
  srNo: string;
  sysDate: string | null;
  partyName: string;
  mrNo: string;
  godownName: string | null;
};

export type MrnSearchResponse = {
  rows: MrnSearchRow[];
  page: number;
  pageSize: number;
  hasMore: boolean;
};

export type MrnLine = {
  itemCode: string;
  itemName: string;
  unit: string;
  orderQty: number;
  pendingQty: number;
  challanQty: number;
  recdQty: number;
  acceptedQty: number;
  poNo: string;
  indentSubCode: string;
  lineGodown: string | null;
  netWt: number;
};

export type MrnHeader = {
  srNo: string;
  companyName: string;
  partyName: string;
  sysDate: string | null;
  mrNo: string;
  billNo: string;
  challanNo: string;
  deptt: string;
  reportType: string;
  godownName: string;
  godownLocked: boolean;
  remarks: string | null;
  lines: MrnLine[];
};

function str(v: unknown): string {
  return v == null ? "" : String(v);
}

function num(v: unknown): number {
  const n = Number(v);
  return Number.isFinite(n) ? n : 0;
}

export async function getMrnCompanies(): Promise<string[]> {
  const response = await fetch(getApiUrl("/api/mrn/companies"));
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

export async function getMrnGodowns(companyName: string): Promise<string[]> {
  const q = new URLSearchParams({ companyName });
  const response = await fetch(getApiUrl(`/api/mrn/godowns?${q}`));
  const payload = (await response.json()) as unknown;
  if (!response.ok) {
    const message =
      payload && typeof payload === "object" && "message" in payload
        ? String((payload as { message?: string }).message)
        : "";
    throw new Error(message || "Failed to load godowns");
  }
  return Array.isArray(payload) ? payload.map((n) => str(n).trim()).filter(Boolean) : [];
}

export async function searchMrns(
  filters: { companyName: string; query?: string; page: number; pageSize?: number; loadMode?: MrnLoadMode },
  signal?: AbortSignal,
): Promise<MrnSearchResponse> {
  const response = await fetch(getApiUrl("/api/mrn/search"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    signal,
    body: JSON.stringify({
      companyName: filters.companyName,
      query: filters.query,
      page: filters.page,
      pageSize: filters.pageSize,
      loadMode: filters.loadMode ?? "standard",
    }),
  });
  const payload = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(payload.message) || "MRN search failed");
  const raw = (payload.rows ?? payload.Rows ?? []) as Array<Record<string, unknown>>;
  return {
    rows: raw.map((r) => ({
      srNo: str(r.srNo ?? r.SrNo),
      sysDate: str(r.sysDate ?? r.SysDate) || null,
      partyName: str(r.partyName ?? r.PartyName),
      mrNo: str(r.mrNo ?? r.MrNo),
      godownName: str(r.godownName ?? r.GodownName) || null,
    })),
    page: num(payload.page ?? payload.Page),
    pageSize: num(payload.pageSize ?? payload.PageSize) || 30,
    hasMore: Boolean(payload.hasMore ?? payload.HasMore),
  };
}

export type MrnGodownSavePayload = {
  headerGodownName?: string;
  lines: { itemCode: string; indentSubCode: string; godownName: string }[];
  confirmStockMove: boolean;
  userName?: string;
};

export type MrnRollMaterialSummary = {
  srNo: string;
  partyName: string;
  billNo: string;
  isInternalVendor: boolean;
  lines: {
    itemCode: string;
    loomType: string;
    acceptedKg: number;
    rollKgSaved: number;
    isInternalVendor: boolean;
  }[];
};

export type MrnInternalRollRow = {
  transId: number;
  rollNo: string;
  netWt: number;
  quality: string;
  invNo: string;
};

export async function saveMrnGodowns(srNo: string, payload: MrnGodownSavePayload): Promise<{ success: boolean; message: string }> {
  const response = await fetch(getApiUrl(`/api/mrn/${encodeURIComponent(srNo.trim())}/godowns`), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(payload),
  });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(data.message) || str(data.Message) || "Godown save failed");
  return { success: Boolean(data.success ?? data.Success), message: str(data.message ?? data.Message) };
}

export async function getMrnRollMaterialSummary(srNo: string, signal?: AbortSignal): Promise<MrnRollMaterialSummary> {
  const response = await fetch(getApiUrl(`/api/mrn/${encodeURIComponent(srNo.trim())}/roll-material`), { signal });
  const payload = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(payload.message) || "Roll material summary failed");
  const linesRaw = (payload.lines ?? payload.Lines ?? []) as Array<Record<string, unknown>>;
  return {
    srNo: str(payload.srNo ?? payload.SrNo),
    partyName: str(payload.partyName ?? payload.PartyName),
    billNo: str(payload.billNo ?? payload.BillNo),
    isInternalVendor: Boolean(payload.isInternalVendor ?? payload.IsInternalVendor),
    lines: linesRaw.map((l) => ({
      itemCode: str(l.itemCode ?? l.ItemCode),
      loomType: str(l.loomType ?? l.LoomType),
      acceptedKg: num(l.acceptedKg ?? l.AcceptedKg),
      rollKgSaved: num(l.rollKgSaved ?? l.RollKgSaved),
      isInternalVendor: Boolean(l.isInternalVendor ?? l.IsInternalVendor),
    })),
  };
}

export async function listMrnDespatchRolls(
  companyName: string,
  billNo: string,
  itemCode: string,
  loomType: string,
  signal?: AbortSignal,
): Promise<MrnInternalRollRow[]> {
  const q = new URLSearchParams({ companyName, billNo, itemCode, loomType });
  const response = await fetch(getApiUrl(`/api/mrn/roll-material/despatch-rolls?${q}`), { signal });
  const payload = (await response.json()) as unknown;
  if (!response.ok) {
    const message =
      payload && typeof payload === "object" && "message" in payload ? String((payload as { message?: string }).message) : "";
    throw new Error(message || "Failed to load despatch rolls");
  }
  const raw = Array.isArray(payload) ? payload : [];
  return raw.map((r) => {
    const row = r as Record<string, unknown>;
    return {
      transId: num(row.transId ?? row.TransId),
      rollNo: str(row.rollNo ?? row.RollNo),
      netWt: num(row.netWt ?? row.NetWt),
      quality: str(row.quality ?? row.Quality),
      invNo: str(row.invNo ?? row.InvNo),
    };
  });
}

export async function saveMrnDespatchRolls(
  srNo: string,
  body: { itemCode: string; loomType: string; transIds: number[]; confirmWrite: boolean },
): Promise<string> {
  const response = await fetch(getApiUrl(`/api/mrn/${encodeURIComponent(srNo.trim())}/roll-material/despatch`), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(data.message) || "Roll save failed");
  return str(data.message);
}

export async function getMrn(srNo: string, loadMode: MrnLoadMode = "standard", signal?: AbortSignal): Promise<MrnHeader> {
  const q = loadMode !== "standard" ? `?loadMode=${encodeURIComponent(loadMode)}` : "";
  const response = await fetch(getApiUrl(`/api/mrn/${encodeURIComponent(srNo.trim())}${q}`), { signal });
  const payload = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(payload.message) || "MRN not found");
  const linesRaw = (payload.lines ?? payload.Lines ?? []) as Array<Record<string, unknown>>;
  return {
    srNo: str(payload.srNo ?? payload.SrNo),
    companyName: str(payload.companyName ?? payload.CompanyName),
    partyName: str(payload.partyName ?? payload.PartyName),
    sysDate: str(payload.sysDate ?? payload.SysDate) || null,
    mrNo: str(payload.mrNo ?? payload.MrNo),
    billNo: str(payload.billNo ?? payload.BillNo),
    challanNo: str(payload.challanNo ?? payload.ChallanNo),
    deptt: str(payload.deptt ?? payload.Deptt),
    reportType: str(payload.reportType ?? payload.ReportType),
    godownName: str(payload.godownName ?? payload.GodownName) || "Store Department",
    godownLocked: Boolean(payload.godownLocked ?? payload.GodownLocked),
    remarks: str(payload.remarks ?? payload.Remarks) || null,
    lines: linesRaw.map((l) => ({
      itemCode: str(l.itemCode ?? l.ItemCode),
      itemName: str(l.itemName ?? l.ItemName),
      unit: str(l.unit ?? l.Unit),
      orderQty: num(l.orderQty ?? l.OrderQty),
      pendingQty: num(l.pendingQty ?? l.PendingQty),
      challanQty: num(l.challanQty ?? l.ChallanQty),
      recdQty: num(l.recdQty ?? l.RecdQty),
      acceptedQty: num(l.acceptedQty ?? l.AcceptedQty),
      poNo: str(l.poNo ?? l.PoNo),
      indentSubCode: str(l.indentSubCode ?? l.IndentSubCode),
      lineGodown: str(l.lineGodown ?? l.LineGodown) || null,
      netWt: num(l.netWt ?? l.NetWt),
    })),
  };
}