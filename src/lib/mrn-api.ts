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

export type MrnFormKind =
  | "withoutPo"
  | "withPo"
  | "withPoNoIndent"
  | "withIndent"
  | "purchaseInvoice"
  | "jobwork"
  | "jro"
  | "salesReturn";

export type MrnEntryLookups = {
  vendors: { firmName: string; isInternal: boolean; gstin: string }[];
  items: { itemCode: string; itemName: string; unit: string; loomType: string; hsn: string; rate: number }[];
  godowns: string[];
  departments: string[];
  categories: string[];
  subCategories: { category: string; subCategory: string }[];
  reportTypes: string[];
  paymentTerms: string[];
};

export async function getMrnLookups(companyName: string): Promise<MrnEntryLookups> {
  const q = new URLSearchParams({ companyName });
  const response = await fetch(getApiUrl(`/api/mrn/lookups?${q}`));
  const payload = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(payload.message) || "Failed to load MRN lists");
  const vendors = ((payload.vendors ?? payload.Vendors ?? []) as Array<Record<string, unknown>>).map((v) => ({
    firmName: str(v.firmName ?? v.FirmName),
    isInternal: Boolean(v.isInternal ?? v.IsInternal),
    gstin: str(v.gstin ?? v.Gstin),
  }));
  const items = ((payload.items ?? payload.Items ?? []) as Array<Record<string, unknown>>).map((v) => ({
    itemCode: str(v.itemCode ?? v.ItemCode),
    itemName: str(v.itemName ?? v.ItemName),
    unit: str(v.unit ?? v.Unit),
    loomType: str(v.loomType ?? v.LoomType),
    hsn: str(v.hsn ?? v.Hsn),
    rate: Number(v.rate ?? v.Rate ?? 0) || 0,
  }));
  const godowns = ((payload.godowns ?? payload.Godowns ?? []) as unknown[]).map((g) => str(g)).filter(Boolean);
  const departments = ((payload.departments ?? payload.Departments ?? []) as unknown[]).map((g) => str(g)).filter(Boolean);
  const categories = ((payload.categories ?? payload.Categories ?? []) as unknown[]).map((g) => str(g)).filter(Boolean);
  const subCategories = ((payload.subCategories ?? payload.SubCategories ?? []) as Array<Record<string, unknown>>).map((v) => ({
    category: str(v.category ?? v.Category),
    subCategory: str(v.subCategory ?? v.SubCategory),
  }));
  const reportTypes = ((payload.reportTypes ?? payload.ReportTypes ?? []) as unknown[]).map((g) => str(g)).filter(Boolean);
  const paymentTerms = ((payload.paymentTerms ?? payload.PaymentTerms ?? []) as unknown[]).map((g) => str(g)).filter(Boolean);
  return { vendors, items, godowns, departments, categories, subCategories, reportTypes, paymentTerms };
}

export async function getMrnInternalRolls(companyName: string, billNo: string, itemCode: string, loomType: string): Promise<{ rollNo: string; netWt: number }[]> {
  const q = new URLSearchParams({ companyName, billNo, itemCode, loomType });
  const response = await fetch(getApiUrl(`/api/mrn/internal-rolls?${q}`));
  const payload = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(payload.message) || "Failed to load despatch rolls");
  const note = str(payload.message ?? payload.Message);
  const rolls = ((payload.rolls ?? payload.Rolls ?? []) as Array<Record<string, unknown>>).map((r) => ({
    rollNo: str(r.rollNo ?? r.RollNo),
    netWt: num(r.netWt ?? r.NetWt),
  }));
  if (rolls.length === 0 && note) throw new Error(note);
  return rolls;
}

export async function postMrn(body: Record<string, unknown>): Promise<{ message: string; srNo: string }> {
  const response = await fetch(getApiUrl("/api/mrn/post"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(data.message ?? data.Message) || "MRN save failed");
  return { message: str(data.message ?? data.Message), srNo: str(data.srNo ?? data.SrNo) };
}

export async function cancelMrn(srNo: string, companyName: string): Promise<string> {
  const response = await fetch(getApiUrl(`/api/mrn/${encodeURIComponent(srNo.trim())}/cancel`), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ companyName }),
  });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(data.message ?? data.Message) || "Cancel failed");
  return str(data.message ?? data.Message);
}

