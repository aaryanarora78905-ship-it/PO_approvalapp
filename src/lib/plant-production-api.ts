import { getApiUrl } from "@/lib/api-config";

async function read<T>(res: Response): Promise<T> {
  const data = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error((data as { message?: string }).message || "Request failed");
  return data as T;
}

function q(params: Record<string, string>) {
  return new URLSearchParams(params).toString();
}

export type LoomSetupAllocation = {
  loom: string;
  quality: string;
  mesh: string;
  gsm: string;
  sector: string;
  party: string;
  order: string;
  warp: string;
  weft: string;
  warpCode: string;
  weftCode: string;
  /** FG item code (ERP FGItemCode / colFGCode ValueMember) */
  fg: string;
  /** FG item name (ERP colFGCode DisplayMember) */
  fgName?: string;
  size: number;
  warpMesh: number;
  weftMesh: number;
  warpDnr: number;
  weftDnr: number;
  rfWidth: number;
  rfNo: number;
  shrinkage: number;
  tube: boolean;
};

export type BobbinStock = { itemCode: string; item: string; stock: number };

/** ERP FrmMISLOOMProductionEntryNew FG combo: Fabric / SF / UL (non-cutpc) items */
export type LoomFgItem = { code: string; name: string };

export function getLoomSetup(company: string, date: string, username?: string | null) {
  const params: Record<string, string> = { company, date };
  if (username?.trim()) params.username = username.trim();
  return fetch(getApiUrl(`/api/plant-production/loom?${q(params)}`)).then((r) =>
    read<{ allocations: LoomSetupAllocation[]; bobbins: BobbinStock[]; fgItems?: LoomFgItem[]; nextRollNo?: string }>(r),
  );
}

export function getLoomRecent(company: string, date: string, username?: string | null) {
  const params: Record<string, string> = { company, date };
  if (username?.trim()) params.username = username.trim();
  return fetch(getApiUrl(`/api/plant-production/loom/recent?${q(params)}`)).then((r) =>
    read<{ id: number; shift: string; loom: string; rolls: number; net: number }[]>(r),
  );
}

export type LoomRegisterRow = {
  recordLogId: number;
  companyName: string;
  entryDate: string;
  shift: string;
  userName: string;
  looms: number;
  rolls: number;
  netWt: number;
  metres: number;
};

export function listLoomRegister(params: {
  from: string;
  to: string;
  company?: string;
  username?: string;
  viewAll?: boolean;
}) {
  const query: Record<string, string> = {
    from: params.from,
    to: params.to,
    viewAll: params.viewAll ? "true" : "false",
  };
  if (params.company) query.company = params.company;
  if (params.username) query.username = params.username;
  return fetch(getApiUrl(`/api/plant-production/loom/register?${q(query)}`)).then((r) => read<LoomRegisterRow[]>(r));
}

export type CuttingRegisterRow = {
  companyName: string;
  entryDate: string;
  shift: string;
  buyerName: string;
  poNo: string;
  rolls: number;
  netWt: number;
  cutPcs: number;
  wastageKg: number;
};

export type CuttingRecentRow = {
  id: number;
  shift: string;
  rollNo: string;
  netWt: number;
  cutPcs: number;
  useFor: string;
  buyerName: string;
  poNo: string;
};

export function listCuttingRegister(params: {
  from: string;
  to: string;
  company?: string;
  username?: string;
  viewAll?: boolean;
}) {
  const query: Record<string, string> = {
    from: params.from,
    to: params.to,
    viewAll: params.viewAll ? "true" : "false",
  };
  if (params.company) query.company = params.company;
  if (params.username) query.username = params.username;
  return fetch(getApiUrl(`/api/plant-production/cutting/register?${q(query)}`)).then((r) => read<CuttingRegisterRow[]>(r));
}

export function getCuttingRecent(company: string, date: string, username?: string | null) {
  const params: Record<string, string> = { company, date };
  if (username?.trim()) params.username = username.trim();
  return fetch(getApiUrl(`/api/plant-production/cutting/recent?${q(params)}`)).then((r) =>
    read<CuttingRecentRow[]>(r),
  );
}

export type CuttingSaveLine = {
  useFor: string;
  rollNo: string;
  rollType?: string;
  size?: string;
  reqGsm?: string;
  color?: string;
  netWt: number;
  orderQty?: number;
  cutSize?: number;
  rollSize?: string;
  cutPcs: number;
  balCutPcs?: string;
  wastageKg?: number;
  remarks?: string;
  metre?: number;
  fgItemCode?: string;
  fgCutItemCode?: string;
};

export type CuttingRollOption = {
  partyName: string;
  marketingOrdNo: string;
  rollNo: string;
  partyRollNo: string;
  lamRollNo: string;
  quality: string;
  orderWt: number;
  reqGsm: string;
  netWt: number;
  quantity: number;
  category: string;
  metre: number;
  remarks: string;
  fgItemCode: string;
  fgCutItemCode: string;
};

