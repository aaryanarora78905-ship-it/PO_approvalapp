import { getApiUrl } from "@/lib/api-config";

export class LoomAllocationConfirmError extends Error {
  looms: number[];
  constructor(message: string, looms: number[]) {
    super(message);
    this.looms = looms;
  }
}

async function read<T>(res: Response): Promise<T> {
  const data = await res.json().catch(() => ({}));
  if (!res.ok) {
    const body = data as { message?: string; needsConfirm?: boolean; looms?: number[] };
    if (res.status === 409 && body.needsConfirm) throw new LoomAllocationConfirmError(body.message || "Already allocated", body.looms ?? []);
    throw new Error(body.message || "Request failed");
  }
  return data as T;
}

const BASE = "/api/plant-production/loom-allocation";

/** One row of ERP Prod_LoomAlocationMaster joined with Prod_LoomFormulaMaster. */
export type LoomAllocation = {
  srNo: number;
  loomNo: number;
  /** isActive = 'Yes' and ToDate IS NULL */
  isActive: boolean;
  /** ToDate IS NULL — ERP only loads these into Update / Delete. */
  isOpen: boolean;
  formulaId: number | null;
  formulaName: string;
  material: string;
  type: string;
  quality: string;
  mesh: string;
  size: number;
  reqGsm: number;
  color: string;
  sector: string;
  partyName: string;
  poNo: string;
  warpBobin: string;
  warpName: string;
  weftBobin: string;
  weftName: string;
  fgItemCode: string;
  fgName: string;
  allocationType: string;
  remarks: string;
  condWarp: string;
  condWeft: string;
  monoYarn: string;
  vent: number;
  condDnr: number;
  allocationDate: string;
  toDate: string | null;
  recordLogId: number;
};

export type LoomFormulaOption = {
  formulaId: number;
  formulaName: string;
  /** ERP "Show All Formula" text: Material Size Type DNR:a X b Mesh:cXd RF:e */
  description: string;
  material: string;
  type: string;
  size: number;
  warpDnr: number;
  weftDnr: number;
  warpMesh: number;
  weftMesh: number;
  rfWidth: number;
  shrinkage: number;
  mesh: string;
};

export type LoomItemOption = { code: string; name: string; stock: number | null };

export type LoomAllocationList = {
  companyId: number;
  companyName: string;
  isKpWoven: boolean;
  minDate: string;
  maxDate: string;
  allocations: LoomAllocation[];
  formulas: LoomFormulaOption[];
  bobbins: LoomItemOption[];
  conductiveYarns: LoomItemOption[];
  monoYarns: LoomItemOption[];
  fgItems: LoomItemOption[];
  colors: string[];
  sectors: string[];
  parties: string[];
  allocationTypes: string[];
  looms: number[];
  truncated: boolean;
};

export type LoomAllocationLine = {
  loomNo: number;
  reqGsm: number;
  color: string;
  sector: string;
  partyName: string;
  poNo: string;
  formulaId: number;
  warpBobin: string;
  weftBobin: string;
  remarks: string;
  size: number | null;
  allocationType: string;
  fgItemCode: string;
  condWarp: string;
  condWeft: string;
  monoYarn: string;
  vent: number | null;
  condDnr: number | null;
};

/** ERP GetLoomAllocationMaster row ("View Allocated Formula To Loom"). */
export type LoomAllocatedRow = {
  LoomNo: number;
  FormulaName: string | null;
  Material: string | null;
  Type: string | null;
  Size: number | null;
  WarpDNR: number | null;
  WeftDNR: number | null;
  WarpMesh: number | null;
  WeftMesh: number | null;
  RFWidth: number | null;
  ReqGSM: number | null;
  Color: string | null;
  Sector: string | null;
  PartyName: string | null;
  PONO: string | null;
  AllocationDate: string | null;
  ToDate: string | null;
  WarpBobin: string | null;
  WeftBobin: string | null;
  Remarks: string | null;
  AllocationType: string;
  FGItemCode: string | null;
};

function query(params: Record<string, string | null | undefined>) {
  const q = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) if (v != null && v !== "") q.set(k, v);
  return q.toString();
}

export function listLoomAllocations(params: { companyName: string; activeOnly: boolean; username?: string | null }) {
  const q = query({
    companyName: params.companyName,
    activeOnly: params.activeOnly ? "true" : "false",
    username: params.username?.trim(),
  });
  return fetch(getApiUrl(`${BASE}?${q}`)).then((r) => read<LoomAllocationList>(r));
}

/** ERP re-filters the Marketing Order list to the chosen party's PONOs. */
export function listLoomAllocationOrders(params: { companyName: string; party: string; username?: string | null }) {
  const q = query({ companyName: params.companyName, party: params.party, username: params.username?.trim() });
  return fetch(getApiUrl(`${BASE}/orders?${q}`)).then((r) => read<string[]>(r));
}

export function listAllocatedOn(params: { companyName: string; date: string; username?: string | null }) {
  const q = query({ companyName: params.companyName, date: params.date, username: params.username?.trim() });
  return fetch(getApiUrl(`${BASE}/allocated?${q}`)).then((r) => read<LoomAllocatedRow[]>(r));
}

export function saveLoomAllocations(body: {
  company: string;
  userName: string;
  allocationDate: string;
  confirmReallocate: boolean;
  rows: LoomAllocationLine[];
}) {
  return fetch(getApiUrl(BASE), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }).then((r) =>
    read<{
      saved: { loomNo: number; srNo: number; recordLogId: number; closedPrevious: boolean }[];
      /** ERP skips every row when any loom is missing from the loom master ("Please check Loom no."). */
      skipped: number[];
      missingLooms: number[];
      message: string;
    }>(r),
  );
}

export function updateLoomAllocation(srNo: number, body: { company: string; userName: string; row: LoomAllocationLine }) {
  return fetch(getApiUrl(`${BASE}/${srNo}`), {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }).then((r) => read<{ srNo: number; recordLogId: number }>(r));
}

/** ERP Delete: hard delete by RecordLogId (the previous allocation is not reopened). */
export function deleteLoomAllocation(srNo: number, body: { company: string; userName: string }) {
  return fetch(getApiUrl(`${BASE}/${srNo}`), {
    method: "DELETE",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }).then((r) => read<{ srNo: number; recordLogId: number }>(r));
}
