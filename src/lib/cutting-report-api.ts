import {
  listCuttingRegister,
  listCuttingRolls,
  saveCutting,
  type CuttingRegisterRow,
  type CuttingRollOption,
  type CuttingSaveLine,
} from "@/lib/plant-production-api";

export type CuttingReportEntry = CuttingRegisterRow & { id: string };
export type { CuttingRollOption, CuttingSaveLine };

export function listCuttingReportEntries(params: {
  username?: string;
  from?: string;
  to?: string;
  company?: string;
  viewAll?: boolean;
}) {
  if (!params.from || !params.to) return Promise.resolve({ canViewAll: Boolean(params.viewAll), entries: [] as CuttingReportEntry[] });
  return listCuttingRegister({
    from: params.from,
    to: params.to,
    company: params.company,
    username: params.username,
    viewAll: params.viewAll,
  }).then((rows) => ({
    canViewAll: Boolean(params.viewAll),
    entries: rows.map((e) => ({
      ...e,
      id: `${e.companyName}-${e.entryDate}-${e.shift}-${e.poNo}`,
    })),
  }));
}

export function loadCuttingRolls(params: {
  company: string;
  warehouse?: string;
  rollType?: string;
  username?: string | null;
}) {
  return listCuttingRolls(params);
}

export type CuttingReportSaveBody = {
  companyName: string;
  entryDate: string;
  shift: string;
  partyName: string;
  woNo: string;
  orderQty: string;
  bagSize: string;
  printType: string;
  preparedBy?: string;
  checkedBy?: string;
  submittedBy?: string;
  warehouse?: string;
  rollType?: string;
  useFor?: string;
  lines: CuttingSaveLine[];
};

export function saveCuttingReport(body: CuttingReportSaveBody) {
  return saveCutting({
    company: body.companyName,
    userName: body.submittedBy ?? "",
    entryDate: body.entryDate,
    shift: body.shift,
    buyerName: body.partyName,
    poNo: body.woNo,
    marketingOrdNo: body.woNo,
    headerOrderQty: Number(String(body.orderQty).replace(/,/g, "")) || 0,
    warehouse: body.warehouse,
    rollType: body.rollType,
    useFor: body.useFor,
    lines: body.lines,
  }).then((result) => ({
    reportId: result.transIds[0] ?? 0,
    saved: result.saved,
    stockPosted: result.stockPosted ?? 0,
    message: `Saved ${result.saved} line(s) to CuttingEntry${
      result.stockPosted ? ` (${result.stockPosted} with stock journal)` : ""
    }.`,
  }));
}
