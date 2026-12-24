import { useEffect, useMemo, useRef, useState } from "react";
import { createFileRoute } from "@tanstack/react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Copy, Grid3x3, ListChecks, Loader2, Plus, RefreshCw, RotateCcw, Save, Search, Trash2, X } from "lucide-react";
import { toast } from "sonner";
import { SearchableSelect, type SearchableSelectOption } from "@/components/SearchableSelect";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/lib/auth-context";
import {
  deleteLoomAllocation,
  listAllocatedOn,
  listLoomAllocationOrders,
  listLoomAllocations,
  LoomAllocationConfirmError,
  saveLoomAllocations,
  updateLoomAllocation,
  type LoomAllocation,
  type LoomAllocationLine,
  type LoomAllocationList,
  type LoomItemOption,
} from "@/lib/loom-allocation-api";
import { usePlantAccess } from "@/lib/plant-access-api";
import { getPlantCompanies } from "@/lib/plant-consumption-api";
import { cn } from "@/lib/utils";

export const Route = createFileRoute("/_app/loom-allocation")({
  head: () => ({ meta: [{ title: "Loom Allocation — PO Portal" }] }),
  component: () => <LoomAllocationPage />,
});

const DEFAULT_UNIT = "Plastene India Limited (Unit -II)";
/** ERP FrmProd_AllocationMaster: these sectors default the FG code; any other sector clears it. */
const FIBC_SECTORS = ["FIBC", "Spout", "BIGBAG"];
const FIBC_FG = "WIP00023";

