import { useEffect, useMemo, useState } from "react";
import { createFileRoute, redirect } from "@tanstack/react-router";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { ChevronDown, Loader2, Plus, Trash2 } from "lucide-react";
import { toast } from "sonner";
import { SearchableSelect } from "@/components/SearchableSelect";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/lib/auth-context";
import { canViewAllLoomReports } from "@/lib/feature-flags";
import { usePlantAccess } from "@/lib/plant-access-api";
import { getPlantCompanies } from "@/lib/plant-consumption-api";
import {
  listCuttingRegister,
  listCuttingRolls,
  saveCutting,
  type CuttingSaveLine,
} from "@/lib/plant-production-api";
import { cn } from "@/lib/utils";

export const Route = createFileRoute("/_app/cutting-report")({
  beforeLoad: () => {
    // Cutting entry temporarily hidden from Plant Report Entry.
    throw redirect({ to: "/plant-reports", search: { tab: "loom" } });
  },
});

type CuttingRow = {
  key: string;
  rollNo: string;
  size: string;
  reqGsm: string;
  color: string;
  netWt: string;
  mtr: string;
  cutPcs: string;
  cutSize: string;
  balance: string;
  wastageKg: string;
  remarks: string;
  fgItemCode: string;
  fgCutItemCode: string;
};

const FABRIC_SECTIONS = [
  "Body Fabric",
  "Side Fabric",
  "Top Fabric",
  "Bottom Fabric",
  "F/S",
  "D/S",
  "Loop",
  "Baffle",
] as const;

type FabricSection = (typeof FABRIC_SECTIONS)[number];

const DEFAULT_UNIT = "K.P. WOVEN PRIVATE LIMITED";
const SHIFTS = ["A", "B", "C", "Day"];
const ROLL_TYPES = ["Loom", "NeedleLoom"];
const USE_FOR = ["SMALL BAG", "FIBC", "OTHER"];

