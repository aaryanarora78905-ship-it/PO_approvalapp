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