export async function changeMrnBillDate(srNo: string, companyName: string, billDate: string, challanDate?: string): Promise<string> {
  const response = await fetch(getApiUrl(`/api/mrn/${encodeURIComponent(srNo.trim())}/bill-date`), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ companyName, billDate, challanDate: challanDate || null }),
  });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(data.message ?? data.Message) || "Bill date change failed");
  return str(data.message ?? data.Message);
}

export async function uncancelMrn(srNo: string, companyName: string): Promise<string> {
  const response = await fetch(getApiUrl(`/api/mrn/${encodeURIComponent(srNo.trim())}/uncancel`), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ companyName }),
  });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(data.message ?? data.Message) || "Uncancel failed");
  return str(data.message ?? data.Message);
}

export type MrnCancelInward = {
  srNo: string;
  mrNo: string;
  partyName: string;
  year: string;
  category: string;
  subCategory: string;
  reportType: string;
  requestStatus: string;
};

export type MrnCancelScreen = {
  years: string[];
  categories: string[];
  subCategories: { category: string; subCategory: string }[];
  reportTypes: string[];
  inwards: MrnCancelInward[];
  mrNos: string[];
  cancelled: { srNo: string; partyName: string; mrNo: string }[];
};

export type MrnScreenDetail = {
  srNo: string;
  companyName: string;
  partyName: string;
  mrNo: string;
  billNo: string;
  challanNo: string;
  year: string;
  category: string;
  subCategory: string;
  reportType: string;
  godownName: string;
  cancel: string;
  requestStatus: string;
  billDate: string | null;
  challanDate: string | null;
  sysDate: string | null;
  poNos: string[];
  lines: { itemCode: string; itemName: string; unit: string; acceptedQty: number; poNo: string; godownName: string }[];
};

function dateOnly(v: unknown): string | null {
  const text = str(v);
  return text ? text.slice(0, 10) : null;
}

export async function getMrnYears(): Promise<string[]> {
  const response = await fetch(getApiUrl("/api/mrn/years"));
  const payload = (await response.json()) as unknown;
  if (!response.ok) throw new Error("Failed to load years");
  return Array.isArray(payload) ? payload.map((n) => str(n).trim()).filter(Boolean) : [];
}

export async function getMrnCancelScreen(filters: {
  companyName: string; year?: string; reportType?: string; category?: string; subCategory?: string;
}): Promise<MrnCancelScreen> {
  const q = new URLSearchParams({ companyName: filters.companyName });
  if (filters.year) q.set("year", filters.year);
  if (filters.reportType) q.set("reportType", filters.reportType);
  if (filters.category) q.set("category", filters.category);
  if (filters.subCategory) q.set("subCategory", filters.subCategory);
  const response = await fetch(getApiUrl(`/api/mrn/cancel-screen?${q}`));
  const payload = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(payload.message) || "Failed to load cancel screen");
  const inwards = ((payload.inwards ?? payload.Inwards ?? []) as Array<Record<string, unknown>>).map((r) => ({
    srNo: str(r.srNo ?? r.SrNo),
    mrNo: str(r.mrNo ?? r.MrNo),
    partyName: str(r.partyName ?? r.PartyName),
    year: str(r.year ?? r.Year),
    category: str(r.category ?? r.Category),
    subCategory: str(r.subCategory ?? r.SubCategory),
    reportType: str(r.reportType ?? r.ReportType),
    requestStatus: str(r.requestStatus ?? r.RequestStatus),
  }));
  return {
    years: ((payload.years ?? payload.Years ?? []) as unknown[]).map((n) => str(n)).filter(Boolean),
    categories: ((payload.categories ?? payload.Categories ?? []) as unknown[]).map((n) => str(n)).filter(Boolean),
    subCategories: ((payload.subCategories ?? payload.SubCategories ?? []) as Array<Record<string, unknown>>).map((r) => ({
      category: str(r.category ?? r.Category),
      subCategory: str(r.subCategory ?? r.SubCategory),
    })),
    reportTypes: ((payload.reportTypes ?? payload.ReportTypes ?? []) as unknown[]).map((n) => str(n)).filter(Boolean),
    inwards,
    mrNos: ((payload.mrNos ?? payload.MrNos ?? []) as unknown[]).map((n) => str(n)).filter(Boolean),
    cancelled: ((payload.cancelled ?? payload.Cancelled ?? []) as Array<Record<string, unknown>>).map((r) => ({
      srNo: str(r.srNo ?? r.SrNo),
      partyName: str(r.partyName ?? r.PartyName),
      mrNo: str(r.mrNo ?? r.MrNo),
    })),
  };
}

