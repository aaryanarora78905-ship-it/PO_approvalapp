import { Link, Outlet, useNavigate, useRouter, useRouterState } from "@tanstack/react-router";
import {
  LayoutDashboard,
  ClipboardList,
  User,
  Moon,
  Sun,
  LogOut,
  FileText,
  CreditCard,
  BookOpen,
  BarChart3,
  FileWarning,
  Layers,
  ClipboardCheck,
  Factory,
  Building2,
  Landmark,
  FileBarChart,
  BookMarked,
  PanelLeftClose,
  PanelLeftOpen,
  Hammer,
  Menu,
  Search,
  Globe2,
  Users,
  QrCode,
  Package,
  Boxes,
  Warehouse,
  ReceiptText,
  FileSpreadsheet,
  Calculator,
  BadgePercent,
  Truck,
  Upload,
  TrendingUp,
  ScrollText,
  ShoppingBag,
} from "lucide-react";
import { useAuth } from "@/lib/auth-context";
import { useEffect, useLayoutEffect, useState, type ComponentType } from "react";
import { cn } from "@/lib/utils";
import { formatBadgeCount, useApprovalInbox, type InboxKind } from "@/hooks/useApprovalInbox";
import { Sheet, SheetContent, SheetHeader, SheetTitle } from "@/components/ui/sheet";
import { GlobalCommandPalette, SearchTrigger } from "@/components/GlobalCommandPalette";
import { AssistantShellSkeleton } from "@/components/chat/AssistantShellSkeleton";
import { TestWalkDock } from "@/components/test-walk/TestWalkDock";
import {
  allowedPathsFor,
  BILL_PAYMENT_ENTRY_ENABLED,
  canAccessApprovalInsights,
  canAccessIndiaMartSourcing,
  canAccessExhibitionLeads,
  canAccessOrderBookSummary,
  canOperateGate,
  canViewGateRegister,
  hrHomePath,
  isBagQuoteOnlyUser,
  isExhibitionOnlyUser,
  isHrPortalOnlyUser,
} from "@/lib/feature-flags";
import { usePlantAccess } from "@/lib/plant-access-api";

type AppPath =
  | "/dashboard"
  | "/pending"
  | "/workorders"
  | "/payments"
  | "/advance-payments"
  | "/indents"
  | "/indiamart-sourcing"
  | "/approval-insights"
  | "/sales-dashboard"
  | "/bank-requirements"
  | "/order-book-summary"
  | "/cma"
  | "/intercompany"
  | "/ledgers"
  | "/gst"
  | "/tds"
  | "/import-jv"
  | "/item-stock"
  | "/stock/analysis"
  | "/stock/mrn"
  | "/stock/mrn/pi-without-indent"
  | "/stock/warehouse-transfer"
  | "/stock/warehouse-item-transfer"
  | "/stock/lamination"
  | "/stock/needle"
  | "/stock/fibc-bailing"
  | "/stock/small-bag-bailing"
  | "/rm-reports"
  | "/company-inventory"
  | "/pending-payment"
  | "/domestic-invoice"
  | "/sales-invoices"
  | "/invoice/"
  | "/invoice/export"
  | "/invoice/export-order"
  | "/invoice/packing-list"
  | "/invoice/challan"
  | "/invoice/subsidiary"
  | "/invoice/fibc"
  | "/invoice/small-bag"
  | "/export-bill-overdue"
  | "/daily-production"
  | "/plant-consumption"
  | "/plant-reports"
  | "/loom-allocation"
  | "/gate"
  | "/gate-register"
  | "/daily-reports"
  | "/custom-report"
  | "/hr-reports"
  | "/exhibition-leads"
  | "/bom"
  | "/woven-quote"
  | "/fibc-buyers"
  | "/profile"
  | "/assistant";

type NavItem = {
  to: AppPath;
  icon: ComponentType<{ className?: string }>;
  label: string;
  shortLabel?: string;
  match: (p: string) => boolean;
  exact?: boolean;
  badge?: InboxKind;
};