export function listCuttingRolls(params: {
  company: string;
  warehouse?: string;
  rollType?: string;
  username?: string | null;
}) {
  const query: Record<string, string> = { company: params.company };
  if (params.warehouse) query.warehouse = params.warehouse;
  if (params.rollType) query.rollType = params.rollType;
  if (params.username?.trim()) query.username = params.username.trim();
  return fetch(getApiUrl(`/api/plant-production/cutting/rolls?${q(query)}`)).then((r) =>
    read<CuttingRollOption[]>(r),
  );
}

export function saveCutting(body: {
  company: string;
  userName: string;
  entryDate: string;
  shift: string;
  buyerName: string;
  poNo: string;
  marketingOrdNo?: string;
  headerOrderQty?: number;
  warehouse?: string;
  rollType?: string;
  useFor?: string;
  lines: CuttingSaveLine[];
}) {
  return fetch(getApiUrl("/api/plant-production/cutting/save"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }).then((r) => read<{ saved: number; transIds: number[]; stockPosted?: number }>(r));
}

export function getLoomEntry(company: string, id: number, username?: string | null) {
  const params: Record<string, string> = { company, id: String(id) };
  if (username?.trim()) params.username = username.trim();
  return fetch(getApiUrl(`/api/plant-production/loom/entry?${q(params)}`)).then((r) =>
    read<{
      loom: string; rollNo: string; quality: string; mesh: string; gsm: number; sector: string;
      metre: number; gross: number; tare: number; cover: number; net: number; gpm: number; actualGsm: number;
      remarks: string; party: string; order: string; warpQty: number; weftQty: number;
      warpCode: string; weftCode: string; fg: string;
    }[]>(r),
  );
}

export function saveLoom(body: unknown) {
  return fetch(getApiUrl("/api/plant-production/loom/save"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }).then((r) => read<{ recordLogId: number; rollNos: string[] }>(r));
}

export function deleteLoom(body: unknown) {
  return fetch(getApiUrl("/api/plant-production/loom/delete"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }).then((r) => read<{ ok: boolean }>(r));
}

export function getNeedleSetup(company: string, date: string, username?: string | null) {
  const params: Record<string, string> = { company, date };
  if (username?.trim()) params.username = username.trim();
  return fetch(getApiUrl(`/api/plant-production/needle?${q(params)}`)).then((r) =>
    read<{ fgItems: LoomFgItem[]; nextRollNo?: string }>(r),
  );
}

export function saveNeedle(body: unknown) {
  return fetch(getApiUrl("/api/plant-production/needle/save"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }).then((r) => read<{ rolls: { transId: number; rollNo: string }[]; net: number }>(r));
}

export function deleteNeedle(body: unknown) {
  return fetch(getApiUrl("/api/plant-production/needle/delete"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }).then((r) => read<{ ok: boolean }>(r));
}

export function getNeedleRecent(company: string, date: string, username?: string | null) {
  const params: Record<string, string> = { company, date };
  if (username?.trim()) params.username = username.trim();
  return fetch(getApiUrl(`/api/plant-production/needle/recent?${q(params)}`)).then((r) =>
    read<{ id: number; shift: string; rollNo: string; net: number; loom: string }[]>(r),
  );
}

export type LamListRoll = {
  rollNo: string;
  metre: number;
  gross: number;
  tare: number;
  net: number;
  originalNet: number;
  quality: string;
  gsm: string;
  outsideRoll: string;
  category: string;
  party: string;
  order: string;
  ulCode: string;
  lamCode: string;
  lamRoll: string;
};

export function getLaminationRolls(company: string, date: string, username?: string | null) {
  const params: Record<string, string> = { company, date };
  if (username?.trim()) params.username = username.trim();
  return fetch(getApiUrl(`/api/plant-production/lamination-rolls?${q(params)}`)).then((r) =>
    read<LamListRoll[]>(r),
  );
}

export function getLaminationMaterials(company: string, username?: string | null) {
  const params: Record<string, string> = { company };
  if (username?.trim()) params.username = username.trim();
  return fetch(getApiUrl(`/api/plant-production/lamination/materials?${q(params)}`)).then((r) =>
    read<{ godown: string; items: { itemCode: string; item: string; stock: number }[] }>(r),
  );
}

export function saveLamination(body: unknown) {
  return fetch(getApiUrl("/api/plant-production/lamination/save"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }).then((r) =>
    read<{ rolls: { transId: number; rollNo: string }[]; source: number; laminated: number; material: number; wastage: number }>(r),
  );
}

export function getLaminationRecent(company: string, date: string, username?: string | null) {
  const params: Record<string, string> = { company, date };
  if (username?.trim()) params.username = username.trim();
  return fetch(getApiUrl(`/api/plant-production/lamination/recent?${q(params)}`)).then((r) =>
    read<{ id: number; shift: string; rollNo: string; source: number; laminated: number }[]>(r),
  );
}
