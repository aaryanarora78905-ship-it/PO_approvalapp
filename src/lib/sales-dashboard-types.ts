export type SalesReportView = "Summary" | "Detail" | "Date Summary";
export type SalesReportCategory = "Sales" | "Purchase";
export type SalesTrendPeriod = "Last 6 Months" | "Last 12 Months";
/** Top-level section within Sales Dashboard (not a separate route). */
export type SalesDashboardSection = "Sales" | "FIBC Production";

/** In-page tab within the Sales section (Dashboard / Export analysis / Month on Month / Top suppliers / Intercompany sales). */
export type SalesDashboardSalesPage =
  | "overview"
  | "export-analysis"
  | "month-on-month"
  | "top-suppliers"
  | "intercompany-sales";

export interface SalesDashboardFilters {
  company: string;
  companyValues: string[];
  dateFrom: string;
  dateTo: string;
  view: SalesReportView;
  category: SalesReportCategory;
  trendPeriod: SalesTrendPeriod;
  /** When true, KPIs/charts/tables include InterGroup = Intergroup. */
  includeIntercompany: boolean;
  /** Sales KPIs vs FIBC production MoM (same page). */
  section: SalesDashboardSection;
}

export interface SalesCompanyOption {
  value: string;
  label: string;
  kind: "all" | "group" | "company";
}

export interface RankedPartyItem {
  rank: number;
  /** Selling group / legal company (export customers). */
  companyName?: string | null;
  name: string;
  country?: string | null;
  /** Ledger contact person or phone (suppliers). */
  contact?: string | null;
  /** Ledger email (suppliers). */
  email?: string | null;
  amount: number;
}

export interface SalesDashboardSummary {
  totalSales: number;
  totalQuantity: number;
  averageRate: number;
  gstAmount: number;
  totalPurchase: number;
  grossProfit: number;
  totalSalesChangePercent: number;
  totalQuantityChangePercent: number;
  averageRateChangePercent: number;
  gstAmountChangePercent: number;
  totalPurchaseChangePercent: number;
  grossProfitChangePercent: number;
}

export interface SalesTrendItem {
  period: string;
  amount: number;
}

export interface SalesByGroupItem {
  groupName: string;
  amount: number;
  percentage: number;
}

export interface SalesByCompanyItem {
  companyName: string;
  amount: number;
}

/** Per-company split of KPI totals (same filtered rows; sums to Total Sales / Purchase). */
export interface SalesCompanySplitItem {
  companyName: string;
  /** FactoryInfo.GroupName (falls back to the company name). */
  groupName: string;
  amount: number;
  /** Sales only: amount − exportAmount (same rule as the dashboard Domestic/Export split). */
  domesticAmount?: number;
  /** Sales only: export-customer sales of this company, clamped to amount. */
  exportAmount?: number;
  quantity: number;
  percentage: number;
}

export interface TopProduct {
  rank: number;
  productName: string;
  quantity: number;
  salesAmount: number;
}

/** Sales amounts aggregated by destination/billing country (ERP-backed when available). */
export interface SalesByCountryItem {
  rank: number;
  countryName: string;
  salesAmount: number;
}

/** Response for GET /api/SalesDashboard/by-country including FY period label. */
export interface SalesByCountryResponse {
  byCountry: SalesByCountryItem[];
  invYears: string[];
  /** e.g. "FY 25-26" or "FY 24-25, FY 25-26" */
  periodLabel: string;
}

/** @deprecated Prefer SalesByCountryItem — kept temporarily for older API shapes. */
export interface TopCustomer {
  rank: number;
  customerName: string;
  salesAmount: number;
}

export interface SalesBySubGroupItem {
  subGroupName: string;
  quantity: number;
  salesAmount: number;
}

export interface SalesMonthlyMomMonthItem {
  period: string;
  year: number;
  month: number;
  amount: number;
  quantity: number;
  averageRate: number;
  amountChangePercent: number;
  quantityChangePercent: number;
}

