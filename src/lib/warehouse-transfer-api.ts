import { getApiUrl } from "@/lib/api-config";

export type WarehouseTransferRollRow = {
  rollNo: string;
  itemCode: string;
  itemName: string;
  quality: string;
  netWt: number;
  metre: number;
  status: string;
  marketingOrderNo: string;
};

export type WarehouseTransferRollResponse = {
  rows: WarehouseTransferRollRow[];
  page: number;
  pageSize: number;
  hasMore: boolean;
  note: string;
};

function str(v: unknown): string {
  return v == null ? "" : String(v);
}

function num(v: unknown): number {
  const n = Number(v);
  return Number.isFinite(n) ? n : 0;
}

export async function getWarehouseTransferGodowns(companyName: string): Promise<string[]> {
  const q = new URLSearchParams({ companyName });
  const response = await fetch(getApiUrl(`/api/warehouse-transfer/godowns?${q}`));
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

export async function executeWarehouseTransfer(body: {
  companyName: string;
  fromGodown: string;
  toGodown: string;
  rollType: string;
  transferDate: string;
  rollNos: string[];
  confirmWrite: boolean;
  userName?: string;
  despatchPartyName?: string;
  despatchInvNo?: string;
  despatchPurpose?: string;
  despatchType?: string;
  despatchMainRemarks?: string;
}): Promise<{ success: boolean; message: string; rollsTransferred?: number; packingListNo?: string | null }> {
  const response = await fetch(getApiUrl("/api/warehouse-transfer/execute"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(String(data.message ?? data.Message) || "Transfer failed");
  return {
    success: Boolean(data.success ?? data.Success),
    message: String(data.message ?? data.Message ?? ""),
    rollsTransferred: Number(data.rollsTransferred ?? data.RollsTransferred) || undefined,
    packingListNo: (data.packingListNo ?? data.PackingListNo) as string | null | undefined,
  };
}

export async function listWarehouseTransferRolls(
  filters: {
    companyName: string;
    fromGodown: string;
    rollType: string;
    dateFrom: string;
    dateTo: string;
    page: number;
    pageSize?: number;
  },
  signal?: AbortSignal,
): Promise<WarehouseTransferRollResponse> {
  const response = await fetch(getApiUrl("/api/warehouse-transfer/rolls"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    signal,
    body: JSON.stringify(filters),
  });
  const payload = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(payload.message) || "Roll list failed");
  const raw = (payload.rows ?? payload.Rows ?? []) as Array<Record<string, unknown>>;
  return {
    rows: raw.map((r) => ({
      rollNo: str(r.rollNo ?? r.RollNo),
      itemCode: str(r.itemCode ?? r.ItemCode),
      itemName: str(r.itemName ?? r.ItemName),
      quality: str(r.quality ?? r.Quality),
      netWt: num(r.netWt ?? r.NetWt),
      metre: num(r.metre ?? r.Metre),
      status: str(r.status ?? r.Status),
      marketingOrderNo: str(r.marketingOrderNo ?? r.MarketingOrderNo),
    })),
    page: num(payload.page ?? payload.Page),
    pageSize: num(payload.pageSize ?? payload.PageSize) || 50,
    hasMore: Boolean(payload.hasMore ?? payload.HasMore),
    note: str(payload.note ?? payload.Note),
  };
}