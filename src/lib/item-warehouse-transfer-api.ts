import { getApiUrl } from "@/lib/api-config";

export type ItemWarehouseTransferRow = {
  itemCode: string;
  itemName: string;
  groupName: string;
  stockInHand: number;
  transferBlocked: boolean;
};

function str(v: unknown): string {
  return v == null ? "" : String(v);
}

function num(v: unknown): number {
  const n = Number(v);
  return Number.isFinite(n) ? n : 0;
}

export async function getItemWarehouseTransferGodowns(companyName: string): Promise<string[]> {
  const q = new URLSearchParams({ companyName });
  const response = await fetch(getApiUrl(`/api/item-warehouse-transfer/godowns?${q}`));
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

export async function listItemWarehouseTransferItems(
  body: {
    companyName: string;
    fromGodown: string;
    asOfDate?: string;
    onlyPositiveStock?: boolean;
    query?: string;
    page: number;
    pageSize?: number;
  },
  signal?: AbortSignal,
): Promise<{ rows: ItemWarehouseTransferRow[]; hasMore: boolean }> {
  const response = await fetch(getApiUrl("/api/item-warehouse-transfer/items"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    signal,
    body: JSON.stringify(body),
  });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(data.message) || "Failed to load items");
  const raw = (data.rows ?? data.Rows ?? []) as Array<Record<string, unknown>>;
  return {
    rows: raw.map((r) => ({
      itemCode: str(r.itemCode ?? r.ItemCode),
      itemName: str(r.itemName ?? r.ItemName),
      groupName: str(r.groupName ?? r.GroupName),
      stockInHand: num(r.stockInHand ?? r.StockInHand),
      transferBlocked: Boolean(r.transferBlocked ?? r.TransferBlocked),
    })),
    hasMore: Boolean(data.hasMore ?? data.HasMore),
  };
}

export async function executeItemWarehouseTransfer(body: {
  companyName: string;
  fromGodown: string;
  toGodown: string;
  transferDate: string;
  lines: { itemCode: string; qty: number; remarks?: string }[];
  confirmWrite: boolean;
  despatchPartyName?: string;
  despatchInvNo?: string;
  despatchPurpose?: string;
  despatchRemarks?: string;
  internalReq?: string;
}): Promise<{ message: string; packingListNo?: string | null; groupId?: number }> {
  const response = await fetch(getApiUrl("/api/item-warehouse-transfer/execute"), {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  });
  const data = (await response.json()) as Record<string, unknown>;
  if (!response.ok) throw new Error(str(data.message ?? data.Message) || "Transfer failed");
  return {
    message: str(data.message ?? data.Message),
    packingListNo: (data.packingListNo ?? data.PackingListNo) as string | null | undefined,
    groupId: num(data.groupId ?? data.GroupId) || undefined,
  };
}