export async function getMrnScreenDetail(srNo: string, companyName: string): Promise<MrnScreenDetail> {
  const q = new URLSearchParams({ srNo, companyName });
  const response = await fetch(getApiUrl(`/api/mrn/screen-detail?${q}`));
  const payload = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(payload.message) || "MRN not found");
  return {
    srNo: str(payload.srNo ?? payload.SrNo),
    companyName: str(payload.companyName ?? payload.CompanyName),
    partyName: str(payload.partyName ?? payload.PartyName),
    mrNo: str(payload.mrNo ?? payload.MrNo),
    billNo: str(payload.billNo ?? payload.BillNo),
    challanNo: str(payload.challanNo ?? payload.ChallanNo),
    year: str(payload.year ?? payload.Year),
    category: str(payload.category ?? payload.Category),
    subCategory: str(payload.subCategory ?? payload.SubCategory),
    reportType: str(payload.reportType ?? payload.ReportType),
    godownName: str(payload.godownName ?? payload.GodownName),
    cancel: str(payload.cancel ?? payload.Cancel),
    requestStatus: str(payload.requestStatus ?? payload.RequestStatus),
    billDate: dateOnly(payload.billDate ?? payload.BillDate),
    challanDate: dateOnly(payload.challanDate ?? payload.ChallanDate),
    sysDate: dateOnly(payload.sysDate ?? payload.SysDate),
    poNos: ((payload.poNos ?? payload.PoNos ?? []) as unknown[]).map((n) => str(n)).filter(Boolean),
    lines: ((payload.lines ?? payload.Lines ?? []) as Array<Record<string, unknown>>).map((l) => ({
      itemCode: str(l.itemCode ?? l.ItemCode),
      itemName: str(l.itemName ?? l.ItemName),
      unit: str(l.unit ?? l.Unit),
      acceptedQty: num(l.acceptedQty ?? l.AcceptedQty),
      poNo: str(l.poNo ?? l.PoNo),
      godownName: str(l.godownName ?? l.GodownName),
    })),
  };
}

export async function getMrnBillDateList(companyName: string, year?: string): Promise<{
  years: string[];
  rows: { srNo: string; mrNo: string; billDate: string | null; challanDate: string | null }[];
}> {
  const q = new URLSearchParams({ companyName });
  if (year) q.set("year", year);
  const response = await fetch(getApiUrl(`/api/mrn/bill-date-list?${q}`));
  const payload = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(payload.message) || "Failed to load inwards");
  return {
    years: ((payload.years ?? payload.Years ?? []) as unknown[]).map((n) => str(n)).filter(Boolean),
    rows: ((payload.rows ?? payload.Rows ?? []) as Array<Record<string, unknown>>).map((r) => ({
      srNo: str(r.srNo ?? r.SrNo),
      mrNo: str(r.mrNo ?? r.MrNo),
      billDate: dateOnly(r.billDate ?? r.BillDate),
      challanDate: dateOnly(r.challanDate ?? r.ChallanDate),
    })),
  };
}

export type MrnRequestRow = {
  srNo: number;
  companyName: string;
  requestDate: string | null;
  reportType: string;
  mrNo: string;
  storeInwardNo: string;
  reason: string;
  thingsToModify: string;
  loginName: string;
  status: string;
  hodApproval: string;
  hoApproval: string;
};

