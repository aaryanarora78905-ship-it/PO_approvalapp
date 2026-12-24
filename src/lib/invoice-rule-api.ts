import { getApiUrl } from "@/lib/api-config";

async function post(path: string, body: unknown) {
  const response = await fetch(getApiUrl(path), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  const data = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error((data as { message?: string }).message || "Request failed");
  return data as { message: string };
}

export function adjustPackingList(companyName: string, packingListNo: string, removeFromDespatch: boolean) {
  return post("/api/invoice-rule/packing-list", { companyName, packingListNo, removeFromDespatch });
}

export function moveBagToDespatch(companyName: string, fromGodown: string, bagItemCode: string, kg: number) {
  return post("/api/invoice-rule/bag-to-despatch", { companyName, fromGodown, bagItemCode, kg });
}

export function savePackingDocument(body: unknown) {
  return post("/api/invoice-rule/packing-list/save", body);
}

export function saveExportDocument(body: unknown) {
  return post("/api/invoice-rule/export/save", body);
}

export function saveChallanDocument(body: unknown) {
  return post("/api/invoice-rule/challan/save", body);
}

export type SubsidiaryChallan = { no: string; date: string; commodity: string; heading: string; unit: string; balance: number; itemCode: string };

export async function getSubsidiaryLookups(company: string, buyer = "", year = "") {
  const response = await fetch(getApiUrl(`/api/invoice-rule/subsidiary/lookups?company=${encodeURIComponent(company)}&buyer=${encodeURIComponent(buyer)}&year=${encodeURIComponent(year)}`));
  const data = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error((data as { message?: string }).message || "Could not load subsidiary lists");
  return data as { godowns: string[]; challans: SubsidiaryChallan[] };
}

export function saveSubsidiaryDocument(body: unknown) {
  return post("/api/invoice-rule/subsidiary/save", body);
}

async function get<T>(path: string, fallback: string) {
  const response = await fetch(getApiUrl(path));
  const data = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error((data as { message?: string }).message || fallback);
  return data as T;
}

export type FibcPendingBail = {
  transId: number;
  sysDate: string;
  partyName: string;
  marketingOrdNo: string;
  buyerOrdNo: string;
  bailNo: string;
  bailPcs: number;
  bailWt: number;
  palatWt: number;
  itemCode: string;
};

export type FibcDespatchRow = {
  transid: number;
  sysdate: string;
  PartyName: string;
  PONO: string;
  BailNo: string;
  Qty: number;
  Wt: number;
  InvNo: string;
  PACKINGLISTNO: string;
  ExciseNo: number | null;
  vVehicleNo: string;
  ReceivingCompany: string;
  Color: string;
  PrintLable: string;
  ContainerNo: string;
  BailCoverWt: number | null;
  Remarks: string;
  LoginName: string;
};

export function getFibcPending(company: string, date: string) {
  return get<FibcPendingBail[]>(`/api/invoice-rule/fibc/pending?company=${encodeURIComponent(company)}&date=${date}`, "Could not load pending bails");
}

export function getFibcRecent(company: string, from?: string) {
  return get<FibcDespatchRow[]>(`/api/invoice-rule/fibc/recent?company=${encodeURIComponent(company)}${from ? `&from=${from}` : ""}`, "Could not load despatches");
}

export function getFibcInternalCompanies() {
  return get<string[]>("/api/invoice-rule/fibc/internal-companies", "Could not load internal companies");
}

export type FibcDespatchBody = {
  companyName: string;
  despatchDate: string;
  invoiceNo: string;
  exciseNo: string;
  vehicle: string;
  remarks: string;
  containerNo: string;
  internalMove: boolean;
  receivingCompany: string;
  userName: string;
  bails: { transId: number; palletWt: string; coverWt: string; printLabel: string; colour: string }[];
};

export async function saveFibcDespatch(body: FibcDespatchBody) {
  return (await post("/api/invoice-rule/fibc/save", body)) as { message: string; packingListNo: string };
}

async function send(method: "DELETE", path: string) {
  const response = await fetch(getApiUrl(path), { method });
  const data = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error((data as { message?: string }).message || "Request failed");
  return data as { message: string };
}

export type FibcUpdateBody = {
  companyName: string;
  transId: number;
  packingListNo: string;
  invoiceNo: string;
  remarks: string;
  vehicle: string;
  printLabel: string;
  exciseNo: string;
  containerNo: string;
  coverWt: string;
  colour: string;
  internalMove: boolean;
  receivingCompany: string;
  userName: string;
  addBails: FibcDespatchBody["bails"];
};

export function updateFibcDespatch(body: FibcUpdateBody) {
  return post("/api/invoice-rule/fibc/update", body);
}

export function deleteFibcDespatch(company: string, transId: number) {
  return send("DELETE", `/api/invoice-rule/fibc/${transId}?company=${encodeURIComponent(company)}`);
}

export function renumberFibcExcise(companyName: string, packingListNo: string) {
  return post("/api/invoice-rule/fibc/renumber", { companyName, packingListNo });
}

export function updateFibcPackingList(companyName: string, packingListNo: string, change: { invoiceNo: string } | { receivingCompany: string }) {
  return post("/api/invoice-rule/fibc/packing-list", { companyName, packingListNo, ...change });
}

export type FibcTransferOrder = { MarketingOrdNo: string; PONO: string; BagPcs: number; PartyName: string };

export function getFibcTransferOrders(company: string) {
  return get<FibcTransferOrder[]>(`/api/invoice-rule/fibc/transfer-orders?company=${encodeURIComponent(company)}`, "Could not load orders");
}

export function transferFibcBails(body: {
  companyName: string;
  transferDate: string;
  partyName: string;
  buyerOrdNo: string;
  marketingOrdNo: string;
  userName: string;
  transIds: number[];
}) {
  return post("/api/invoice-rule/fibc/transfer", body);
}

export type SmallBagPendingBail = {
  SysDate: string;
  PartyName: string;
  MarketingOrdNo: string;
  BuyerOrdNo: string;
  BailNo: string;
  BailPcs: number;
  BailWt: number;
  PalatWt: number;
  TransId: number;
  BagSize: string;
  Remark: string;
  IndexNo: number | null;
  InternalBailNo: string;
  ItemCode: string;
};

export type SmallBagDespatchRow = {
  TransId: number;
  SysDate: string;
  PartyName: string;
  MarketingOrdNo: string;
  BuyerOrdNo: string;
  BailNo: string;
  PCS: number;
  Weight: number;
  InvNo: string;
  Remarks: string;
  PACKINGLISTNO: string;
  ReceivingCompany: string;
  BagEntryId: number;
};

export function getSmallBagParties(company: string) {
  return get<string[]>(`/api/invoice-rule/small-bag/parties?company=${encodeURIComponent(company)}`, "Could not load parties");
}

export function getSmallBagPending(company: string, parties: string[]) {
  const query = parties.map((party) => `&party=${encodeURIComponent(party)}`).join("");
  return get<SmallBagPendingBail[]>(`/api/invoice-rule/small-bag/pending?company=${encodeURIComponent(company)}${query}`, "Could not load pending bails");
}

export function getSmallBagRecent(company: string, date: string) {
  return get<SmallBagDespatchRow[]>(`/api/invoice-rule/small-bag/recent?company=${encodeURIComponent(company)}&date=${date}`, "Could not load despatches");
}

export type SmallBagDespatchBody = {
  companyName: string;
  despatchDate: string;
  invoiceNo: string;
  remarks: string;
  internalMove: boolean;
  receivingCompany: string;
  bails: { transId: number; pcs: string; weight: string; palletWt: string }[];
};

export async function saveSmallBagDespatch(body: SmallBagDespatchBody) {
  return (await post("/api/invoice-rule/small-bag/save", body)) as { message: string; packingListNo: string };
}

export function updateSmallBagDespatch(body: SmallBagDespatchBody & { transId: number }) {
  return post("/api/invoice-rule/small-bag/update", body);
}

export function deleteSmallBagDespatch(company: string, transId: number) {
  return send("DELETE", `/api/invoice-rule/small-bag/${transId}?company=${encodeURIComponent(company)}`);
}

export function updateSmallBagInternal(companyName: string, packingListNo: string, receivingCompany: string) {
  return post("/api/invoice-rule/small-bag/internal", { companyName, packingListNo, receivingCompany });
}