function todayIso() {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

function fmtDate(iso: string | null | undefined) {
  if (!iso) return "—";
  const [y, m, d] = iso.slice(0, 10).split("-");
  return `${d}-${m}-${y}`;
}

function fmtNum(n: number | null | undefined) {
  return n == null ? "—" : n.toLocaleString("en-IN", { maximumFractionDigits: 2 });
}

type Line = {
  key: string;
  loomNo: string;
  reqGsm: string;
  color: string;
  sector: string;
  partyName: string;
  poNo: string;
  formulaId: string;
  mesh: string;
  warpBobin: string;
  weftBobin: string;
  remarks: string;
  size: string;
  allocationType: string;
  fgItemCode: string;
  condWarp: string;
  condWeft: string;
  monoYarn: string;
  vent: string;
  condDnr: string;
};

let lineSeq = 0;
function emptyLine(): Line {
  lineSeq += 1;
  return {
    key: `l${lineSeq}`,
    loomNo: "",
    reqGsm: "",
    color: "",
    sector: "",
    partyName: "",
    poNo: "",
    formulaId: "",
    mesh: "",
    warpBobin: "",
    weftBobin: "",
    remarks: "",
    size: "",
    allocationType: "",
    fgItemCode: "",
    condWarp: "",
    condWeft: "",
    monoYarn: "",
    vent: "",
    condDnr: "",
  };
}

function lineFromRow(r: LoomAllocation): Line {
  return {
    ...emptyLine(),
    loomNo: String(r.loomNo),
    reqGsm: r.reqGsm ? String(r.reqGsm) : "",
    color: r.color,
    sector: r.sector,
    partyName: r.partyName,
    poNo: r.poNo,
    formulaId: r.formulaId ? String(r.formulaId) : "",
    mesh: r.mesh,
    warpBobin: r.warpBobin,
    weftBobin: r.weftBobin,
    remarks: r.remarks,
    size: r.size ? String(r.size) : "",
    allocationType: r.allocationType,
    fgItemCode: r.fgItemCode,
    condWarp: r.condWarp,
    condWeft: r.condWeft,
    monoYarn: r.monoYarn,
    vent: String(r.vent ?? 0),
    condDnr: String(r.condDnr ?? 0),
  };
}

/** Mirrors ERP buttonSave_Click checks; returns the first message like ERP's MessageBox. */
function validateLine(l: Line, kp: boolean): string | null {
  const loom = l.loomNo || "?";
  const need = (v: string, label: string) => (v.trim() ? null : `Please fill information in Loom No : ${loom} for ${label}`);
  return (
    (l.loomNo ? null : "Choose a loom number") ??
    (Number(l.reqGsm) > 0 ? null : `Please fill information in Loom No : ${loom} for Req. GSM`) ??
    need(l.color, "Colour") ??
    need(l.sector, "Sector") ??
    need(l.partyName, "Party Name") ??
    need(l.poNo, "MarketingOrderNo") ??
    need(l.formulaId, "Formula Name") ??
    (l.fgItemCode ? null : "Please Select FG Code") ??
    (l.warpBobin && l.weftBobin ? null : "Please Select proper Bobbin") ??
    (l.fgItemCode === l.warpBobin || l.fgItemCode === l.weftBobin ? "Please Select Warp Bobbin" : null) ??
    (kp ? need(l.vent, "Vent") ?? need(l.condDnr, "Conductive DNR") ?? need(l.condWarp, "Conductive Yarn Warp") ?? need(l.condWeft, "Cond Yarn Weft") ?? need(l.monoYarn, "Mono. Yarn") : null) ??
    need(l.remarks, "Remarks") ??
    (Number(l.size) > 0 ? null : `Please fill information in Loom No : ${loom} for Size (CM)`)
  );
}

function toPayload(l: Line): LoomAllocationLine {
  return {
    loomNo: Number(l.loomNo),
    reqGsm: Number(l.reqGsm),
    color: l.color,
    sector: l.sector,
    partyName: l.partyName,
    poNo: l.poNo,
    formulaId: Number(l.formulaId),
    warpBobin: l.warpBobin,
    weftBobin: l.weftBobin,
    remarks: l.remarks.trim(),
    size: l.size ? Number(l.size) : null,
    allocationType: l.allocationType,
    fgItemCode: l.fgItemCode,
    condWarp: l.condWarp,
    condWeft: l.condWeft,
    monoYarn: l.monoYarn,
    vent: l.vent === "" ? null : Number(l.vent),
    condDnr: l.condDnr === "" ? null : Number(l.condDnr),
  };
}

function itemOptions(items: LoomItemOption[], current: string): SearchableSelectOption[] {
  const list = items.map((o) => ({
    value: o.code,
    label: `${o.name} (${o.code})${o.stock != null ? ` · ${fmtNum(o.stock)}` : ""}`,
  }));
  if (current && !list.some((o) => o.value === current)) list.unshift({ value: current, label: current });
  return list;
}

function stringOptions(values: string[], current: string): SearchableSelectOption[] {
  const list = values.map((v) => ({ value: v, label: v.trim() || v }));
  if (current && !values.includes(current)) list.unshift({ value: current, label: current });
  return list;
}

export function LoomAllocationPage({ embedded = false }: { embedded?: boolean } = {}) {
  const { user } = useAuth();
  const username = user?.username ?? "";
  const queryClient = useQueryClient();
  const plantAccess = usePlantAccess();
  const access = plantAccess.data;
  const canView = access?.canAccessLoomAllocation ?? false;
  const canCreate = access?.canCreateLoomAllocation ?? false;
  const canUpdate = access?.canUpdateLoomAllocation ?? false;
  const canDelete = access?.canDeleteLoomAllocation ?? false;

  const companies = useQuery({
    queryKey: ["plant-companies", username],
    queryFn: () => getPlantCompanies(username),
    staleTime: 5 * 60_000,
    retry: 2,
    enabled: Boolean(username) && canView,
  });
  const unitOptions = useMemo(() => {
    const fromApi = (companies.data ?? []).map((c) => ({ value: c.name, label: c.name.trim() }));
    return fromApi.length > 0 ? fromApi : [{ value: DEFAULT_UNIT, label: DEFAULT_UNIT }];
  }, [companies.data]);

  const [unit, setUnit] = useState(DEFAULT_UNIT);
  useEffect(() => {
    if (companies.data?.length && !companies.data.some((c) => c.name.trim() === unit.trim())) setUnit(companies.data[0].name);
  }, [companies.data, unit]);

  const [date, setDate] = useState(todayIso);
  const [lines, setLines] = useState<Line[]>(() => [emptyLine()]);
  const [editing, setEditing] = useState<LoomAllocation | null>(null);
  const [lineErrors, setLineErrors] = useState<Record<string, string>>({});
  const [confirmLooms, setConfirmLooms] = useState<string | null>(null);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const [showFormulas, setShowFormulas] = useState(false);
  const [showAllocated, setShowAllocated] = useState(false);
  const [openOnly, setOpenOnly] = useState(true);
  const [search, setSearch] = useState("");
  const topRef = useRef<HTMLDivElement>(null);

  const list = useQuery({
    queryKey: ["loom-allocation", unit, openOnly, username],
    queryFn: () => listLoomAllocations({ companyName: unit, activeOnly: openOnly, username }),
    enabled: Boolean(username) && Boolean(unit) && canView,
    staleTime: 60_000,
  });
  const data = list.data;
  const kp = data?.isKpWoven ?? false;

  function initialize() {
    setEditing(null);
    setLines([emptyLine()]);
    setLineErrors({});
    setDate(todayIso());
  }

  useEffect(() => {
    initialize();
  }, [unit]);

  const rows = useMemo(() => {
    const all = data?.allocations ?? [];
    const q = search.trim().toLowerCase();
    if (!q) return all;
    return all.filter((r) =>
      [String(r.loomNo), r.partyName, r.poNo, r.fgItemCode, r.fgName, r.formulaName, r.quality, r.color, r.sector, r.remarks].some(
        (v) => v.toLowerCase().includes(q),
      ),
    );
  }, [data, search]);

  const canEditRows = canUpdate || canDelete;
  function loadRow(r: LoomAllocation) {
    if (!r.isOpen || !canEditRows) return;
    setEditing(r);
    setLines([lineFromRow(r)]);
    setLineErrors({});
    setDate(r.allocationDate);
    topRef.current?.scrollIntoView({ behavior: "smooth", block: "start" });
  }

  function validateAll(): boolean {
    const errs: Record<string, string> = {};
    const seen = new Set<string>();
    for (const l of lines) {
      const msg = validateLine(l, kp) ?? (seen.has(l.loomNo) ? `Loom no ${l.loomNo} is entered twice.` : null);
      if (msg) errs[l.key] = msg;
      seen.add(l.loomNo);
    }
    setLineErrors(errs);
    const first = Object.values(errs)[0];
    if (first) toast.error(first);
    return !first;
  }

  const afterWrite = () => {
    void queryClient.invalidateQueries({ queryKey: ["loom-allocation"] });
    void queryClient.invalidateQueries({ queryKey: ["loom-allocated-on"] });
    initialize();
  };

  const save = useMutation({
    mutationFn: (confirmReallocate: boolean) =>
      saveLoomAllocations({
        company: data?.companyName ?? unit,
        userName: username,
        allocationDate: date,
        confirmReallocate,
        rows: lines.map(toPayload),
      }),
    onSuccess: (res) => {
      setConfirmLooms(null);
      if (res.skipped.length > 0) {
        toast.error(`Please check Loom no. ${res.missingLooms.join(", ")}`, {
          description: `${res.saved.length} saved · ${res.skipped.length} skipped (loom ${res.skipped.join(", ")})`,
          duration: 10_000,
        });
        setLineErrors(
          Object.fromEntries(
            lines.filter((l) => res.missingLooms.includes(Number(l.loomNo))).map((l) => [l.key, `Please check Loom no. (${l.loomNo})`]),
          ),
        );
        if (res.saved.length > 0) afterWrite();
        return;
      }
      toast.success(`Loom Allocation Entry Saved Succesfully · ${res.saved.length} saved`);
      afterWrite();
    },
    onError: (err) => {
      if (err instanceof LoomAllocationConfirmError) {
        setConfirmLooms(err.looms.join(", "));
        return;
      }
      setConfirmLooms(null);
      toast.error(err instanceof Error ? err.message : "Could not save");
    },
  });

  const update = useMutation({
    mutationFn: () =>
      updateLoomAllocation(editing!.srNo, { company: data?.companyName ?? unit, userName: username, row: toPayload(lines[0]) }),
    onSuccess: () => {
      toast.success(`Loom ${editing?.loomNo} allocation updated`);
      afterWrite();
    },
    onError: (err) => toast.error(err instanceof Error ? err.message : "Could not update"),
  });

  const remove = useMutation({
    mutationFn: () => deleteLoomAllocation(editing!.srNo, { company: data?.companyName ?? unit, userName: username }),
    onSuccess: () => {
      toast.success(`Loom ${editing?.loomNo} allocation deleted`);
      setConfirmDelete(false);
      afterWrite();
    },
    onError: (err) => toast.error(err instanceof Error ? err.message : "Could not delete"),
  });

  const busy = save.isPending || update.isPending || remove.isPending;

  if (plantAccess.isLoading) {
    return (
      <div className="flex items-center gap-2 py-10 text-sm text-muted-foreground">
        <Loader2 className="h-4 w-4 animate-spin" /> Checking ERP rights…
      </div>
    );
  }

  if (!canView) {
    return (
      <div className="space-y-2">
        {!embedded ? <h1 className="text-xl font-semibold tracking-tight sm:text-2xl">Loom Allocation</h1> : null}
        <p className="rounded-xl border border-dashed border-border bg-secondary/20 px-4 py-3 text-sm text-muted-foreground">
          No ERP right for Allocation Master (CrLoomEntry / DisLoomMaster / CrLoomMaster). Ask IT to grant the same right used in
          production ERP.
        </p>
      </div>
    );
  }

  const unitPlaceholder = companies.isError ? "Failed to load units — retry" : companies.isPending ? "Loading units…" : "Select unit";
  const actions = (
    <>
      <Button type="button" variant="outline" className="h-11 flex-1 px-2 md:h-10 md:flex-none md:px-4" onClick={initialize} disabled={busy}>
        <RotateCcw className="mr-1 h-4 w-4" /> Initialize
      </Button>
      {canCreate ? (
        <Button
          type="button"
          className="h-11 flex-1 px-2 md:h-10 md:flex-none md:px-4"
          disabled={busy || Boolean(editing) || !data}
          onClick={() => validateAll() && save.mutate(false)}
        >
          {save.isPending ? <Loader2 className="mr-1 h-4 w-4 animate-spin" /> : <Save className="mr-1 h-4 w-4" />} Save
        </Button>
      ) : null}
      {canUpdate ? (
        <Button
          type="button"
          variant={editing ? "default" : "outline"}
          className="h-11 flex-1 px-2 md:h-10 md:flex-none md:px-4"
          disabled={busy || !editing}
          onClick={() => validateAll() && update.mutate()}
        >
          {update.isPending ? <Loader2 className="mr-1 h-4 w-4 animate-spin" /> : null} Update
        </Button>
      ) : null}
      {canDelete ? (
        <Button
          type="button"
          variant="outline"
          className="h-11 flex-1 px-2 text-destructive hover:text-destructive md:h-10 md:flex-none md:px-4"
          disabled={busy || !editing}
          onClick={() => setConfirmDelete(true)}
        >
          <Trash2 className="mr-1 h-4 w-4" /> Delete
        </Button>
      ) : null}
    </>
  );

  return (
    <div className="space-y-4 md:space-y-6" ref={topRef}>
      {!embedded ? (
        <div className="space-y-1">
          <p className="text-[11px] font-semibold uppercase tracking-[0.18em] text-primary">Production · Loom</p>
          <h1 className="text-xl font-semibold tracking-tight sm:text-2xl md:text-3xl">Loom Allocation Master</h1>
          <p className="hidden max-w-3xl text-sm text-muted-foreground sm:block">
            Same as ERP Allocation Master — saves to Prod_LoomAlocationMaster; Loom Entry picks the allocation up by date.
          </p>
        </div>
      ) : null}

      <section className="rounded-xl border border-border bg-card p-3 shadow-sm sm:p-4">
        <div className="grid grid-cols-[minmax(0,1fr)_9.5rem] gap-2 md:grid-cols-[minmax(0,22rem)_12rem_auto] md:items-end md:gap-3">
          <div className="space-y-1">
            <Label className="text-xs">Company</Label>
            <SearchableSelect
              options={unitOptions}
              value={unit}
              onChange={(v) => v && setUnit(v)}
              placeholder={unitPlaceholder}
              searchPlaceholder="Search unit…"
              disabled={busy || unitOptions.length <= 1}
            />
          </div>
          <div className="space-y-1">
            <Label className="text-xs" htmlFor="alloc-date">
              Date
            </Label>
            <Input
              id="alloc-date"
              type="date"
              className="h-11 md:h-10"
              value={date}
              min={data?.minDate}
              max={data?.maxDate ?? todayIso()}
              disabled={Boolean(editing) || busy}
              onChange={(e) => e.target.value && setDate(e.target.value)}
            />
          </div>
          <div className="col-span-2 flex gap-2 md:col-span-1">
            <Button type="button" variant="outline" className="h-10 flex-1 text-xs md:flex-none" onClick={() => setShowAllocated(true)}>
              <ListChecks className="mr-1 h-4 w-4" /> Allocated looms
            </Button>
            <Button type="button" variant="outline" className="h-10 flex-1 text-xs md:flex-none" onClick={() => setShowFormulas(true)} disabled={!data}>
              <Grid3x3 className="mr-1 h-4 w-4" /> Show all formula
            </Button>
          </div>
        </div>
      </section>

      <section className="space-y-3">
        <div className="flex items-center justify-between gap-2">
          <h2 className="text-sm font-semibold">
            {editing ? `Editing loom ${editing.loomNo} · from ${fmtDate(editing.allocationDate)}` : `New allocation${lines.length > 1 ? `s (${lines.length})` : ""}`}
          </h2>
          {editing ? (
            <Button type="button" variant="ghost" size="sm" onClick={initialize} disabled={busy}>
              <X className="mr-1 h-4 w-4" /> Cancel edit
            </Button>
          ) : null}
        </div>

        {list.isLoading ? (
          <div className="flex items-center gap-2 rounded-xl border border-border bg-card px-4 py-8 text-sm text-muted-foreground">
            <Loader2 className="h-4 w-4 animate-spin" /> Loading ERP lists…
          </div>
        ) : list.isError ? (
          <div className="rounded-xl border border-border bg-card px-4 py-6 text-sm text-destructive">
            {(list.error as Error)?.message || "Failed to load."}{" "}
            <button type="button" className="underline" onClick={() => void list.refetch()}>
              Retry
            </button>
          </div>
        ) : data && (canCreate || editing) ? (
          <>
            <div className="grid gap-3 xl:grid-cols-2">
              {lines.map((l, i) => (
                <LineCard
                  key={l.key}
                  line={l}
                  index={i}
                  data={data}
                  unit={unit}
                  username={username}
                  editing={Boolean(editing)}
                  error={lineErrors[l.key]}
                  disabled={busy}
                  usedLooms={lines.filter((x) => x.key !== l.key).map((x) => x.loomNo)}
                  onChange={(next) => {
                    setLines((ls) => ls.map((x) => (x.key === l.key ? next : x)));
                    setLineErrors((e) => ({ ...e, [l.key]: "" }));
                  }}
                  onCopyPrevious={
                    i > 0
                      ? () => {
                          const p = lines[i - 1];
                          setLines((ls) =>
                            ls.map((x) =>
                              x.key === l.key
                                ? {
                                    ...x,
                                    reqGsm: p.reqGsm,
                                    color: p.color,
                                    sector: p.sector,
                                    partyName: p.partyName,
                                    poNo: p.poNo,
                                    formulaId: p.formulaId,
                                    mesh: p.mesh,
                                    size: p.size,
                                    warpBobin: p.warpBobin,
                                    weftBobin: p.weftBobin,
                                  }
                                : x,
                            ),
                          );
                        }
                      : undefined
                  }
                  onRemove={lines.length > 1 ? () => setLines((ls) => ls.filter((x) => x.key !== l.key)) : undefined}
                />
              ))}
            </div>
            {!editing ? (
              <Button
                type="button"
                variant="outline"
                className="h-12 w-full border-dashed md:h-10 md:w-auto"
                disabled={busy}
                onClick={() => setLines((ls) => [...ls, emptyLine()])}
              >
                <Plus className="mr-1 h-4 w-4" /> Add loom
              </Button>
            ) : null}
          </>
        ) : (
          <p className="rounded-xl border border-dashed border-border px-4 py-4 text-sm text-muted-foreground">
            You can view allocations only (no CrLoomMaster). {canEditRows ? "Tap an open allocation below to update or delete it." : ""}
          </p>
        )}

        <div className="plant-wide-layout">
          <div className="flex flex-wrap justify-end gap-2 border-t border-border pt-3">{actions}</div>
        </div>
      </section>

      <section className="rounded-xl border border-border bg-card shadow-sm">
        <div className="flex flex-wrap items-center gap-2 border-b border-border p-3">
          <h2 className="mr-auto text-sm font-semibold">
            Allocations {data ? <span className="font-normal text-muted-foreground">· {data.allocations.length}{data.truncated ? "+" : ""}</span> : null}
          </h2>
          <div className="flex rounded-md border border-border p-0.5">
            {[
              { key: true, label: "Open" },
              { key: false, label: "All" },
            ].map((o) => (
              <button
                key={o.label}
                type="button"
                onClick={() => setOpenOnly(o.key)}
                className={cn(
                  "h-9 rounded px-3 text-xs font-medium transition",
                  openOnly === o.key ? "bg-primary text-primary-foreground" : "hover:bg-secondary/60",
                )}
              >
                {o.label}
              </button>
            ))}
          </div>
          <Button type="button" variant="outline" size="icon" className="h-10 w-10" onClick={() => void list.refetch()} aria-label="Refresh">
            <RefreshCw className={cn("h-4 w-4", list.isFetching && "animate-spin")} />
          </Button>
          <div className="relative w-full md:w-72">
            <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
            <Input
              className="h-11 pl-9 md:h-10"
              placeholder="Loom, party, order, formula, FG…"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
          </div>
          {canEditRows ? <p className="w-full text-[11px] text-muted-foreground">Tap an open allocation to load it for Update / Delete.</p> : null}
        </div>

        {!data ? null : rows.length === 0 ? (
          <div className="px-4 py-8 text-sm text-muted-foreground">{search.trim() ? "No allocation matches this search." : "No allocations."}</div>
        ) : (
          <>
            <div className="plant-portrait-cards space-y-2 p-3">
              {rows.map((r) => {
                const tappable = r.isOpen && canEditRows;
                return (
                  <button
                    key={r.srNo}
                    type="button"
                    disabled={!tappable || busy}
                    onClick={() => loadRow(r)}
                    className={cn(
                      "block w-full rounded-xl border bg-background px-3 py-2.5 text-left transition",
                      editing?.srNo === r.srNo ? "border-primary ring-2 ring-primary/20" : "border-border",
                      tappable ? "active:bg-secondary/60" : "cursor-default",
                    )}
                  >
                    <div className="flex items-center gap-2">
                      <span className="text-base font-semibold tabular-nums">Loom {r.loomNo}</span>
                      <StatusBadge open={r.isOpen} />
                      <span className="ml-auto text-[11px] text-muted-foreground">
                        {fmtDate(r.allocationDate)}
                        {r.toDate ? ` → ${fmtDate(r.toDate)}` : ""}
                      </span>
                    </div>
                    <p className="mt-1 truncate text-sm font-medium">
                      {r.formulaName || r.quality}
                      <span className="font-normal text-muted-foreground"> · {fmtNum(r.size)} cm · GSM {fmtNum(r.reqGsm)} · {r.color}</span>
                    </p>
                    <p className="truncate text-xs text-muted-foreground">
                      {r.partyName.trim() || "—"} · {r.poNo.trim() || "—"} · {r.sector}
                    </p>
                  </button>
                );
              })}
            </div>
            <div className="plant-wide-layout overflow-x-auto">
              <table className="w-full min-w-[1100px] border-collapse text-xs">
                <thead>
                  <tr className="bg-secondary/40 text-left">
                    {["Loom", "Status", "Formula", "Mesh", "Size", "GSM", "Colour", "Sector", "Party", "Marketing order", "Warp / Weft", "FG", "Type", "Remarks", "From", "To"].map(
                      (h) => (
                        <th key={h} className="whitespace-nowrap px-2 py-2 font-semibold">
                          {h}
                        </th>
                      ),
                    )}
                  </tr>
                </thead>
                <tbody>
                  {rows.map((r) => {
                    const tappable = r.isOpen && canEditRows;
                    return (
                      <tr
                        key={r.srNo}
                        onClick={() => !busy && loadRow(r)}
                        className={cn(
                          "border-t border-border align-top",
                          !r.isOpen && "text-muted-foreground",
                          tappable && "cursor-pointer hover:bg-secondary/40",
                          editing?.srNo === r.srNo && "bg-primary/10",
                        )}
                      >
                        <td className="px-2 py-1.5 font-semibold tabular-nums">{r.loomNo}</td>
                        <td className="px-2 py-1.5">
                          <StatusBadge open={r.isOpen} />
                        </td>
                        <td className="max-w-[12rem] truncate px-2 py-1.5 font-medium" title={r.quality}>
                          {r.formulaName || "—"}
                        </td>
                        <td className="px-2 py-1.5">{r.mesh}</td>
                        <td className="px-2 py-1.5 tabular-nums">{fmtNum(r.size)}</td>
                        <td className="px-2 py-1.5 tabular-nums">{fmtNum(r.reqGsm)}</td>
                        <td className="max-w-[7rem] truncate px-2 py-1.5">{r.color}</td>
                        <td className="whitespace-nowrap px-2 py-1.5">{r.sector}</td>
                        <td className="max-w-[12rem] truncate px-2 py-1.5" title={r.partyName}>{r.partyName}</td>
                        <td className="max-w-[10rem] truncate px-2 py-1.5" title={r.poNo}>{r.poNo}</td>
                        <td className="whitespace-nowrap px-2 py-1.5">
                          {r.warpBobin} / {r.weftBobin}
                        </td>
                        <td className="max-w-[10rem] truncate px-2 py-1.5" title={r.fgName}>{r.fgItemCode}</td>
                        <td className="whitespace-nowrap px-2 py-1.5">{r.allocationType}</td>
                        <td className="max-w-[10rem] truncate px-2 py-1.5" title={r.remarks}>{r.remarks}</td>
                        <td className="whitespace-nowrap px-2 py-1.5">{fmtDate(r.allocationDate)}</td>
                        <td className="whitespace-nowrap px-2 py-1.5">{r.toDate ? fmtDate(r.toDate) : "—"}</td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </>
        )}
        {data?.truncated ? <p className="px-3 pb-3 text-[11px] text-muted-foreground">Showing the latest 1,500 rows.</p> : null}
      </section>

      {canCreate || canUpdate || canDelete ? (
        <>
          <div className="app-sticky-actions plant-portrait-only fixed inset-x-0 z-20 border-t border-border bg-surface/95 p-3 backdrop-blur">
            <div className="mx-auto flex max-w-7xl gap-2">{actions}</div>
          </div>
          <div className="pb-action plant-portrait-only" aria-hidden />
        </>
      ) : null}

      <Dialog open={confirmLooms !== null} onOpenChange={(o) => !o && !save.isPending && setConfirmLooms(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Already allocated</DialogTitle>
            <DialogDescription>
              Loom no {confirmLooms} is already allocated on or after {fmtDate(date)}. Do you want to update anyway? The latest allocation
              will be closed with To Date {fmtDate(dayBefore(date))}.
            </DialogDescription>
          </DialogHeader>
          <DialogFooter className="gap-2">
            <Button type="button" variant="outline" onClick={() => setConfirmLooms(null)} disabled={save.isPending}>
              No
            </Button>
            <Button type="button" onClick={() => save.mutate(true)} disabled={save.isPending}>
              {save.isPending ? <Loader2 className="mr-1 h-4 w-4 animate-spin" /> : null} Yes, save
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={confirmDelete} onOpenChange={(o) => !o && !remove.isPending && setConfirmDelete(false)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Delete loom {editing?.loomNo} allocation?</DialogTitle>
            <DialogDescription>
              {editing?.formulaName} for {editing?.partyName.trim() || "—"} from {fmtDate(editing?.allocationDate)}. Like ERP, the row is
              removed permanently and the previous allocation stays closed.
            </DialogDescription>
          </DialogHeader>
          <DialogFooter className="gap-2">
            <Button type="button" variant="outline" onClick={() => setConfirmDelete(false)} disabled={remove.isPending}>
              Cancel
            </Button>
            <Button type="button" variant="destructive" onClick={() => remove.mutate()} disabled={remove.isPending}>
              {remove.isPending ? <Loader2 className="mr-1 h-4 w-4 animate-spin" /> : null} Delete
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {showFormulas && data ? <FormulaDialog data={data} onClose={() => setShowFormulas(false)} /> : null}
      {showAllocated ? (
        <AllocatedDialog unit={data?.companyName ?? unit} date={date} username={username} onClose={() => setShowAllocated(false)} />
      ) : null}
    </div>
  );
}

function dayBefore(iso: string) {
  const d = new Date(`${iso}T00:00:00`);
  d.setDate(d.getDate() - 1);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

function StatusBadge({ open }: { open: boolean }) {
  return (
    <span
      className={cn(
        "rounded-md px-2 py-0.5 text-[11px] font-semibold",
        open ? "bg-emerald-500/10 text-emerald-700 dark:text-emerald-400" : "bg-muted text-muted-foreground",
      )}
    >
      {open ? "Open" : "Closed"}
    </span>
  );
}

function LineCard({
  line,
  index,
  data,
  unit,
  username,
  editing,
  error,
  disabled,
  usedLooms,
  onChange,
  onCopyPrevious,
  onRemove,
}: {
  line: Line;
  index: number;
  data: LoomAllocationList;
  unit: string;
  username: string;
  editing: boolean;
  error?: string;
  disabled: boolean;
  usedLooms: string[];
  onChange: (next: Line) => void;
  onCopyPrevious?: () => void;
  onRemove?: () => void;
}) {
  const set = (patch: Partial<Line>) => onChange({ ...line, ...patch });

  const orders = useQuery({
    queryKey: ["loom-allocation-orders", data.companyName, line.partyName, username],
    queryFn: () => listLoomAllocationOrders({ companyName: data.companyName || unit, party: line.partyName, username }),
    enabled: Boolean(line.partyName),
    staleTime: 5 * 60_000,
  });

  const openLoom = useMemo(
    () => (line.loomNo ? data.allocations.find((a) => a.isOpen && String(a.loomNo) === line.loomNo) : undefined),
    [data.allocations, line.loomNo],
  );

  const loomOptions = useMemo(
    () =>
      data.looms
        .filter((n) => !usedLooms.includes(String(n)))
        .map((n) => {
          const a = data.allocations.find((x) => x.isOpen && x.loomNo === n);
          return { value: String(n), label: a ? `${n} · ${a.formulaName || a.quality}` : String(n) };
        }),
    [data.looms, data.allocations, usedLooms],
  );
  const formulaOptions = useMemo(() => {
    const opts = data.formulas.map((f) => ({ value: String(f.formulaId), label: `${f.formulaName} · ${f.description}` }));
    if (line.formulaId && !opts.some((o) => o.value === line.formulaId)) opts.unshift({ value: line.formulaId, label: `#${line.formulaId} (inactive)` });
    return opts;
  }, [data.formulas, line.formulaId]);
  const colorOptions = useMemo(() => stringOptions(data.colors, line.color), [data.colors, line.color]);
  const sectorOptions = useMemo(() => stringOptions(data.sectors, line.sector), [data.sectors, line.sector]);
  const partyOptions = useMemo(() => stringOptions(data.parties, line.partyName), [data.parties, line.partyName]);
  const orderOptions = useMemo(() => stringOptions(orders.data ?? [], line.poNo), [orders.data, line.poNo]);
  const typeOptions = useMemo(() => stringOptions(data.allocationTypes, line.allocationType), [data.allocationTypes, line.allocationType]);
  const warpOptions = useMemo(() => itemOptions(data.bobbins, line.warpBobin), [data.bobbins, line.warpBobin]);
  const weftOptions = useMemo(() => itemOptions(data.bobbins, line.weftBobin), [data.bobbins, line.weftBobin]);
  const fgOptions = useMemo(() => itemOptions(data.fgItems, line.fgItemCode), [data.fgItems, line.fgItemCode]);
  const condWarpOptions = useMemo(() => itemOptions(data.conductiveYarns, line.condWarp), [data.conductiveYarns, line.condWarp]);
  const condWeftOptions = useMemo(() => itemOptions(data.conductiveYarns, line.condWeft), [data.conductiveYarns, line.condWeft]);
  const monoOptions = useMemo(() => itemOptions(data.monoYarns, line.monoYarn), [data.monoYarns, line.monoYarn]);

  return (
    <article className={cn("rounded-xl border bg-card p-3 shadow-sm", error ? "border-destructive/60" : "border-border")}>
      <div className="mb-2 flex items-center gap-2">
        <span className="flex h-7 w-7 items-center justify-center rounded-full bg-primary/10 text-xs font-semibold text-primary">{index + 1}</span>
        <span className="text-sm font-semibold">{line.loomNo ? `Loom ${line.loomNo}` : "Choose loom"}</span>
        <div className="ml-auto flex gap-1">
          {onCopyPrevious ? (
            <Button type="button" variant="ghost" size="sm" className="h-9 px-2 text-xs" onClick={onCopyPrevious} disabled={disabled}>
              <Copy className="mr-1 h-3.5 w-3.5" /> Copy previous
            </Button>
          ) : null}
          {onRemove ? (
            <Button type="button" variant="ghost" size="icon" className="h-9 w-9" onClick={onRemove} disabled={disabled} aria-label="Remove loom">
              <X className="h-4 w-4" />
            </Button>
          ) : null}
        </div>
      </div>

      <div className="grid grid-cols-2 gap-x-2 gap-y-2.5 md:grid-cols-4">
        <F label="Loom no">
          <SearchableSelect
            options={loomOptions}
            value={line.loomNo}
            onChange={(v) => set({ loomNo: v })}
            placeholder="Loom"
            searchPlaceholder="Search loom…"
            disabled={disabled || editing}
          />
        </F>
        <F label="Req. GSM">
          <Input
            inputMode="decimal"
            className="h-11 md:h-10"
            value={line.reqGsm}
            onChange={(e) => set({ reqGsm: e.target.value.replace(/[^\d.]/g, "") })}
            disabled={disabled}
            placeholder="GSM"
          />
        </F>
        {openLoom && !editing ? (
          <p className="col-span-2 rounded-md bg-amber-500/10 px-2 py-1.5 text-[11px] text-amber-800 dark:text-amber-300 md:col-span-4">
            Running {openLoom.formulaName || openLoom.quality} since {fmtDate(openLoom.allocationDate)} — saving closes it.
          </p>
        ) : null}
        <F label="Formula" wide>
          <SearchableSelect
            options={formulaOptions}
            value={line.formulaId}
            onChange={(v) => {
              const f = data.formulas.find((x) => String(x.formulaId) === v);
              set({ formulaId: v, size: f ? String(f.size) : "", mesh: f?.mesh ?? "" });
            }}
            placeholder="Choose formula"
            searchPlaceholder="Search formula…"
            disabled={disabled}
          />
        </F>
        <F label="Mesh">
          <Input className="h-11 bg-muted/40 md:h-10" value={line.mesh} readOnly tabIndex={-1} placeholder="From formula" />
        </F>
        <F label="Size (cm)">
          <Input
            inputMode="decimal"
            className="h-11 md:h-10"
            value={line.size}
            onChange={(e) => set({ size: e.target.value.replace(/[^\d.]/g, "") })}
            disabled={disabled}
            placeholder="From formula"
          />
        </F>
        <F label="Colour">
          <SearchableSelect options={colorOptions} value={line.color} onChange={(v) => set({ color: v })} placeholder="Colour" disabled={disabled} />
        </F>
        <F label="Sector">
          <SearchableSelect
            options={sectorOptions}
            value={line.sector}
            onChange={(v) => set({ sector: v, fgItemCode: FIBC_SECTORS.includes(v) ? FIBC_FG : "" })}
            placeholder="Sector"
            disabled={disabled}
          />
        </F>
        <F label="Party" wide>
          <SearchableSelect
            options={partyOptions}
            value={line.partyName}
            onChange={(v) => set({ partyName: v, poNo: "" })}
            placeholder="Party name"
            searchPlaceholder="Search party…"
            disabled={disabled}
          />
        </F>
        <F label="Marketing order" wide>
          <SearchableSelect
            options={orderOptions}
            value={line.poNo}
            onChange={(v) => set({ poNo: v })}
            placeholder={!line.partyName ? "Choose party first" : orders.isFetching ? "Loading orders…" : "Order no"}
            searchPlaceholder="Search order…"
            disabled={disabled || !line.partyName}
          />
        </F>
        <F label="Warp bobbin">
          <SearchableSelect options={warpOptions} value={line.warpBobin} onChange={(v) => set({ warpBobin: v })} placeholder="Warp" disabled={disabled} />
        </F>
        <F label="Weft bobbin">
          <SearchableSelect options={weftOptions} value={line.weftBobin} onChange={(v) => set({ weftBobin: v })} placeholder="Weft" disabled={disabled} />
        </F>
        {data.isKpWoven ? (
          <>
            <F label="Vent">
              <Input
                inputMode="decimal"
                className="h-11 md:h-10"
                value={line.vent}
                onChange={(e) => set({ vent: e.target.value.replace(/[^\d.]/g, "") })}
                disabled={disabled}
              />
            </F>
            <F label="Conductive DNR">
              <Input
                inputMode="numeric"
                className="h-11 md:h-10"
                value={line.condDnr}
                onChange={(e) => set({ condDnr: e.target.value.replace(/\D/g, "") })}
                disabled={disabled}
              />
            </F>
            <F label="Cond. yarn warp">
              <SearchableSelect options={condWarpOptions} value={line.condWarp} onChange={(v) => set({ condWarp: v })} placeholder="Choose" disabled={disabled} />
            </F>
            <F label="Cond. yarn weft">
              <SearchableSelect options={condWeftOptions} value={line.condWeft} onChange={(v) => set({ condWeft: v })} placeholder="Choose" disabled={disabled} />
            </F>
            <F label="Mono. yarn" wide>
              <SearchableSelect options={monoOptions} value={line.monoYarn} onChange={(v) => set({ monoYarn: v })} placeholder="Choose" disabled={disabled} />
            </F>
          </>
        ) : null}
        <F label="Allocation type">
          <SearchableSelect
            options={typeOptions}
            value={line.allocationType}
            onChange={(v) => set({ allocationType: v })}
            placeholder="None"
            emptyOptionLabel="None"
            disabled={disabled}
          />
        </F>
        <F label="FG item">
          <SearchableSelect options={fgOptions} value={line.fgItemCode} onChange={(v) => set({ fgItemCode: v })} placeholder="FG code" disabled={disabled} />
        </F>
        <F label="Remarks" wide>
          <Input className="h-11 md:h-10" value={line.remarks} maxLength={250} onChange={(e) => set({ remarks: e.target.value })} disabled={disabled} />
        </F>
      </div>
      {error ? <p className="mt-2 text-xs text-destructive">{error}</p> : null}
    </article>
  );
}

function F({ label, wide, children }: { label: string; wide?: boolean; children: React.ReactNode }) {
  return (
    <div className={cn("min-w-0 space-y-1", wide && "col-span-2")}>
      <Label className="text-[11px] text-muted-foreground">{label}</Label>
      {children}
    </div>
  );
}

function FormulaDialog({ data, onClose }: { data: LoomAllocationList; onClose: () => void }) {
  const [q, setQ] = useState("");
  const rows = useMemo(() => {
    const s = q.trim().toLowerCase();
    return s ? data.formulas.filter((f) => `${f.formulaName} ${f.description}`.toLowerCase().includes(s)) : data.formulas;
  }, [data.formulas, q]);
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="flex max-h-[92dvh] max-w-3xl flex-col">
        <DialogHeader>
          <DialogTitle>All formulas · {data.formulas.length}</DialogTitle>
          <DialogDescription>Active Prod_LoomFormulaMaster formulas for {data.companyName.trim()}.</DialogDescription>
        </DialogHeader>
        <Input className="h-11 md:h-10" placeholder="Search formula, material, DNR, mesh…" value={q} onChange={(e) => setQ(e.target.value)} />
        <div className="min-h-0 flex-1 space-y-1.5 overflow-y-auto">
          {rows.map((f) => (
            <div key={f.formulaId} className="rounded-lg border border-border px-3 py-2">
              <p className="text-sm font-medium">{f.formulaName}</p>
              <p className="text-xs text-muted-foreground">{f.description}</p>
            </div>
          ))}
          {rows.length === 0 ? <p className="py-6 text-center text-sm text-muted-foreground">No formula matches.</p> : null}
        </div>
      </DialogContent>
    </Dialog>
  );
}

function AllocatedDialog({ unit, date, username, onClose }: { unit: string; date: string; username: string; onClose: () => void }) {
  const [q, setQ] = useState("");
  const allocated = useQuery({
    queryKey: ["loom-allocated-on", unit, date, username],
    queryFn: () => listAllocatedOn({ companyName: unit, date, username }),
  });
  const rows = useMemo(() => {
    const s = q.trim().toLowerCase();
    const all = allocated.data ?? [];
    if (!s) return all;
    return all.filter((r) =>
      [String(r.LoomNo), r.FormulaName, r.PartyName, r.PONO, r.Color, r.Sector].some((v) => (v ?? "").toLowerCase().includes(s)),
    );
  }, [allocated.data, q]);
  return (
    <Dialog open onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="flex max-h-[92dvh] max-w-3xl flex-col">
        <DialogHeader>
          <DialogTitle>Allocated formula to loom · {fmtDate(date)}</DialogTitle>
          <DialogDescription>ERP "View Allocated Formula To Loom" for {unit.trim()}.</DialogDescription>
        </DialogHeader>
        <Input className="h-11 md:h-10" placeholder="Search loom, formula, party…" value={q} onChange={(e) => setQ(e.target.value)} />
        <div className="min-h-0 flex-1 space-y-1.5 overflow-y-auto">
          {allocated.isLoading ? (
            <div className="flex items-center gap-2 py-6 text-sm text-muted-foreground">
              <Loader2 className="h-4 w-4 animate-spin" /> Loading…
            </div>
          ) : allocated.isError ? (
            <p className="py-6 text-sm text-destructive">{(allocated.error as Error).message}</p>
          ) : (
            rows.map((r) => (
              <div key={`${r.LoomNo}-${r.AllocationDate}`} className="rounded-lg border border-border px-3 py-2">
                <div className="flex items-center gap-2">
                  <span className="font-semibold tabular-nums">Loom {r.LoomNo}</span>
                  <span className="truncate text-sm">{r.FormulaName}</span>
                  <span className="ml-auto text-[11px] text-muted-foreground">from {fmtDate(r.AllocationDate)}</span>
                </div>
                <p className="text-xs text-muted-foreground">
                  {r.Material} {fmtNum(r.Size)} {r.Type} · DNR {fmtNum(r.WarpDNR)} X {fmtNum(r.WeftDNR)} · Mesh {fmtNum(r.WarpMesh)}X{fmtNum(r.WeftMesh)} · GSM{" "}
                  {fmtNum(r.ReqGSM)} · {r.Color}
                </p>
                <p className="truncate text-xs text-muted-foreground">
                  {(r.PartyName ?? "").trim() || "—"} · {r.PONO} · {r.Sector}
                  {r.AllocationType ? ` · ${r.AllocationType}` : ""}
                </p>
              </div>
            ))
          )}
          {allocated.data && rows.length === 0 ? <p className="py-6 text-center text-sm text-muted-foreground">No looms allocated on this date.</p> : null}
        </div>
      </DialogContent>
    </Dialog>
  );
}