export function AppShell() {
  const { user, logout } = useAuth();
  const navigate = useNavigate();
  const router = useRouter();
  const routerState = useRouterState();
  const path = routerState.location.pathname;
  const plantAccess = usePlantAccess();
  // Menu mirrors ERP: LoginRights + plantmaster allocation (fail closed while loading).
  const canPlantReports =
    (plantAccess.data?.canAccessPlantReports ?? false) ||
    (plantAccess.data?.canViewAllUnits ?? false) ||
    (plantAccess.data?.canAccessLoomEntry ?? false) ||
    (plantAccess.data?.canAccessTapePlant ?? false) ||
    (plantAccess.data?.canAccessLoomAllocation ?? false);
  const hrOnly = isHrPortalOnlyUser(user?.username);
  const exhibitionOnly = isExhibitionOnlyUser(user?.username);
  const quoteOnly = isBagQuoteOnlyUser(user?.username);
  // Single-section logins skip approvals inbox, search and prefetches.
  const restricted = hrOnly || exhibitionOnly || quoteOnly;
  const fullScreenReport =
    path.includes("export-bill-overdue") || path.includes("order-book-summary");
  const wideContent = path.startsWith("/bank-statement-import") || path.startsWith("/import-jv");
  const isCopilot = path.startsWith("/assistant");
  const assistantLoading = useRouterState({
    select: (s) =>
      s.location.pathname.startsWith("/assistant") && s.status !== "idle",
  });
  const [dark, setDark] = useState(false);
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false);
  const [menuOpen, setMenuOpen] = useState(false);
  // HR-only logins skip the 5 approval inbox calls — biggest win for load time
  const inbox = useApprovalInbox(restricted ? undefined : user?.username);

  useEffect(() => {
    if (restricted) return;
    void router.preloadRoute({ to: "/assistant" });
  }, [router, restricted]);

  useEffect(() => {
    if (!user?.username) return;
    const allowedPaths = allowedPathsFor(user.username);
    const blocked =
      (allowedPaths && !allowedPaths.some((p) => path.startsWith(p))) ||
      (path.startsWith("/exhibition-leads") && !canAccessExhibitionLeads(user.username));
    if (blocked) {
      void navigate({ to: hrHomePath(user.username), replace: true });
    }
  }, [path, user?.username, navigate]);
  useEffect(() => {
    const stored = localStorage.getItem("po-theme");
    const isDark = stored === "dark" || (stored !== "light" && window.matchMedia("(prefers-color-scheme: dark)").matches);
    document.documentElement.classList.toggle("dark", isDark);
    setDark(isDark);
  }, []);

  useEffect(() => {
    const stored = localStorage.getItem("po-sidebar-collapsed");
    if (stored === "true") setSidebarCollapsed(true);
  }, []);

  useEffect(() => {
    localStorage.setItem("po-sidebar-collapsed", sidebarCollapsed ? "true" : "false");
  }, [sidebarCollapsed]);

  useLayoutEffect(() => {
    document.documentElement.classList.toggle("assistant-copilot", isCopilot);
    return () => document.documentElement.classList.remove("assistant-copilot");
  }, [isCopilot]);

  const showMobileBottomNav = !isCopilot && !fullScreenReport && !restricted;

  useLayoutEffect(() => {
    document.documentElement.classList.toggle("has-mobile-nav", showMobileBottomNav);
    return () => document.documentElement.classList.remove("has-mobile-nav");
  }, [showMobileBottomNav]);

  useEffect(() => {
    if (isCopilot) return;

    const scrollToTop = () => {
      window.scrollTo({ top: 0, behavior: "instant" });
      document.documentElement.scrollTop = 0;
      document.body.scrollTop = 0;

      const mainContent = document.getElementById("main-content");
      if (mainContent) {
        mainContent.scrollTop = 0;
      }
    };

    scrollToTop();
    setMenuOpen(false);
    const timer = setTimeout(scrollToTop, 100);
    return () => clearTimeout(timer);
  }, [path, isCopilot]);

  function toggleTheme() {
    const next = !dark;
    setDark(next);
    document.documentElement.classList.toggle("dark", next);
    localStorage.setItem("po-theme", next ? "dark" : "light");
  }

  function toggleSidebar() {
    setSidebarCollapsed((prev) => !prev);
  }

  const exhibitionNavItem: NavItem = {
    to: "/exhibition-leads",
    icon: QrCode,
    label: "Exhibition Leads",
    match: (p) => p.startsWith("/exhibition-leads"),
  };

  const bagQuoteNavItem: NavItem = {
    to: "/woven-quote",
    icon: Calculator,
    label: "Bag quotation",
    match: (p) => p.startsWith("/woven-quote"),
  };

  const approvalNav: NavItem[] = [
    {
      to: "/pending",
      icon: ClipboardList,
      label: "Purchase Orders",
      shortLabel: "POs",
      match: (p) => p.startsWith("/pending") || p.startsWith("/po/"),
      badge: "po",
    },
    {
      to: "/workorders",
      icon: Hammer,
      label: "Work Orders",
      shortLabel: "WOs",
      match: (p) => p.startsWith("/workorder"),
      badge: "workorder",
    },
    {
      to: "/payments",
      icon: CreditCard,
      label: "Payment Approval",
      shortLabel: "Pay",
      match: (p) => p.startsWith("/payment"),
      badge: "payment",
    },
    ...(BILL_PAYMENT_ENTRY_ENABLED
      ? [
          {
            to: "/advance-payments" as const,
            icon: CreditCard,
            label: "Bill Payment Entry",
            shortLabel: "Bill Pay",
            match: (p: string) => p.startsWith("/advance-payment") || p.startsWith("/advance-payments"),
            badge: "advancePayment" as const,
          },
        ]
      : []),
    {
      to: "/indents",
      icon: FileText,
      label: "Indent Approval",
      shortLabel: "Indent",
      match: (p) => p.startsWith("/indent") && !p.startsWith("/indiamart"),
      badge: "indent",
    },
    ...(canAccessIndiaMartSourcing(user?.username)
      ? [
          {
            to: "/indiamart-sourcing" as const,
            icon: ShoppingBag,
            label: "IndiaMART Sourcing",
            shortLabel: "IM",
            match: (p: string) => p.startsWith("/indiamart-sourcing"),
          },
        ]
      : []),
    ...(canAccessApprovalInsights(user?.username)
      ? [
          {
            to: "/approval-insights" as const,
            icon: TrendingUp,
            label: "Approval Insights",
            match: (p: string) => p.startsWith("/approval-insights"),
          },
        ]
      : []),
  ];

  const reportNav: NavItem[] = [
    {
      to: "/sales-dashboard",
      icon: BarChart3,
      label: "Sales Dashboard",
      match: (p) => p.startsWith("/sales-dashboard"),
    },
    {
      to: "/fibc-buyers",
      icon: Globe2,
      label: "FIBC Buyers",
      match: (p) => p.startsWith("/fibc-buyers"),
    },
    {
      to: "/bank-requirements",
      icon: Landmark,
      label: "Banking",
      match: (p) =>
        p.startsWith("/bank-requirements") ||
        p.startsWith("/bank-sales-profile") ||
        p.startsWith("/bank-statement-import"),
    },
    ...(canAccessOrderBookSummary(user?.username)
      ? [
          {
            to: "/order-book-summary" as const,
            icon: BookMarked,
            label: "Order Book Summary",
            match: (p: string) => p.startsWith("/order-book-summary"),
          },
        ]
      : []),
    {
      to: "/cma",
      icon: FileBarChart,
      label: "CMA",
      match: (p) => p.startsWith("/cma"),
    },
    {
      to: "/intercompany",
      icon: Building2,
      label: "Intercompany",
      match: (p) => p.startsWith("/intercompany"),
    },
    {
      to: "/gst",
      icon: ReceiptText,
      label: "GST Compliance",
      match: (p) => p === "/gst" || p.startsWith("/gst/"),
    },
    {
      to: "/tds",
      icon: BadgePercent,
      label: "TDS",
      match: (p) => p === "/tds" || p.startsWith("/tds/"),
    },
    {
      to: "/import-jv",
      icon: Upload,
      label: "Import JV",
      match: (p) => p.startsWith("/import-jv"),
    },
    {
      to: "/item-stock",
      icon: Package,
      label: "Item Stock",
      match: (p) => p.startsWith("/item-stock"),
    },
    {
      to: "/rm-reports",
      icon: Boxes,
      label: "RM Reports",
      match: (p) => p.startsWith("/rm-reports"),
    },
    {
      to: "/company-inventory",
      icon: Warehouse,
      label: "Company Inventory",
      match: (p) => p.startsWith("/company-inventory"),
    },
    {
      to: "/pending-payment",
      icon: CreditCard,
      label: "Next Week Pending Payment",
      match: (p) => p.startsWith("/pending-payment"),
    },
    {
      to: "/ledgers",
      icon: BookOpen,
      label: "Ledgers",
      match: (p) =>
        p.startsWith("/ledgers") ||
        p.startsWith("/ledger-summary") ||
        p.startsWith("/reconciliation") ||
        p.startsWith("/gst-bill-reco") ||
        p.startsWith("/pnl"),
    },
    {
      to: "/export-bill-overdue",
      icon: FileWarning,
      label: "Bill Overdue / Aging",
      match: (p) => p.startsWith("/export-bill-overdue"),
    },
    {
      to: "/daily-production",
      icon: Factory,
      label: "Daily Production",
      match: (p) => p.startsWith("/daily-production"),
    },
    ...(canPlantReports
      ? [
          {
            to: "/plant-reports" as const,
            icon: ScrollText,
            label: "Plant Report Entry",
            shortLabel: "Reports",
            match: (p: string) =>
              p.startsWith("/plant-reports") ||
              p.startsWith("/loom-report") ||
              p.startsWith("/loom-allocation") ||
              p.startsWith("/cutting-report"),
          },
        ]
      : []),
    ...(canOperateGate(user?.username)
      ? [
          {
            to: "/gate" as const,
            icon: Truck,
            label: "Factory Gate",
            match: (p: string) => p === "/gate",
          },
        ]
      : []),
    ...(canViewGateRegister(user?.username)
      ? [
          {
            to: "/gate-register" as const,
            icon: Truck,
            label: "Gate Register",
            match: (p: string) => p.startsWith("/gate-register"),
          },
        ]
      : []),
    {
      to: "/daily-reports",
      icon: ClipboardList,
      label: "Daily Reports",
      match: (p) => p.startsWith("/daily-reports"),
    },
    {
      to: "/custom-report",
      icon: FileBarChart,
      label: "All Type of Report",
      match: (p) => p.startsWith("/custom-report"),
    },
    {
      to: "/hr-reports",
      icon: Users,
      label: "HR Reports",
      match: (p) => p.startsWith("/hr-reports"),
    },
    ...(canAccessExhibitionLeads(user?.username) ? [exhibitionNavItem] : []),
    { to: "/bom", icon: Layers, label: "BOM Report", match: (p) => p.startsWith("/bom") },
    bagQuoteNavItem,
  ];

  const invoiceNav: NavItem[] = [
    {
      to: "/invoice/",
      icon: FileSpreadsheet,
      label: "Invoice home",
      exact: true,
      match: (p) => p === "/invoice" || p === "/invoice/",
    },
    {
      to: "/sales-invoices",
      icon: ReceiptText,
      label: "Export / Domestic Invoices",
      shortLabel: "Sales invoices",
      match: (p) => p.startsWith("/sales-invoices"),
    },
    {
      to: "/domestic-invoice",
      icon: FileSpreadsheet,
      label: "Domestic invoice",
      match: (p) => p.startsWith("/domestic-invoice"),
    },
    {
      to: "/invoice/export",
      icon: FileText,
      label: "Export invoice",
      match: (p) => p.startsWith("/invoice/export") && !p.startsWith("/invoice/export-order"),
    },
    {
      to: "/invoice/export-order",
      icon: FileText,
      label: "Export against order",
      match: (p) => p.startsWith("/invoice/export-order"),
    },
    {
      to: "/invoice/packing-list",
      icon: ClipboardList,
      label: "Packing list",
      match: (p) => p.startsWith("/invoice/packing-list"),
    },
    {
      to: "/invoice/challan",
      icon: ScrollText,
      label: "Challan 5A",
      match: (p) => p.startsWith("/invoice/challan"),
    },
    {
      to: "/invoice/subsidiary",
      icon: ScrollText,
      label: "Subsidiary challan",
      match: (p) => p.startsWith("/invoice/subsidiary"),
    },
    {
      to: "/invoice/fibc",
      icon: Package,
      label: "FIBC despatch",
      match: (p) => p.startsWith("/invoice/fibc"),
    },
    {
      to: "/invoice/small-bag",
      icon: Package,
      label: "Small bag despatch",
      match: (p) => p.startsWith("/invoice/small-bag"),
    },
  ];

  const stockNav: NavItem[] = [
    {
      to: "/stock/analysis",
      icon: ClipboardCheck,
      label: "Stock analysis",
      match: (p) => p.startsWith("/stock/analysis"),
    },
    {
      to: "/stock/mrn",
      icon: Package,
      label: "MRN",
      match: (p) => p.startsWith("/stock/mrn"),
    },
    {
      to: "/stock/warehouse-transfer",
      icon: Truck,
      label: "Roll Transfer",
      match: (p) => p.startsWith("/stock/warehouse-transfer") && !p.startsWith("/stock/warehouse-item-transfer"),
    },
    {
      to: "/stock/warehouse-item-transfer",
      icon: Truck,
      label: "Raw material transfer",
      match: (p) => p.startsWith("/stock/warehouse-item-transfer"),
    },
    {
      to: "/stock/lamination",
      icon: Layers,
      label: "Lamination",
      match: (p) => p.startsWith("/stock/lamination"),
    },
    {
      to: "/stock/needle",
      icon: Layers,
      label: "Needle loom",
      match: (p) => p.startsWith("/stock/needle"),
    },
    {
      to: "/stock/fibc-bailing",
      icon: Package,
      label: "FIBC bailing",
      match: (p) => p.startsWith("/stock/fibc-bailing"),
    },
    {
      to: "/stock/small-bag-bailing",
      icon: Package,
      label: "Small bag bailing",
      match: (p) => p.startsWith("/stock/small-bag-bailing"),
    },
  ];

  const accountNav: NavItem[] = [
    { to: "/profile", icon: User, label: "Profile", match: (p) => p.startsWith("/profile") },
  ];

  const desktopGroups: { title: string; items: NavItem[] }[] = quoteOnly
    ? [
        { title: "Quotation", items: [bagQuoteNavItem] },
        { title: "Account", items: accountNav },
      ]
    : exhibitionOnly
    ? [
        { title: "Exhibition", items: [exhibitionNavItem] },
        { title: "Account", items: accountNav },
      ]
    : hrOnly
    ? [
        {
          title: "HR",
          items: [
            {
              to: "/hr-reports",
              icon: Users,
              label: "HR Reports",
              match: (p) => p.startsWith("/hr-reports"),
            },
          ],
        },
        { title: "Account", items: accountNav },
      ]
    : [
        {
          title: "Home",
          items: [
            {
              to: "/dashboard",
              icon: LayoutDashboard,
              label: "Dashboard",
              match: (p) => p.startsWith("/dashboard"),
            },
          ],
        },
        { title: "Approvals", items: approvalNav },
        { title: "Reports", items: reportNav },
        { title: "Stock", items: stockNav },
        { title: "Invoice", items: invoiceNav },
        { title: "Account", items: accountNav },
      ];

  function badgeFor(kind?: InboxKind) {
    if (!kind) return null;
    return formatBadgeCount(inbox.counts[kind]);
  }

  const flatNavItems = desktopGroups.flatMap((group) => group.items);
  const currentNav = flatNavItems.find((item) => item.match(path));
  const mobilePageTitle = currentNav?.shortLabel ?? currentNav?.label ?? (quoteOnly ? "Bag quotation" : "Portal");

  const mobileBottomItems: NavItem[] = (() => {
    if (restricted) return [];
    const dash: NavItem = {
      to: "/dashboard",
      icon: LayoutDashboard,
      label: "Dashboard",
      shortLabel: "Home",
      match: (p) => p.startsWith("/dashboard"),
    };
    const po = approvalNav.find((item) => item.to === "/pending");
    const pay = approvalNav.find((item) => item.to === "/payments");
    const plant = reportNav.find((item) => item.to === "/plant-reports");
    return [dash, po, pay, plant].filter(Boolean) as NavItem[];
  })();

  function NavLink({
    item,
    collapsed,
  }: {
    item: NavItem;
    collapsed?: boolean;
  }) {
    const active = item.match(path);
    const badge = badgeFor(item.badge);
    return (
      <Link
        to={item.to}
        activeOptions={item.exact ? { exact: true } : undefined}
        title={collapsed ? item.label : undefined}
        onClick={() => setMenuOpen(false)}
        className={cn(
          "flex min-h-11 items-center rounded-xl py-2.5 text-sm font-medium transition-all duration-300 md:min-h-0",
          collapsed ? "justify-center px-2" : "gap-3 px-3",
          active
            ? "nav-3d-active"
            : "text-muted-foreground hover:-translate-y-px hover:bg-secondary/90 hover:text-foreground hover:shadow-md",
        )}
      >
        <span className="relative shrink-0">
          <item.icon className="h-5 w-5 md:h-4 md:w-4" />
          {collapsed && badge && (
            <span className="absolute -right-2 -top-2 flex h-4 min-w-4 items-center justify-center rounded-full bg-warning px-0.5 text-[9px] font-bold text-warning-foreground">
              {badge}
            </span>
          )}
        </span>
        <span
          className={cn(
            "truncate whitespace-nowrap transition-all duration-300 ease-in-out",
            collapsed ? "max-w-0 opacity-0" : "max-w-[12rem] opacity-100",
          )}
        >
          {item.label}
        </span>
        {!collapsed && badge && (
          <span
            className={cn(
              "ml-auto rounded-full px-1.5 py-0.5 text-[10px] font-semibold tabular-nums",
              active ? "bg-white/20 text-primary-foreground" : "bg-warning text-warning-foreground",
            )}
          >
            {badge}
          </span>
        )}
      </Link>
    );
  }

  if (isCopilot) {
    return (
      <div className="h-dvh overflow-hidden bg-background">
        <main className="h-full w-full overflow-hidden" id="main-content">
          {assistantLoading ? <AssistantShellSkeleton /> : <Outlet />}
        </main>
        <TestWalkDock />
      </div>
    );
  }

  return (
    <div
      className={cn(
        "min-h-screen overflow-x-hidden bg-background",
        fullScreenReport && "flex h-dvh max-h-dvh flex-col overflow-hidden",
      )}
    >
      <header className="app-glass sticky top-0 z-30 border-b pt-[env(safe-area-inset-top,0px)] md:hidden">
        <div className="mx-auto flex max-w-7xl items-center justify-between gap-2 px-3 py-2.5">
          <div className="flex min-w-0 flex-1 items-center gap-2">
            <button
              type="button"
              onClick={() => setMenuOpen(true)}
              className="relative flex h-11 w-11 shrink-0 items-center justify-center rounded-xl text-muted-foreground hover:bg-secondary hover:text-foreground"
              aria-label="Open menu"
            >
              <Menu className="h-5 w-5" />
              {inbox.counts.total > 0 && (
                <span className="absolute right-1 top-1 flex h-4 min-w-4 items-center justify-center rounded-full bg-warning px-0.5 text-[9px] font-bold text-warning-foreground">
                  {formatBadgeCount(inbox.counts.total)}
                </span>
              )}
            </button>
            <div className="min-w-0 leading-tight">
              <div className="truncate text-[11px] font-semibold uppercase tracking-[0.14em] text-primary">HCP</div>
              <div className="truncate text-sm font-semibold tracking-tight">{mobilePageTitle}</div>
            </div>
          </div>

          <div className="flex shrink-0 items-center gap-0.5">
            {!restricted ? (
              <button
                type="button"
                onClick={() => window.dispatchEvent(new Event("po-open-search"))}
                className="flex h-11 w-11 items-center justify-center rounded-xl text-muted-foreground hover:bg-secondary hover:text-foreground"
                aria-label="Search pending"
              >
                <Search className="h-5 w-5" />
              </button>
            ) : null}
            <button
              type="button"
              onClick={toggleTheme}
              className="flex h-11 w-11 items-center justify-center rounded-xl text-muted-foreground hover:bg-secondary hover:text-foreground"
              aria-label="Toggle theme"
            >
              {dark ? <Sun className="h-5 w-5" /> : <Moon className="h-5 w-5" />}
            </button>
          </div>
        </div>
      </header>

      <div
        className={cn(
          "md:flex md:min-h-screen",
          fullScreenReport && "flex min-h-0 flex-1 flex-col overflow-hidden md:flex-row",
        )}
      >
        <aside
          className={cn(
            "app-sidebar-3d fixed inset-y-0 left-0 z-40 hidden flex-col border-r pt-[env(safe-area-inset-top,0px)] pb-[env(safe-area-inset-bottom,0px)] pl-[env(safe-area-inset-left,0px)] transition-[width] duration-300 ease-in-out md:flex",
            sidebarCollapsed ? "w-[4.5rem]" : "w-64",
          )}
        >
          <div
            className={cn(
              "flex items-center border-b border-border py-4 transition-all duration-300",
              sidebarCollapsed ? "justify-center px-2" : "gap-3 px-4",
            )}
          >
            <button
              type="button"
              onClick={toggleSidebar}
              className="group relative flex h-10 w-10 shrink-0 items-center justify-center rounded-lg outline-none ring-primary/40 focus-visible:ring-2"
              aria-label={sidebarCollapsed ? "Expand sidebar" : "Collapse sidebar"}
              title={sidebarCollapsed ? "Expand sidebar" : "Collapse sidebar"}
            >
              <img
                src={dark ? "/hcp_logo_dark.png" : "/hcp_logo.jpeg"}
                alt="HCP"
                className="h-9 w-9 rounded-xl object-cover shadow-md ring-1 ring-black/5 transition-all duration-300 ease-in-out group-hover:scale-90 group-hover:opacity-0"
              />
              <span className="pointer-events-none absolute inset-0 flex items-center justify-center">
                {sidebarCollapsed ? (
                  <PanelLeftOpen className="h-5 w-5 text-primary opacity-0 transition-all duration-300 ease-in-out group-hover:scale-100 group-hover:opacity-100" />
                ) : (
                  <PanelLeftClose className="h-5 w-5 text-primary opacity-0 transition-all duration-300 ease-in-out group-hover:scale-100 group-hover:opacity-100" />
                )}
              </span>
            </button>

            <div
              className={cn(
                "min-w-0 overflow-hidden leading-tight transition-all duration-300 ease-in-out",
                sidebarCollapsed ? "max-w-0 opacity-0" : "max-w-[12rem] opacity-100",
              )}
            >
              <div className="truncate text-sm font-semibold">HCP</div>
              <div className="truncate text-[11px] text-muted-foreground">
                {hrOnly ? "HR Portal" : exhibitionOnly ? "Exhibition Leads" : quoteOnly ? "Bag quotation" : "Approvals Portal"}
              </div>
            </div>
          </div>

          <nav className="flex-1 space-y-4 overflow-x-hidden overflow-y-auto px-2 py-4">
            {!restricted ? (
              <div className={cn(sidebarCollapsed ? "px-0" : "px-1")}>
                <SearchTrigger collapsed={sidebarCollapsed} />
              </div>
            ) : null}
            {desktopGroups.map((group) => (
              <div key={group.title} className="space-y-1">
                <div
                  className={cn(
                    "px-3 text-[10px] font-semibold uppercase tracking-wider text-muted-foreground transition-all",
                    sidebarCollapsed ? "sr-only" : "pb-1",
                  )}
                >
                  {group.title}
                </div>
                {group.items.map((item) => (
                  <NavLink key={item.to} item={item} collapsed={sidebarCollapsed} />
                ))}
              </div>
            ))}
          </nav>

          <div
            className={cn(
              "space-y-3 border-t border-border py-4 transition-all duration-300",
              sidebarCollapsed ? "px-2" : "px-4",
            )}
          >
            <div
              className={cn(
                "min-w-0 overflow-hidden transition-all duration-300 ease-in-out",
                sidebarCollapsed ? "max-h-0 opacity-0" : "max-h-16 opacity-100",
              )}
            >
              <div className="truncate text-sm font-medium">{user?.name}</div>
              <div className="truncate text-xs text-muted-foreground">{user?.role}</div>
            </div>
            <div className={cn("flex gap-2", sidebarCollapsed ? "flex-col items-center" : "items-center")}>
              <button
                onClick={toggleTheme}
                title={dark ? "Light mode" : "Dark mode"}
                className={cn(
                  "flex items-center justify-center rounded-xl border border-border bg-background text-sm text-muted-foreground shadow-sm transition hover:-translate-y-px hover:bg-secondary hover:text-foreground hover:shadow-md",
                  sidebarCollapsed ? "h-10 w-10 p-0" : "flex-1 gap-2 px-3 py-2",
                )}
                aria-label="Toggle theme"
              >
                {dark ? <Sun className="h-4 w-4 shrink-0" /> : <Moon className="h-4 w-4 shrink-0" />}
                <span
                  className={cn(
                    "transition-all duration-300 ease-in-out",
                    sidebarCollapsed ? "sr-only max-w-0 opacity-0" : "opacity-100",
                  )}
                >
                  {dark ? "Light" : "Dark"}
                </span>
              </button>
              <button
                onClick={() => {
                  logout();
                  navigate({ to: "/" });
                }}
                title="Logout"
                className="rounded-xl border border-border p-2 text-muted-foreground shadow-sm transition hover:-translate-y-px hover:bg-destructive/10 hover:text-destructive hover:shadow-md"
                aria-label="Logout"
              >
                <LogOut className="h-4 w-4" />
              </button>
            </div>
          </div>
        </aside>

        <main
            className={cn(
              "app-main-mobile-pad w-full min-w-0 max-w-full overflow-x-hidden px-3 pt-4 transition-[margin-left] duration-300 ease-in-out sm:px-4 md:px-6 md:py-8 lg:px-8",
              sidebarCollapsed ? "md:ml-[4.5rem]" : "md:ml-64",
              wideContent && "overflow-x-auto md:px-4 lg:px-5",
              fullScreenReport &&
              // Mobile: scroll the report body (cards). Desktop: keep overflow locked for sticky table heads.
              "flex min-h-0 flex-1 flex-col overflow-y-auto overscroll-y-contain px-2 py-2 pb-[max(0.5rem,env(safe-area-inset-bottom,0px))] sm:px-3 sm:py-2.5 md:h-auto md:overflow-hidden md:px-3 md:py-3 md:pb-3 lg:px-4",
            )}
          id="main-content"
        >
          <div
            className={cn(
              "mx-auto w-full max-w-7xl",
              // Mobile: let content grow so <main> can scroll. Desktop: fill height for table panes.
              fullScreenReport && "flex max-w-none flex-col md:min-h-0 md:flex-1 md:overflow-hidden",
              wideContent && "max-w-none",
            )}
          >
            <Outlet />
          </div>
        </main>
      </div>

      <Sheet open={menuOpen} onOpenChange={setMenuOpen}>
        <SheetContent
          side="left"
          className="app-sidebar-3d flex w-[min(20rem,92vw)] flex-col gap-0 p-0 pt-[env(safe-area-inset-top,0px)] sm:max-w-none md:hidden"
        >
          <SheetHeader className="border-b border-border px-4 py-4 pr-12 text-left">
            <SheetTitle className="flex items-center gap-3 text-base font-semibold">
              <img
                src={dark ? "/hcp_logo_dark.png" : "/hcp_logo.jpeg"}
                alt=""
                className={dark ? "h-9 w-9 rounded-xl shadow-md" : "h-9 w-9 rounded-xl shadow-md ring-1 ring-black/5"}
              />
              <span className="leading-tight">
                Menu
                {inbox.counts.total > 0 && (
                  <span className="ml-2 align-middle text-[11px] font-semibold text-muted-foreground">
                    {formatBadgeCount(inbox.counts.total)} pending
                  </span>
                )}
              </span>
            </SheetTitle>
          </SheetHeader>

          <nav className="flex-1 space-y-4 overflow-y-auto px-2 py-4">
            {!restricted ? (
              <div className="px-1" onClick={() => setMenuOpen(false)}>
                <SearchTrigger />
              </div>
            ) : null}
            {desktopGroups.map((group) => (
              <div key={group.title} className="space-y-1">
                <div className="px-3 pb-1 text-[10px] font-semibold uppercase tracking-wider text-muted-foreground">
                  {group.title}
                </div>
                {group.items.map((item) => (
                  <NavLink key={item.to} item={item} />
                ))}
              </div>
            ))}
          </nav>

          <div className="space-y-3 border-t border-border px-4 py-4 pb-[max(1rem,env(safe-area-inset-bottom,0px))]">
            <div className="min-w-0">
              <div className="truncate text-sm font-medium">{user?.name}</div>
              <div className="truncate text-xs text-muted-foreground">{user?.role}</div>
            </div>
            <div className="flex items-center gap-2">
              <button
                type="button"
                onClick={toggleTheme}
                className="flex h-11 flex-1 items-center justify-center gap-2 rounded-xl border border-border bg-background px-3 text-sm text-muted-foreground shadow-sm"
                aria-label="Toggle theme"
              >
                {dark ? <Sun className="h-4 w-4 shrink-0" /> : <Moon className="h-4 w-4 shrink-0" />}
                {dark ? "Light" : "Dark"}
              </button>
              <button
                type="button"
                onClick={() => {
                  setMenuOpen(false);
                  logout();
                  navigate({ to: "/" });
                }}
                className="flex h-11 w-11 items-center justify-center rounded-xl border border-border text-muted-foreground shadow-sm"
                aria-label="Logout"
              >
                <LogOut className="h-4 w-4" />
              </button>
            </div>
          </div>
        </SheetContent>
      </Sheet>

      {showMobileBottomNav && mobileBottomItems.length > 0 ? (
        <nav
          className="app-glass fixed inset-x-0 bottom-0 z-30 border-t md:hidden"
          style={{ paddingBottom: "env(safe-area-inset-bottom, 0px)" }}
          aria-label="Primary"
        >
          <div className="mx-auto flex h-[3.75rem] max-w-7xl items-stretch justify-around px-1">
            {mobileBottomItems.map((item) => {
              const active = item.match(path);
              const badge = badgeFor(item.badge);
              return (
                <Link
                  key={item.to}
                  to={item.to}
                  className={cn(
                    "relative flex min-w-0 flex-1 flex-col items-center justify-center gap-0.5 px-1 text-[10px] font-medium transition-colors",
                    active ? "text-primary" : "text-muted-foreground",
                  )}
                >
                  <span className="relative">
                    <item.icon className={cn("h-5 w-5", active && "stroke-[2.25px]")} />
                    {badge ? (
                      <span className="absolute -right-2.5 -top-1.5 flex h-4 min-w-4 items-center justify-center rounded-full bg-warning px-0.5 text-[9px] font-bold text-warning-foreground">
                        {badge}
                      </span>
                    ) : null}
                  </span>
                  <span className="max-w-full truncate">{item.shortLabel ?? item.label}</span>
                </Link>
              );
            })}
            <button
              type="button"
              onClick={() => setMenuOpen(true)}
              className="flex min-w-0 flex-1 flex-col items-center justify-center gap-0.5 px-1 text-[10px] font-medium text-muted-foreground"
              aria-label="More menu"
            >
              <Menu className="h-5 w-5" />
              <span>More</span>
            </button>
          </div>
        </nav>
      ) : null}

      {!restricted ? <GlobalCommandPalette /> : null}
      <TestWalkDock />
    </div>
  );
}