export async function getMrnRequests(kind: "cancellation" | "modification", companyName: string): Promise<MrnRequestRow[]> {
  const q = new URLSearchParams({ companyName });
  const path = kind === "cancellation" ? "cancellation-requests" : "modification-requests";
  const response = await fetch(getApiUrl(`/api/mrn/${path}?${q}`));
  const payload = (await response.json()) as unknown;
  if (!response.ok) throw new Error("Failed to load requests");
  const raw = Array.isArray(payload) ? payload as Array<Record<string, unknown>> : [];
  return raw.map((r) => ({
    srNo: num(r.srNo ?? r.SrNo),
    companyName: str(r.companyName ?? r.CompanyName),
    requestDate: dateOnly(r.requestDate ?? r.RequestDate),
    reportType: str(r.reportType ?? r.ReportType),
    mrNo: str(r.mrNo ?? r.MrNo),
    storeInwardNo: str(r.storeInwardNo ?? r.StoreInwardNo),
    reason: str(r.reason ?? r.Reason),
    thingsToModify: str(r.thingsToModify ?? r.ThingsToModify),
    loginName: str(r.loginName ?? r.LoginName),
    status: str(r.status ?? r.Status),
    hodApproval: str(r.hodApproval ?? r.HodApproval),
    hoApproval: str(r.hoApproval ?? r.HoApproval),
  }));
}

export async function updateMrnRequest(kind: "cancellation" | "modification", body: Record<string, unknown>): Promise<string> {
  const path = kind === "cancellation" ? "cancellation-requests" : "modification-requests";
  const response = await fetch(getApiUrl(`/api/mrn/${path}`), {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(data.message ?? data.Message) || "Request update failed");
  return str(data.message ?? data.Message);
}

export async function deleteMrnRequest(kind: "cancellation" | "modification", srNo: number, companyName: string): Promise<string> {
  const path = kind === "cancellation" ? "cancellation-requests" : "modification-requests";
  const q = new URLSearchParams({ companyName });
  const response = await fetch(getApiUrl(`/api/mrn/${path}/${srNo}?${q}`), { method: "DELETE" });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(data.message ?? data.Message) || "Request delete failed");
  return str(data.message ?? data.Message);
}

export async function saveMrnRequest(kind: "cancellation" | "modification", body: Record<string, unknown>): Promise<string> {
  const path = kind === "cancellation" ? "cancellation-requests" : "modification-requests";
  const response = await fetch(getApiUrl(`/api/mrn/${path}`), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(data.message ?? data.Message) || "Request save failed");
  return str(data.message ?? data.Message);
}

export type MrnSendHoRow = {
  srNo: string;
  mrNo: string;
  date: string;
  partyName: string;
  billNo: string;
  billAmount: number;
  sendTo: string;
  accountHead: string;
  courierDate: string;
};

export async function getMrnSendHo(companyName: string, reportType: string, from: string, to: string): Promise<MrnSendHoRow[]> {
  const q = new URLSearchParams({ companyName, reportType, from, to });
  const response = await fetch(getApiUrl(`/api/mrn/send-to-ho?${q}`));
  const payload = (await response.json()) as unknown;
  if (!response.ok) throw new Error("Failed to load MRN list");
  const raw = Array.isArray(payload) ? payload as Array<Record<string, unknown>> : [];
  return raw.map((r) => ({
    srNo: str(r.srNo ?? r.SrNo),
    mrNo: str(r.mrNo ?? r.MrNo),
    date: str(r.date ?? r.Date),
    partyName: str(r.partyName ?? r.PartyName),
    billNo: str(r.billNo ?? r.BillNo),
    billAmount: num(r.billAmount ?? r.BillAmount),
    sendTo: str(r.sendTo ?? r.SendTo),
    accountHead: str(r.accountHead ?? r.AccountHead),
    courierDate: str(r.courierDate ?? r.CourierDate),
  }));
}

export async function saveMrnSendHo(companyName: string, rows: MrnSendHoRow[], courierDate: string): Promise<string> {
  const response = await fetch(getApiUrl("/api/mrn/send-to-ho"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ companyName, rows, courierDate }),
  });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(data.message ?? data.Message) || "Save failed");
  return str(data.message ?? data.Message);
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