export type IntercompanyMode = "sales" | "purchase";

/**
 * Rows share one shape for both modes: `from*` is always the booking company
 * (seller for sales, buyer for purchases) and `to*` is the counterparty ledger.
 */
export interface IntercompanyLabels {
  title: string;
  noun: string;
  foreignType: "Export" | "Import";
  /** Arrow between the booking company and the counterparty. */
  direction: "out" | "in";
  connector: string;
  fromCompany: string;
  toCompany: string;
  fromGroup: string;
  toGroup: string;
  fromShort: string;
  toShort: string;
  allFromCompanies: string;
  allToCompanies: string;
  allFromGroups: string;
  allToGroups: string;
  flowGroupColumn: string;
  flowCompanyColumn: string;
  fromGroupRollup: string;
  toGroupRollup: string;
  fromCompanyRollup: string;
  toCompanyRollup: string;
  matrixCorner: string;
  matrixRowTotal: string;
  matrixColumnTotal: string;
  matrixSubtitle: string;
  counterpartyLedger: string;
  scopeNote: string;
  emptyText: string;
}

export const INTERCOMPANY_LABELS: Record<IntercompanyMode, IntercompanyLabels> = {
  sales: {
    title: "Intercompany sales",
    noun: "intercompany sales",
    foreignType: "Export",
    direction: "out",
    connector: "sold to",
    fromCompany: "From company",
    toCompany: "To company",
    fromGroup: "From group",
    toGroup: "To group",
    fromShort: "From",
    toShort: "To",
    allFromCompanies: "All from companies",
    allToCompanies: "All to companies",
    allFromGroups: "All selling groups",
    allToGroups: "All buying groups",
    flowGroupColumn: "From group → To group",
    flowCompanyColumn: "From → To",
    fromGroupRollup: "By selling group (From)",
    toGroupRollup: "By buying group (To)",
    fromCompanyRollup: "By selling company (From)",
    toCompanyRollup: "By buying company (To)",
    matrixCorner: "Seller ↓ / Buyer →",
    matrixRowTotal: "Total sold",
    matrixColumnTotal: "Total bought",
    matrixSubtitle: "Selling groups (rows) to buying groups (columns)",
    counterpartyLedger: "buyer ledger",
    scopeNote:
      "Group-company buyers only. Same-company inter-unit transfers are excluded. Lines use Item master department RM / SF / FG",
    emptyText: "No RM / SF / FG intercompany sales in this period for the selected companies.",
  },
  purchase: {
    title: "Intercompany purchases",
    noun: "intercompany purchases",
    foreignType: "Import",
    direction: "in",
    connector: "bought from",
    fromCompany: "Buying company",
    toCompany: "Supplier company",
    fromGroup: "Buying group",
    toGroup: "Supplier group",
    fromShort: "Buyer",
    toShort: "Supplier",
    allFromCompanies: "All buying companies",
    allToCompanies: "All supplier companies",
    allFromGroups: "All buying groups",
    allToGroups: "All supplier groups",
    flowGroupColumn: "Buying group ← Supplier group",
    flowCompanyColumn: "Buyer ← Supplier",
    fromGroupRollup: "By buying group",
    toGroupRollup: "By supplier group (bought from)",
    fromCompanyRollup: "By buying company",
    toCompanyRollup: "By supplier company (bought from)",
    matrixCorner: "Buyer ↓ / Supplier →",
    matrixRowTotal: "Total bought",
    matrixColumnTotal: "Total supplied",
    matrixSubtitle: "Buying groups (rows) from supplier groups (columns)",
    counterpartyLedger: "supplier ledger",
    scopeNote:
      "Group-company suppliers only. Same-company inter-unit transfers and branch transfers are excluded. Lines use Item master department RM / SF / FG",
    emptyText: "No RM / SF / FG intercompany purchases in this period for the selected companies.",
  },
};

export function isForeignType(type: string) {
  const t = (type || "").toLowerCase();
  return t === "export" || t === "import";
}