function todayIso() {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

function num(value: string) {
  const n = Number(String(value).replace(/,/g, "").trim());
  return Number.isFinite(n) ? n : 0;
}

function fmt(n: number, digits = 2) {
  return n.toLocaleString("en-IN", { minimumFractionDigits: 0, maximumFractionDigits: digits });
}

function blankRow(): CuttingRow {
  return {
    key: crypto.randomUUID(),
    rollNo: "",
    size: "",
    reqGsm: "",
    color: "",
    netWt: "",
    mtr: "",
    cutPcs: "",
    cutSize: "",
    balance: "",
    wastageKg: "",
    remarks: "",
    fgItemCode: "",
    fgCutItemCode: "",
  };
}

function parseQuality(quality: string, rollType: string) {
  const parts = quality.trim().split(/\s+/);
  if (rollType === "NeedleLoom") {
    return { size: parts[0] ?? "", color: parts[1] ?? "" };
  }
  return { size: parts[1] ?? "", color: parts[3] ?? "" };
}

function emptySections(): Record<FabricSection, CuttingRow[]> {
  return Object.fromEntries(FABRIC_SECTIONS.map((s) => [s, [blankRow(), blankRow()]])) as Record<
    FabricSection,
    CuttingRow[]
  >;
}

export function CuttingReportPage({ embedded = false }: { embedded?: boolean } = {}) {
  const { user } = useAuth();
  const queryClient = useQueryClient();
  const plantAccess = usePlantAccess();
  const viewAll =
    (plantAccess.data?.canViewAllUnits ?? false) || canViewAllLoomReports(user?.username);
  const canEnter = plantAccess.data?.canAccessCuttingEntry ?? false;
  const showEntryForms = canEnter || !viewAll;

  const companies = useQuery({
    queryKey: ["plant-companies"],
    queryFn: getPlantCompanies,
    staleTime: 5 * 60_000,
    retry: 2,
    refetchOnMount: "always",
  });
  const unitOptions = useMemo(() => {
    const fromApi = (companies.data ?? []).map((c) => ({ value: c.name, label: c.name }));
    if (fromApi.length > 0) return fromApi;
    return [{ value: DEFAULT_UNIT, label: DEFAULT_UNIT }];
  }, [companies.data]);

  const [unit, setUnit] = useState(DEFAULT_UNIT);
  const [entryDate, setEntryDate] = useState(todayIso);
  const [shift, setShift] = useState("A");
  const [rollType, setRollType] = useState("Loom");
  const [useFor, setUseFor] = useState("SMALL BAG");
  const [warehouse, setWarehouse] = useState("Cutting Godown");
  const [partyName, setPartyName] = useState("");
  const [woNo, setWoNo] = useState("");
  const [orderQty, setOrderQty] = useState("");
  const [bagSize, setBagSize] = useState("");
  const [sections, setSections] = useState<Record<FabricSection, CuttingRow[]>>(emptySections);
  const [busy, setBusy] = useState(false);
  const [activeSection, setActiveSection] = useState<FabricSection>("Body Fabric");
  /** Portrait cutting cards stay collapsed until the user opens them. */
  const [expandedRowKeys, setExpandedRowKeys] = useState<Set<string>>(() => new Set());
  const [registerFrom, setRegisterFrom] = useState(() => {
    const d = new Date();
    d.setDate(d.getDate() - 30);
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
  });
  const [registerTo, setRegisterTo] = useState(todayIso);
  /** Register body stays closed on phones until the user opens it. */
  const [registerOpen, setRegisterOpen] = useState(false);

  useEffect(() => {
    const mq = window.matchMedia("(min-width: 768px)");
    const sync = () => setRegisterOpen(mq.matches);
    sync();
    mq.addEventListener("change", sync);
    return () => mq.removeEventListener("change", sync);
  }, []);

  function toggleRowExpanded(key: string) {
    setExpandedRowKeys((prev) => {
      const next = new Set(prev);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      return next;
    });
  }

  const register = useQuery({
    queryKey: ["cutting-register", unit, viewAll, registerFrom, registerTo, user?.username],
    queryFn: () =>
      listCuttingRegister({
        company: viewAll ? undefined : unit,
        from: registerFrom,
        to: registerTo,
        username: user?.username,
        viewAll,
      }),
    enabled: Boolean(user?.username),
  });

  function rowUsed(r: CuttingRow) {
    return Boolean(r.rollNo.trim() || num(r.mtr) > 0 || num(r.netWt) > 0 || num(r.cutPcs) > 0);
  }

  const sectionCounts = useMemo(() => {
    const map = {} as Record<FabricSection, number>;
    for (const section of FABRIC_SECTIONS) map[section] = sections[section].filter(rowUsed).length;
    return map;
  }, [sections]);

  const totals = useMemo(() => {
    let rolls = 0;
    let mtrs = 0;
    let netWt = 0;
    let cutPcs = 0;
    let wastage = 0;
    for (const rows of Object.values(sections)) {
      for (const r of rows) {
        if (!rowUsed(r)) continue;
        rolls += 1;
        mtrs += num(r.mtr);
        netWt += num(r.netWt);
        cutPcs += num(r.cutPcs);
        wastage += num(r.wastageKg);
      }
    }
    return { rolls, mtrs, netWt, cutPcs, wastage };
  }, [sections]);

  function updateRow(section: FabricSection, key: string, patch: Partial<CuttingRow>) {
    setSections((prev) => ({
      ...prev,
      [section]: prev[section].map((r) => (r.key === key ? { ...r, ...patch } : r)),
    }));
  }

  async function loadRollsFromErp() {
    if (!unit) {
      toast.error("Select a unit / plant.");
      return;
    }
    setBusy(true);
    try {
      const rolls = await listCuttingRolls({
        company: unit,
        warehouse,
        rollType,
        username: user?.username,
      });
      if (rolls.length === 0) {
        toast.message("No open cutting rolls in ERP for this warehouse / type.");
        return;
      }
      const mapped: CuttingRow[] = rolls.slice(0, 40).map((r) => {
        const q = parseQuality(r.quality ?? "", rollType);
        return {
          key: crypto.randomUUID(),
          rollNo: r.rollNo ?? "",
          size: q.size || bagSize,
          reqGsm: String(r.reqGsm ?? ""),
          color: q.color,
          netWt: r.netWt ? String(r.netWt) : "",
          mtr: r.metre ? String(r.metre) : "",
          cutPcs: "",
          cutSize: "",
          balance: "",
          wastageKg: "",
          remarks: r.remarks ?? "",
          fgItemCode: r.fgItemCode ?? "",
          fgCutItemCode: r.fgCutItemCode ?? "",
        };
      });
      if (!partyName.trim() && rolls[0]?.partyName) setPartyName(rolls[0].partyName);
      if (!woNo.trim() && rolls[0]?.marketingOrdNo) setWoNo(rolls[0].marketingOrdNo);
      setSections((prev) => ({ ...prev, [activeSection]: mapped.length > 0 ? mapped : [blankRow()] }));
      toast.success(`Loaded ${mapped.length} roll(s) from vw_Prod_CuttingRoll`);
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Failed to load rolls");
    } finally {
      setBusy(false);
    }
  }

  async function onSave() {
    if (!unit) {
      toast.error("Select a unit / plant.");
      return;
    }
    if (!partyName.trim() || !woNo.trim()) {
      toast.error("Enter party and W.O. / P.O. (same as ERP cutting entry).");
      return;
    }
    if (totals.rolls === 0) {
      toast.error("Enter at least one cutting row.");
      return;
    }
    setBusy(true);
    try {
      const lines: CuttingSaveLine[] = [];
      for (const section of FABRIC_SECTIONS) {
        for (const r of sections[section].filter(rowUsed)) {
          lines.push({
            useFor: `${useFor} / ${section}`,
            rollNo: r.rollNo,
            rollType,
            size: r.size || bagSize,
            reqGsm: r.reqGsm,
            color: r.color,
            netWt: num(r.netWt),
            orderQty: num(orderQty),
            cutSize: num(r.cutSize),
            rollSize: "Full",
            cutPcs: num(r.cutPcs),
            balCutPcs: r.balance,
            wastageKg: num(r.wastageKg),
            remarks: r.remarks,
            metre: num(r.mtr),
            fgItemCode: r.fgItemCode,
            fgCutItemCode: r.fgCutItemCode,
          });
        }
      }
      const result = await saveCutting({
        company: unit,
        userName: user?.username ?? "",
        entryDate,
        shift,
        buyerName: partyName,
        poNo: woNo,
        marketingOrdNo: woNo,
        headerOrderQty: num(orderQty),
        warehouse,
        rollType,
        useFor,
        lines,
      });
      const stockNote =
        result.stockPosted && result.stockPosted > 0
          ? ` · ${result.stockPosted} with stock journal / warehouse`
          : " · stock journal skipped where FG codes missing";
      toast.success(`Saved ${result.saved} cutting line(s) to ERP`, {
        description: `${unit} · ${woNo} · ${totals.rolls} rolls · ${fmt(totals.netWt)} kg${stockNote}`,
      });
      setSections(emptySections());
      setExpandedRowKeys(new Set());
      setPartyName("");
      setWoNo("");
      setOrderQty("");
      setBagSize("");
      await queryClient.invalidateQueries({ queryKey: ["cutting-register"] });
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Save failed");
    } finally {
      setBusy(false);
    }
  }

  const unitPlaceholder = companies.isError
    ? "Failed to load units — retry"
    : companies.isPending && !companies.data
      ? "Loading units…"
      : "Select unit";

  const activeRows = sections[activeSection];

  return (
    <div className="space-y-5 md:space-y-6">
      {!embedded ? (
        <div className="space-y-1.5">
          <p className="text-[11px] font-semibold uppercase tracking-[0.18em] text-primary">Plant entry</p>
          <h1 className="text-xl font-semibold tracking-tight sm:text-2xl md:text-3xl">Order Wise Cutting Entry</h1>
          <p className="max-w-3xl text-sm leading-relaxed text-muted-foreground">
            Saves to ERP <span className="font-medium text-foreground">CuttingEntry</span> like FrmCuttingEntry; with FG codes also posts stock journal, warehouse, and Prod_RMD_InOut.
          </p>
        </div>
      ) : null}

      {viewAll ? (
        <section className="rounded-xl border border-primary/25 bg-card shadow-sm">
          <button
            type="button"
            className="flex w-full items-start justify-between gap-3 bg-primary/5 px-3 py-3 text-left sm:px-4"
            aria-expanded={registerOpen}
            onClick={() => setRegisterOpen((value) => !value)}
          >
            <div className="min-w-0">
              <p className="text-[10px] font-semibold uppercase tracking-[0.16em] text-primary">ERP register</p>
              <h2 className="text-sm font-semibold">Cutting production register (all units)</h2>
              <p className="text-xs text-muted-foreground">
                Live from ERP CuttingEntry — last 30 days by default. Tap to {registerOpen ? "hide" : "show"}.
              </p>
            </div>
            <ChevronDown className={cn("mt-1 h-4 w-4 shrink-0 text-muted-foreground transition", registerOpen && "rotate-180")} />
          </button>
          {registerOpen ? (
            <>
              <div className="grid grid-cols-2 gap-2 border-t border-border px-3 py-3 sm:flex sm:flex-wrap sm:items-end sm:gap-3 sm:px-4">
                <div className="space-y-1">
                  <Label htmlFor="cut-from" className="text-[11px]">
                    From
                  </Label>
                  <Input id="cut-from" type="date" className="h-10 w-full sm:h-9 sm:w-[10.5rem]" value={registerFrom} onChange={(e) => setRegisterFrom(e.target.value)} />
                </div>
                <div className="space-y-1">
                  <Label htmlFor="cut-to" className="text-[11px]">
                    To
                  </Label>
                  <Input id="cut-to" type="date" className="h-10 w-full sm:h-9 sm:w-[10.5rem]" value={registerTo} onChange={(e) => setRegisterTo(e.target.value)} />
                </div>
                <Button type="button" variant="outline" className="col-span-2 h-10 sm:h-9 sm:w-auto" onClick={() => void register.refetch()}>
                  Refresh
                </Button>
              </div>
              <div className="border-t border-border">
                {register.isLoading ? (
                  <div className="flex items-center gap-2 px-4 py-6 text-sm text-muted-foreground">
                    <Loader2 className="h-4 w-4 animate-spin" /> Loading…
                  </div>
                ) : register.isError ? (
                  <div className="px-4 py-6 text-sm text-destructive">{(register.error as Error)?.message || "Failed to load."}</div>
                ) : (register.data?.length ?? 0) === 0 ? (
                  <div className="px-4 py-6 text-sm text-muted-foreground">No CuttingEntry rows in this range. Widen From/To and Refresh.</div>
                ) : (
                  <>
                    <div className="plant-portrait-cards space-y-2 p-3">
                      {(register.data ?? []).map((e, i) => (
                        <article key={`${e.companyName}-${e.entryDate}-${e.poNo}-${i}`} className="rounded-xl border border-border bg-background px-3 py-3">
                          <div className="flex items-center gap-2">
                            <span className="text-sm font-medium">{e.entryDate}</span>
                            <span className="rounded-md bg-primary/10 px-2 py-0.5 text-xs font-semibold text-primary">Shift {e.shift}</span>
                          </div>
                          <p className="mt-1.5 truncate text-sm" title={e.companyName}>{e.companyName}</p>
                          <p className="truncate text-xs text-muted-foreground">
                            {e.buyerName || "—"} · {e.poNo || "—"}
                          </p>
                          <div className="mt-2.5 grid grid-cols-4 gap-2 border-t border-border/50 pt-2.5 text-center">
                            <div>
                              <div className="text-[10px] uppercase text-muted-foreground">Rolls</div>
                              <div className="text-sm font-semibold tabular-nums">{e.rolls}</div>
                            </div>
                            <div>
                              <div className="text-[10px] uppercase text-muted-foreground">Net</div>
                              <div className="text-sm font-semibold tabular-nums">{fmt(e.netWt)}</div>
                            </div>
                            <div>
                              <div className="text-[10px] uppercase text-muted-foreground">Pcs</div>
                              <div className="text-sm font-semibold tabular-nums">{fmt(e.cutPcs)}</div>
                            </div>
                            <div>
                              <div className="text-[10px] uppercase text-muted-foreground">Waste</div>
                              <div className="text-sm font-semibold tabular-nums">{fmt(e.wastageKg)}</div>
                            </div>
                          </div>
                        </article>
                      ))}
                    </div>
                    <div className="plant-wide-layout overflow-x-auto">
                      <table className="min-w-[980px] w-full border-collapse text-xs">
                        <thead>
                          <tr className="bg-secondary/40 text-left">
                            {["Date", "Shift", "Unit", "Party", "W.O.", "Rolls", "Net Wt", "Cut Pcs", "Wastage"].map((h) => (
                              <th key={h} className="whitespace-nowrap px-2 py-2 font-semibold">
                                {h}
                              </th>
                            ))}
                          </tr>
                        </thead>
                        <tbody>
                          {(register.data ?? []).map((e, i) => (
                            <tr key={`${e.companyName}-${e.entryDate}-${e.poNo}-${i}`} className="border-t border-border">
                              <td className="px-2 py-1.5 whitespace-nowrap">{e.entryDate}</td>
                              <td className="px-2 py-1.5">{e.shift}</td>
                              <td className="px-2 py-1.5 max-w-[14rem] truncate" title={e.companyName}>
                                {e.companyName}
                              </td>
                              <td className="px-2 py-1.5 max-w-[10rem] truncate">{e.buyerName || "—"}</td>
                              <td className="px-2 py-1.5">{e.poNo || "—"}</td>
                              <td className="px-2 py-1.5 tabular-nums">{e.rolls}</td>
                              <td className="px-2 py-1.5 tabular-nums">{fmt(e.netWt)}</td>
                              <td className="px-2 py-1.5 tabular-nums">{fmt(e.cutPcs)}</td>
                              <td className="px-2 py-1.5 tabular-nums">{fmt(e.wastageKg)}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  </>
                )}
              </div>
            </>
          ) : null}
        </section>
      ) : null}

      {!showEntryForms && (
        <p className="rounded-xl border border-dashed border-border bg-secondary/20 px-4 py-3 text-sm text-muted-foreground">
          Entry forms are hidden — this login has view-all register rights only. Saving still needs ERP DisRoll / CrRoll.
        </p>
      )}

      {showEntryForms && (
      <div className="space-y-5 md:space-y-6">
      <section className="rounded-xl border border-border bg-card p-4 shadow-sm sm:p-5">
        <div className="grid gap-4 md:grid-cols-3 xl:grid-cols-4">
          <div className="space-y-1.5">
            <Label>Unit / Plant</Label>
            <SearchableSelect options={unitOptions} value={unit} onChange={setUnit} placeholder={unitPlaceholder} searchPlaceholder="Search unit…" />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="cut-date">Date</Label>
            <Input id="cut-date" type="date" value={entryDate} onChange={(e) => setEntryDate(e.target.value)} />
          </div>
          <div className="space-y-1.5">
            <Label>Shift</Label>
            <div className="flex flex-wrap gap-2">
              {SHIFTS.map((s) => (
                <button
                  key={s}
                  type="button"
                  onClick={() => setShift(s)}
                  className={cn(
                    "h-11 min-w-[2.5rem] flex-1 rounded-md border text-sm font-medium md:h-10",
                    shift === s ? "border-primary bg-primary text-primary-foreground" : "border-border bg-background",
                  )}
                >
                  {s}
                </button>
              ))}
            </div>
          </div>
          <div className="space-y-1.5">
            <Label>Roll type</Label>
            <div className="flex gap-2">
              {ROLL_TYPES.map((t) => (
                <button
                  key={t}
                  type="button"
                  onClick={() => setRollType(t)}
                  className={cn(
                    "h-11 flex-1 rounded-md border text-sm font-medium md:h-10",
                    rollType === t ? "border-primary bg-primary text-primary-foreground" : "border-border bg-background",
                  )}
                >
                  {t}
                </button>
              ))}
            </div>
          </div>
          <div className="space-y-1.5">
            <Label>Use for</Label>
            <SearchableSelect
              options={USE_FOR.map((v) => ({ value: v, label: v }))}
              value={useFor}
              onChange={setUseFor}
              placeholder="Use for"
            />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="warehouse">Warehouse</Label>
            <Input id="warehouse" value={warehouse} onChange={(e) => setWarehouse(e.target.value)} />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="party">Party / Buyer</Label>
            <Input id="party" value={partyName} onChange={(e) => setPartyName(e.target.value)} />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="wo">W.O. / P.O.</Label>
            <Input id="wo" value={woNo} onChange={(e) => setWoNo(e.target.value)} />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="ord-qty">Order qty</Label>
            <Input id="ord-qty" value={orderQty} onChange={(e) => setOrderQty(e.target.value)} />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="bag-size">Bag / size</Label>
            <Input id="bag-size" value={bagSize} onChange={(e) => setBagSize(e.target.value)} />
          </div>
        </div>
        <p className="mt-3 text-xs text-muted-foreground">
          Fabric tabs map into CuttingEntry <span className="font-medium text-foreground">UseFor</span>. Include FG / FG Cut codes to post stock like ERP.
        </p>
      </section>

      <section className="rounded-xl border border-border bg-card shadow-sm">
        <div className="no-scrollbar flex gap-1 overflow-x-auto border-b border-border px-2 py-2 sm:flex-wrap sm:overflow-visible sm:px-3">
          {FABRIC_SECTIONS.map((section) => (
            <button
              key={section}
              type="button"
              onClick={() => {
                setActiveSection(section);
                setExpandedRowKeys(new Set());
              }}
              className={cn(
                "shrink-0 rounded-md px-3 py-2 text-xs font-medium",
                activeSection === section ? "bg-primary text-primary-foreground" : "text-muted-foreground hover:bg-secondary/50",
              )}
            >
              {section}
              {sectionCounts[section] > 0 ? ` (${sectionCounts[section]})` : ""}
            </button>
          ))}
        </div>
        <div className="space-y-3 border-b border-border px-3 py-3 sm:flex sm:flex-wrap sm:items-center sm:justify-between sm:gap-3 sm:px-4">
          <div>
            <h2 className="text-sm font-semibold">{activeSection}</h2>
            <p className="text-xs text-muted-foreground">
              Roll + FG codes → CuttingEntry, stockJournal, Warehouse, Prod_RMD_InOut
            </p>
          </div>
          <div className="grid grid-cols-2 gap-2 sm:flex sm:flex-wrap">
            <Button type="button" variant="outline" disabled={busy} onClick={() => void loadRollsFromErp()}>
              Load ERP rolls
            </Button>
            <Button
              type="button"
              variant="outline"
              onClick={() => {
                const next = blankRow();
                setSections((prev) => ({ ...prev, [activeSection]: [...prev[activeSection], next] }));
                setExpandedRowKeys((prev) => new Set(prev).add(next.key));
              }}
            >
              <Plus className="mr-1.5 h-3.5 w-3.5" />
              Add row
            </Button>
          </div>
        </div>

        {/* Portrait phone: collapsed cutting cards */}
        <div className="plant-portrait-cards space-y-3 p-3">
          {activeRows.map((row, index) => {
            const expanded = expandedRowKeys.has(row.key);
            return (
              <article key={row.key} className="rounded-xl border border-border bg-background">
                <div className="flex items-center gap-2 px-3 py-3">
                  <button
                    type="button"
                    className="flex min-w-0 flex-1 items-center gap-2 text-left"
                    aria-expanded={expanded}
                    onClick={() => toggleRowExpanded(row.key)}
                  >
                    <ChevronDown className={cn("h-4 w-4 shrink-0 text-muted-foreground transition", expanded && "rotate-180")} />
                    <div className="min-w-0">
                      <p className="text-[10px] font-semibold uppercase tracking-[0.14em] text-primary">Row {index + 1}</p>
                      <p className="truncate text-xs text-muted-foreground">{row.rollNo || "Tap to enter roll"}</p>
                    </div>
                    <div className="ml-auto grid shrink-0 grid-cols-3 gap-3 text-right">
                      <div>
                        <p className="text-[9px] font-semibold uppercase tracking-wide text-muted-foreground">Net</p>
                        <p className="text-sm font-medium tabular-nums">{row.netWt || "—"}</p>
                      </div>
                      <div>
                        <p className="text-[9px] font-semibold uppercase tracking-wide text-muted-foreground">Mtr</p>
                        <p className="text-sm font-medium tabular-nums">{row.mtr || "—"}</p>
                      </div>
                      <div>
                        <p className="text-[9px] font-semibold uppercase tracking-wide text-muted-foreground">Pcs</p>
                        <p className="text-sm font-medium tabular-nums">{row.cutPcs || "—"}</p>
                      </div>
                    </div>
                  </button>
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    className="h-10 shrink-0 text-muted-foreground"
                    disabled={activeRows.length <= 1}
                    onClick={() => {
                      setSections((prev) => ({
                        ...prev,
                        [activeSection]:
                          prev[activeSection].length <= 1
                            ? prev[activeSection]
                            : prev[activeSection].filter((r) => r.key !== row.key),
                      }));
                      setExpandedRowKeys((prev) => {
                        const next = new Set(prev);
                        next.delete(row.key);
                        return next;
                      });
                    }}
                  >
                    <Trash2 className="h-3.5 w-3.5" />
                  </Button>
                </div>
                {expanded ? (
                  <div className="grid grid-cols-2 gap-3 border-t border-border/60 px-3 pb-3 pt-3">
                    {(
                      [
                        ["rollNo", "Roll No", true],
                        ["size", "Size", false],
                        ["reqGsm", "Req GSM", false],
                        ["color", "Color", false],
                        ["netWt", "Net Wt", false],
                        ["mtr", "Mtr", false],
                        ["cutPcs", "Cut Pcs", false],
                        ["cutSize", "Cut Size", false],
                        ["balance", "Balance", false],
                        ["wastageKg", "Wastage kg", false],
                        ["fgItemCode", "FG Item", true],
                        ["fgCutItemCode", "FG Cut", true],
                        ["remarks", "Remarks", true],
                      ] as const
                    ).map(([field, label, wide]) => (
                      <label key={field} className={cn("block space-y-1", wide && "col-span-2")}>
                        <span className="text-[11px] font-medium text-muted-foreground">{label}</span>
                        <Input
                          value={row[field]}
                          placeholder={label}
                          onChange={(e) => updateRow(activeSection, row.key, { [field]: e.target.value })}
                        />
                      </label>
                    ))}
                  </div>
                ) : null}
              </article>
            );
          })}
        </div>

        <div className="plant-wide-layout overflow-x-auto">
          <table className="min-w-[1300px] w-full border-collapse text-xs">
            <thead>
              <tr className="bg-secondary/40 text-left">
                {[
                  "Roll No",
                  "Size",
                  "Req GSM",
                  "Color",
                  "Net Wt",
                  "Mtr",
                  "Cut Pcs",
                  "Cut Size",
                  "Balance",
                  "Wastage kg",
                  "FG Item",
                  "FG Cut",
                  "Remarks",
                  "",
                ].map((h) => (
                  <th key={h || "actions"} className="whitespace-nowrap px-2 py-2 font-semibold">
                    {h}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {activeRows.map((row) => (
                <tr key={row.key} className="border-t border-border">
                  {(
                    [
                      ["rollNo", "Roll"],
                      ["size", "Size"],
                      ["reqGsm", "GSM"],
                      ["color", "Color"],
                      ["netWt", "Net"],
                      ["mtr", "Mtr"],
                      ["cutPcs", "Pcs"],
                      ["cutSize", "Cut"],
                      ["balance", "Bal"],
                      ["wastageKg", "Waste"],
                      ["fgItemCode", "FG"],
                      ["fgCutItemCode", "Cut FG"],
                      ["remarks", "Note"],
                    ] as const
                  ).map(([field, ph]) => (
                    <td key={field} className="px-1.5 py-1">
                      <Input
                        value={row[field]}
                        placeholder={ph}
                        className="h-8 min-w-[4.5rem] text-xs"
                        onChange={(e) => updateRow(activeSection, row.key, { [field]: e.target.value })}
                      />
                    </td>
                  ))}
                  <td className="px-1.5 py-1">
                    <Button
                      type="button"
                      variant="ghost"
                      size="icon"
                      className="h-8 w-8 text-muted-foreground"
                      disabled={activeRows.length <= 1}
                      onClick={() =>
                        setSections((prev) => ({
                          ...prev,
                          [activeSection]:
                            prev[activeSection].length <= 1
                              ? prev[activeSection]
                              : prev[activeSection].filter((r) => r.key !== row.key),
                        }))
                      }
                    >
                      <Trash2 className="h-3.5 w-3.5" />
                    </Button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <div className="grid grid-cols-2 gap-2 border-t border-border px-3 py-3 sm:grid-cols-2 lg:grid-cols-5 sm:px-4">
          <div className="rounded-lg border border-border/70 bg-background px-3 py-2">
            <div className="text-[10px] font-semibold uppercase tracking-wide text-muted-foreground">Rolls</div>
            <div className="text-lg font-semibold tabular-nums">{totals.rolls}</div>
          </div>
          <div className="rounded-lg border border-border/70 bg-background px-3 py-2">
            <div className="text-[10px] font-semibold uppercase tracking-wide text-muted-foreground">Metres</div>
            <div className="text-lg font-semibold tabular-nums">{fmt(totals.mtrs)}</div>
          </div>
          <div className="rounded-lg border border-border/70 bg-background px-3 py-2">
            <div className="text-[10px] font-semibold uppercase tracking-wide text-muted-foreground">Net kg</div>
            <div className="text-lg font-semibold tabular-nums">{fmt(totals.netWt)}</div>
          </div>
          <div className="rounded-lg border border-border/70 bg-background px-3 py-2">
            <div className="text-[10px] font-semibold uppercase tracking-wide text-muted-foreground">Cut pcs</div>
            <div className="text-lg font-semibold tabular-nums">{fmt(totals.cutPcs)}</div>
          </div>
          <div className="col-span-2 rounded-lg border border-border/70 bg-background px-3 py-2 lg:col-span-1">
            <div className="text-[10px] font-semibold uppercase tracking-wide text-muted-foreground">Wastage kg</div>
            <div className="text-lg font-semibold tabular-nums">{fmt(totals.wastage)}</div>
          </div>
        </div>
        <div className="app-sticky-actions plant-portrait-only fixed inset-x-0 z-20 flex gap-2 border-t border-border bg-surface/95 p-3 backdrop-blur">
          <Button type="button" className="flex-1" onClick={() => void onSave()} disabled={busy}>
            {busy ? <Loader2 className="mr-1.5 h-4 w-4 animate-spin" /> : null}
            Save to ERP
          </Button>
          <Button
            type="button"
            variant="outline"
            className="flex-1"
            disabled={busy}
            onClick={() => {
              setSections(emptySections());
              setExpandedRowKeys(new Set());
              setPartyName("");
              setWoNo("");
              setOrderQty("");
              setBagSize("");
              toast.success("Form cleared");
            }}
          >
            Clear
          </Button>
        </div>
        <div className="hidden gap-2 border-t border-border p-4 md:flex landscape:flex">
          <Button type="button" onClick={() => void onSave()} disabled={busy}>
            {busy ? <Loader2 className="mr-1.5 h-4 w-4 animate-spin" /> : null}
            Save to ERP
          </Button>
          <Button
            type="button"
            variant="outline"
            disabled={busy}
            onClick={() => {
              setSections(emptySections());
              setExpandedRowKeys(new Set());
              setPartyName("");
              setWoNo("");
              setOrderQty("");
              setBagSize("");
              toast.success("Form cleared");
            }}
          >
            Clear
          </Button>
        </div>
        <div className="pb-action plant-portrait-only" aria-hidden />
      </section>
      </div>
      )}
    </div>
  );
}