export interface SalesMonthlyMomData {
  months: SalesMonthlyMomMonthItem[];
  totalAmount: number;
  totalQuantity: number;
  averageRate: number;
  category: string;
  dateFrom: string;
  dateTo: string;
  includeIntercompany: boolean;
  source: string;
}

export interface SalesInventoryCompanyItem {
  companyName: string;
  quantity: number;
  valueLacs: number;
  valueAmount: number;
  itemCount: number;
  /** RM qty (reuses amount field name from API). */
  rawMaterialAmount: number;
  packingAmount: number;
  /** SF qty. */
  wipAmount: number;
  /** FG qty. */
  finishedGoodsAmount: number;
  tradedAmount: number;
  storesAmount: number;
  last30DaysConsumption: number;
  noOfDays: number;
}

export interface SalesInventoryItemRow {
  companyName: string;
  itemCode: string;
  itemName: string;
  unit: string;
  wareHouseName: string;
  deptt: string;
  category: string;
  quantity: number;
  rate: number;
  valueAmount: number;
  last30DaysConsumption: number;
  noOfDays: number;
}

export interface SalesInventoryValuationData {
  companies: SalesInventoryCompanyItem[];
  items: SalesInventoryItemRow[];
  companyCount: number;
  itemCount: number;
  totalQuantity: number;
  totalValueLacs: number;
  totalValueAmount: number;
  asOfDate: string;
  stockMonth: string;
  source: string;
}

export interface FibcProductionMonthItem {
  period: string;
  year: number;
  month: number;
  pcs: number;
  wt: number;
  pcsChangePercent: number;
  wtChangePercent: number;
}

export interface FibcProductionByBagTypeItem {
  typeOfBag: string;
  pcs: number;
  wt: number;
}

export interface FibcProductionMomData {
  months: FibcProductionMonthItem[];
  byBagType: FibcProductionByBagTypeItem[];
  totalPcs: number;
  totalWt: number;
}

export interface DetailedSalesAnalysisItem {
  id: string;
  groupName: string;
  subGroupName: string;
  productName: string;
  interGroup: string;
  salesPurchase: string;
  quantity: number;
  amount: number;
  perKgRate: number;
  gstAmount: number;
  netAmount: number;
}

/** Intercompany sales line (Sales Dashboard Intercompany sales tab — not the Intercompany balances page). */
export interface IntercompanySalesProductItem {
  rank: number;
  /** Selling company (legacy alias of fromCompany). */
  companyName: string;
  fromCompany: string;
  toCompany: string;
  /** ERP FactoryInfo.GroupName of the selling company. */
  fromGroup: string;
  /** ERP FactoryInfo.GroupName of the buyer ledger; "Unmapped" when the API could not resolve it. */
  toGroup: string;
  saleType: "Domestic" | "Export" | string;
  /** Item master Deptt: RM / SF / FG (SM is treated as SF). */
  deptt: string;
  productName: string;
  quantity: number;
  amount: number;
}

export interface IntercompanySalesProductsData {
  items: IntercompanySalesProductItem[];
  totalQuantity: number;
  totalAmount: number;
  source: string;
  note?: string;
}

export interface SalesDashboardData {
  companies: string[];
  filters: SalesDashboardFilters;
  summary: SalesDashboardSummary;
  trend: SalesTrendItem[];
  byGroup: SalesByGroupItem[];
  byCompany: SalesByCompanyItem[];
  topProducts: TopProduct[];
  byCountry: SalesByCountryItem[];
  /** @deprecated Prefer byCountry */
  topCustomers: TopCustomer[];
  bySubGroup: SalesBySubGroupItem[];
  detailedAnalysis: DetailedSalesAnalysisItem[];
  unavailableFields: string[];
}

export function viewToRptType(view: SalesReportView): number {
  if (view === "Detail") return 1;
  if (view === "Date Summary") return 2;
  return 0;
}
