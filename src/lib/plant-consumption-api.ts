import { getApiUrl } from "@/lib/api-config";

export type PlantBuyer = {
  name: string;
  orders: { orderNo: string; invoices: string[] }[];
};

export type PlantMaterial = {
  quality: string;
  grade: string;
  itemCode: string;
  stock: number;
};

export type PlantLine = {
  key: string;
  quality: string;
  grade: string;
  itemCode: string;
  stock: number;
  qty: string;
  percent: string;
  ppBags: string;
};

export type PlantRecent = {
  groupSrNo: number;
  entryDate: string;
  shift: string;
  product: string;
  productionType: string;
  consumption: number;
  wastage: number;
  netProduction: number;
  buyer: string;
  hod: string;
  excise: string;
};

async function read<T>(res: Response): Promise<T> {
  const data = await res.json().catch(() => ({}));
  if (!res.ok) throw new Error((data as { message?: string }).message || "Request failed");
  return data as T;
}

function withUser(params: Record<string, string>, username?: string | null) {
  if (username?.trim()) params.username = username.trim();
  return new URLSearchParams(params).toString();
}

export function getPlantCompanies(username?: string | null) {
  const qs = username?.trim()
    ? `?${new URLSearchParams({ username: username.trim() }).toString()}`
    : "";
  return fetch(getApiUrl(`/api/plant-consumption/companies${qs}`)).then((r) =>
    read<{ srNo: number; name: string }[]>(r),
  );
}

export function getPlantLookups(company: string, username?: string | null) {
  return fetch(getApiUrl(`/api/plant-consumption/lookups?${withUser({ company }, username)}`)).then((r) =>
    read<{ plants: string[]; sectors: string[]; buyers: PlantBuyer[] }>(r),
  );
}

export function getPlantSetup(company: string, plant: string, date: string, username?: string | null) {
  return fetch(
    getApiUrl(`/api/plant-consumption/plant?${withUser({ company, plant, date }, username)}`),
  ).then((r) =>
    read<{ subs: string[]; fromWarehouses: string[]; toWarehouses: string[]; products: string[] }>(r),
  );
}

export function getPlantMaterials(
  company: string,
  warehouse: string,
  date: string,
  username?: string | null,
) {
  return fetch(
    getApiUrl(`/api/plant-consumption/materials?${withUser({ company, warehouse, date }, username)}`),
  ).then((r) => read<PlantMaterial[]>(r));
}

export function getPlantRolls(
  company: string,
  plant: string,
  date: string,
  shift: string,
  username?: string | null,
) {
  return fetch(
    getApiUrl(`/api/plant-consumption/rolls?${withUser({ company, plant, date, shift }, username)}`),
  ).then((r) => read<{ rolls: number }>(r));
}

export function getPlantRecent(company: string, plant: string, date: string, username?: string | null) {
  return fetch(
    getApiUrl(`/api/plant-consumption/recent?${withUser({ company, plant, date }, username)}`),
  ).then((r) => read<PlantRecent[]>(r));
}

export function savePlantConsumption(body: unknown) {
  return fetch(getApiUrl("/api/plant-consumption/save"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }).then((r) => read<{ groupSrNo: number }>(r));
}

export function deletePlantConsumption(body: unknown) {
  return fetch(getApiUrl("/api/plant-consumption/delete"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }).then((r) => read<{ ok: boolean }>(r));
}

export function loadPlantEntry(company: string, groupSrNo: number, username?: string | null) {
  return fetch(
    getApiUrl(
      `/api/plant-consumption/entry?${withUser({ company, groupSrNo: String(groupSrNo) }, username)}`,
    ),
  ).then((r) =>
    read<{
      header: {
        entryDate: string;
        plant: string;
        plantSub: string;
        product: string;
        shift: string;
        sector: string;
        timeIn: string;
        timeOut: string;
        buyer: string;
        marketingInvoice: string;
        buyerOrderDate: string;
        productionType: string;
        wastage: number;
        trimWastage: number;
        sweepingWastage: number;
        fabricTrim: number;
        fabricWaste: number;
        lumpsWastage: number;
      };
      lines: { quality: string; grade: string; qty: number; itemCode: string }[];
    }>(r),
  );
}
