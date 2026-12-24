import { useCallback, useEffect, useMemo, useState } from "react";
import { ChevronDown, CopyPlus, Loader2, Pencil, Plus, Search, ShieldAlert } from "lucide-react";
import { toast } from "sonner";
import { useAuth } from "@/lib/auth-context";
import { useDebounce } from "@/hooks/useDebounce";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Checkbox } from "@/components/ui/checkbox";
import { Switch } from "@/components/ui/switch";
import { Label } from "@/components/ui/label";
import { Badge } from "@/components/ui/badge";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Collapsible, CollapsibleContent, CollapsibleTrigger } from "@/components/ui/collapsible";
import {
  MASTER_COMPANY,
  copyLedgers,
  getCopyLedgerList,
  getCopyLedgerSetup,
  type CopyLedgerList,
  type CopyLedgerRow,
  type CopyLedgerSetup,
} from "@/lib/copy-ledger-api";
import {
  AddLedgerDialog,
  type AddLedgerCopyTarget,
  type EditLedgerTarget,
} from "./AddLedgerDialog";

const DESKTOP_PAGE = 300;
const MOBILE_PAGE = 60;

export function CopyLedgerPanel() {
  const { user } = useAuth();
  const username = user?.username?.trim() ?? "";

  const [setup, setSetup] = useState<CopyLedgerSetup | null>(null);
  const [setupError, setSetupError] = useState<string | null>(null);
  const [fromCompany, setFromCompany] = useState(MASTER_COMPANY);
  const [toCompany, setToCompany] = useState("");
  const [copyToAll, setCopyToAll] = useState(false);
  const [commonIncExp, setCommonIncExp] = useState(false);
  const [search, setSearch] = useState("");
  const debouncedSearch = useDebounce(search.trim(), 350);

  const [list, setList] = useState<CopyLedgerList | null>(null);
  const [loading, setLoading] = useState(false);
  const [listError, setListError] = useState<string | null>(null);
  const [selected, setSelected] = useState<Set<number>>(() => new Set());
  const [visible, setVisible] = useState(DESKTOP_PAGE);
  const [mobileVisible, setMobileVisible] = useState(MOBILE_PAGE);
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [copying, setCopying] = useState(false);
  const [reloadKey, setReloadKey] = useState(0);
  const [addOpen, setAddOpen] = useState(false);
  const [editOpen, setEditOpen] = useState(false);
  const [editTarget, setEditTarget] = useState<EditLedgerTarget | null>(null);

  useEffect(() => {
    if (!username) return;
    const ctrl = new AbortController();
    getCopyLedgerSetup(username, ctrl.signal)
      .then((s) => {
        setSetup(s);
        setSetupError(null);
      })
      .catch((e: unknown) => {
        if (!ctrl.signal.aborted) setSetupError(e instanceof Error ? e.message : "Could not load companies.");
      });
    return () => ctrl.abort();
  }, [username]);

  const canView = Boolean(setup?.canDisplay || setup?.canCreate || setup?.canUpdate);
  const canEdit = Boolean(setup?.canUpdate);
  const targetForList = copyToAll ? "" : toCompany;

  useEffect(() => {
    if (!username || !canView) return;
    const ctrl = new AbortController();
    setLoading(true);
    setListError(null);
    getCopyLedgerList(
      { fromCompany, toCompany: targetForList, commonIncExp, search: debouncedSearch, username },
      ctrl.signal,
    )
      .then((data) => {
        setList(data);
        setVisible(DESKTOP_PAGE);
        setMobileVisible(MOBILE_PAGE);
      })
      .catch((e: unknown) => {
        if (!ctrl.signal.aborted) setListError(e instanceof Error ? e.message : "Could not load ledgers.");
      })
      .finally(() => {
        if (!ctrl.signal.aborted) setLoading(false);
      });
    return () => ctrl.abort();
  }, [username, canView, fromCompany, targetForList, commonIncExp, debouncedSearch, reloadKey]);

  useEffect(() => {
    setSelected(new Set());
  }, [fromCompany, targetForList, commonIncExp]);

  const companies = useMemo(() => setup?.companies ?? [], [setup]);
  const targetCompanies = useMemo(
    () => companies.filter((c) => !c.isMaster && c.name !== fromCompany),
    [companies, fromCompany],
  );

  useEffect(() => {
    if (toCompany && toCompany === fromCompany) setToCompany("");
  }, [fromCompany, toCompany]);

  const rows = list?.ledgers ?? [];
  const selectableRows = useMemo(
    () => rows.filter((r) => copyToAll || !r.existsInTarget),
    [rows, copyToAll],
  );
  const existingCount = useMemo(() => rows.filter((r) => r.existsInTarget).length, [rows]);

  const targetLedgers = useMemo(() => {
    const all = list?.targetLedgers ?? [];
    const q = debouncedSearch.toLowerCase();
    return q ? all.filter((t) => t.ledgerName.toLowerCase().includes(q)) : all;
  }, [list, debouncedSearch]);

  const isSelectable = useCallback((r: CopyLedgerRow) => copyToAll || !r.existsInTarget, [copyToAll]);

  const toggle = useCallback((srNo: number) => {
    setSelected((prev) => {
      const next = new Set(prev);
      if (next.has(srNo)) next.delete(srNo);
      else next.add(srNo);
      return next;
    });
  }, []);

  const selectAll = () => setSelected(new Set(selectableRows.map((r) => r.srNo)));
  const clearSelection = () => setSelected(new Set());

  const selectedCount = selected.size;
  const hasTarget = copyToAll || toCompany.length > 0;
  const canCopy = Boolean(setup?.canCreate) && hasTarget && selectedCount > 0 && !copying;
  const targetLabel = copyToAll ? `all ${targetCompanies.length} companies` : toCompany;

  const addCopyTarget = useMemo<AddLedgerCopyTarget | null>(() => {
    if (copyToAll) {
      const count = companies.filter((c) => !c.isMaster).length;
      return { label: `all ${count} companies`, companies: [], all: true };
    }
    return toCompany ? { label: toCompany, companies: [toCompany], all: false } : null;
  }, [copyToAll, toCompany, companies]);

  const openEdit = useCallback(
    (r: CopyLedgerRow) => {
      if (!canEdit) return;
      const company = companies.find((c) => c.name === fromCompany);
      setEditTarget({
        companyId: company && !company.isMaster ? company.companyId : 0,
        companyName: fromCompany,
        srno: r.srNo,
      });
      setEditOpen(true);
    },
    [canEdit, companies, fromCompany],
  );

  const runCopy = async () => {
    if (!canCopy) return;
    setCopying(true);
    try {
      const res = await copyLedgers({
        username,
        fromCompany,
        toCompany: copyToAll ? null : toCompany,
        copyToAll,
        srNos: Array.from(selected),
      });
      if (res.copiedCount > 0) toast.success(res.message);
      else toast.info(res.message);
      setSelected(new Set());
      setReloadKey((k) => k + 1);
    } catch (e) {
      toast.error(e instanceof Error ? e.message : "Copy failed.");
    } finally {
      setCopying(false);
      setConfirmOpen(false);
    }
  };

  if (setupError) {
    return <Notice title="Could not load Copy Ledger" message={setupError} />;
  }
  if (!setup) {
    return (
      <div className="flex items-center gap-2 py-10 text-sm text-muted-foreground">
        <Loader2 className="h-4 w-4 animate-spin" /> Checking ERP ledger rights…
      </div>
    );
  }
  if (!canView) {
    return (
      <Notice
        title="No access to Copy Ledger"
        message="This login has no ERP Ledger Master right (LedgerMasterDisplay / LedgerMasterCreat). Ask IT to grant the same right used in ERP."
      />
    );
  }

  const shownRows = rows.slice(0, visible);

  return (
    <div className="space-y-4">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <p className="text-xs text-muted-foreground md:text-sm">
          Bulk copy ledgers from Master Company (or any company) into other companies. Ledgers already present
          in the target company are skipped.
        </p>
        {setup.canCreate && (
          <Button type="button" className="h-11 w-full shrink-0 sm:h-10 sm:w-auto" onClick={() => setAddOpen(true)}>
            <Plus className="mr-1.5 h-4 w-4" />
            Add Ledger
          </Button>
        )}
      </div>

      {!setup.canCreate && (
        <div className="flex items-start gap-2 rounded-lg border border-amber-500/40 bg-amber-500/10 p-3 text-xs text-amber-800 dark:text-amber-200">
          <ShieldAlert className="mt-0.5 h-4 w-4 shrink-0" />
          {canEdit
            ? "Edit only — copying and adding ledgers need the ERP right LedgerMasterCreat."
            : "View only — copying needs the ERP right LedgerMasterCreat."}
        </div>
      )}

      <section className="rounded-xl border border-border bg-surface p-3 md:p-4">
        <div className="grid gap-3 md:grid-cols-2 lg:grid-cols-[1fr_1fr_1fr]">
          <div className="space-y-1.5">
            <Label className="text-xs">Copy Ledger From</Label>
            <Select value={fromCompany} onValueChange={setFromCompany}>
              <SelectTrigger className="h-10">
                <SelectValue placeholder="Select company" />
              </SelectTrigger>
              <SelectContent className="max-h-80">
                {companies.map((c) => (
                  <SelectItem key={`f-${c.name}`} value={c.name}>
                    {c.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          <div className="space-y-1.5">
            <div className="flex items-center justify-between">
              <Label className="text-xs">Copy To</Label>
              <label className="flex items-center gap-1.5 text-xs text-muted-foreground">
                <Switch checked={copyToAll} onCheckedChange={setCopyToAll} aria-label="Copy to all companies" />
                All
              </label>
            </div>
            <Select value={toCompany} onValueChange={setToCompany} disabled={copyToAll}>
              <SelectTrigger className="h-10">
                <SelectValue placeholder={copyToAll ? `All companies (${targetCompanies.length})` : "Select company"} />
              </SelectTrigger>
              <SelectContent className="max-h-80">
                {targetCompanies.map((c) => (
                  <SelectItem key={`t-${c.name}`} value={c.name}>
                    {c.name}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>

          <div className="space-y-1.5 md:col-span-2 lg:col-span-1">
            <Label htmlFor="copy-ledger-search" className="text-xs">
              Filter by Ledger Name
            </Label>
            <div className="relative">
              <Search className="pointer-events-none absolute left-2.5 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                id="copy-ledger-search"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="Search ledger…"
                className="h-10 pl-8"
                inputMode="search"
              />
            </div>
          </div>
        </div>

        <div className="mt-3 flex flex-wrap items-center gap-x-4 gap-y-2">
          <label className="flex items-center gap-2 text-sm">
            <Switch checked={commonIncExp} onCheckedChange={setCommonIncExp} />
            Common Inc./Exp. Ledger List
          </label>
          <div className="ml-auto flex items-center gap-2">
            <Button type="button" variant="outline" size="sm" onClick={selectAll} disabled={!selectableRows.length}>
              Select all
            </Button>
            <Button type="button" variant="ghost" size="sm" onClick={clearSelection} disabled={!selectedCount}>
              Clear
            </Button>
            <Button
              type="button"
              size="sm"
              className="hidden md:inline-flex"
              disabled={!canCopy}
              onClick={() => setConfirmOpen(true)}
            >
              <CopyPlus className="mr-1.5 h-4 w-4" />
              Create Ledger For Selected ({selectedCount})
            </Button>
          </div>
        </div>
      </section>

      <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
        {loading ? (
          <span className="flex items-center gap-1.5">
            <Loader2 className="h-3.5 w-3.5 animate-spin" /> Loading ledgers…
          </span>
        ) : (
          <span>
            {list?.truncated
              ? `Showing first ${rows.length} of ${list.totalCount} — filter by name to narrow down`
              : `${rows.length} ledger${rows.length === 1 ? "" : "s"}`}
          </span>
        )}
        {selectedCount > 0 && <Badge variant="secondary">{selectedCount} selected</Badge>}
        {!copyToAll && toCompany && existingCount > 0 && (
          <Badge variant="outline">{existingCount} already in target</Badge>
        )}
      </div>

      {listError && <Notice title="Could not load ledgers" message={listError} />}

      {/* Desktop: FrmCopyLedger split view */}
      <div className="hidden gap-4 md:grid lg:grid-cols-[minmax(0,1fr)_380px]">
        <section className="min-w-0 rounded-xl border border-border bg-surface">
          <div className="flex items-center justify-between gap-3 border-b border-border px-3 py-2 text-sm font-medium">
            <span className="truncate">List of ledgers of selected company for copy</span>
            {canEdit && (
              <span className="flex shrink-0 items-center gap-1 text-xs font-normal text-muted-foreground">
                <Pencil className="h-3 w-3" aria-hidden />
                Double-click a ledger to edit
              </span>
            )}
          </div>
          <div className="max-h-[62vh] overflow-auto">
            <table className="w-full min-w-[960px] text-sm">
              <thead className="sticky top-0 z-10 bg-muted/90 text-left text-xs text-muted-foreground backdrop-blur">
                <tr>
                  <th className="w-10 px-3 py-2">
                    <Checkbox
                      aria-label="Select all"
                      checked={
                        selectableRows.length > 0 && selectedCount === selectableRows.length
                          ? true
                          : selectedCount > 0
                            ? "indeterminate"
                            : false
                      }
                      onCheckedChange={(v) => (v ? selectAll() : clearSelection())}
                    />
                  </th>
                  <th className="px-2 py-2">Company</th>
                  <th className="px-2 py-2">Ledger Name</th>
                  <th className="px-2 py-2">Group Name</th>
                  <th className="px-2 py-2">GSTIN</th>
                  <th className="px-2 py-2">Category</th>
                  <th className="px-2 py-2">Main Category</th>
                  <th className="px-2 py-2">Rep. Name</th>
                  <th className="px-2 py-2 text-right">Sr No</th>
                  {canEdit && (
                    <th className="w-12 px-2 py-2">
                      <span className="sr-only">Edit</span>
                    </th>
                  )}
                </tr>
              </thead>
              <tbody>
                {shownRows.map((r) => {
                  const disabled = !isSelectable(r);
                  const isSel = selected.has(r.srNo);
                  return (
                    <tr
                      key={r.srNo}
                      className={cn(
                        "group border-t border-border/60",
                        disabled ? "opacity-55" : "cursor-pointer hover:bg-muted/50",
                        disabled && canEdit && "hover:bg-muted/30",
                        isSel && "bg-primary/10",
                      )}
                      onClick={() => !disabled && toggle(r.srNo)}
                      onMouseDown={canEdit ? (e) => e.detail > 1 && e.preventDefault() : undefined}
                      onDoubleClick={canEdit ? () => openEdit(r) : undefined}
                      title={canEdit ? "Double-click to edit" : undefined}
                    >
                      <td
                        className="px-3 py-1.5"
                        onClick={(e) => e.stopPropagation()}
                        onDoubleClick={(e) => e.stopPropagation()}
                      >
                        <Checkbox
                          checked={isSel}
                          disabled={disabled}
                          onCheckedChange={() => toggle(r.srNo)}
                          aria-label={`Select ${r.ledgerName}`}
                        />
                      </td>
                      <td className="max-w-[140px] truncate px-2 py-1.5 text-muted-foreground">{r.companyName}</td>
                      <td className="px-2 py-1.5 font-medium">
                        <span className="flex items-center gap-2">
                          {r.ledgerName}
                          {r.existsInTarget && !copyToAll && (
                            <Badge variant="outline" className="px-1.5 py-0 text-[10px]">
                              Exists
                            </Badge>
                          )}
                        </span>
                      </td>
                      <td className="px-2 py-1.5">{r.groupName}</td>
                      <td className="px-2 py-1.5 font-mono text-xs">{r.gstin}</td>
                      <td className="px-2 py-1.5">{r.category}</td>
                      <td className="px-2 py-1.5">{r.mainCategory}</td>
                      <td className="px-2 py-1.5">{r.repName}</td>
                      <td className="px-2 py-1.5 text-right tabular-nums">{r.srNo}</td>
                      {canEdit && (
                        <td
                          className="px-2 py-1 text-right"
                          onClick={(e) => e.stopPropagation()}
                          onDoubleClick={(e) => e.stopPropagation()}
                        >
                          <Button
                            type="button"
                            variant="ghost"
                            size="icon"
                            className="h-7 w-7 text-muted-foreground opacity-60 transition-opacity hover:text-foreground group-hover:opacity-100 focus-visible:opacity-100"
                            onClick={() => openEdit(r)}
                            aria-label={`Edit ${r.ledgerName}`}
                            title="Edit ledger"
                          >
                            <Pencil className="h-3.5 w-3.5" />
                          </Button>
                        </td>
                      )}
                    </tr>
                  );
                })}
                {!loading && rows.length === 0 && (
                  <tr>
                    <td
                      colSpan={canEdit ? 10 : 9}
                      className="px-3 py-8 text-center text-muted-foreground"
                    >
                      No ledgers found.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
            {rows.length > visible && (
              <div className="p-3 text-center">
                <Button variant="outline" size="sm" onClick={() => setVisible((v) => v + DESKTOP_PAGE)}>
                  Show more ({rows.length - visible} left)
                </Button>
              </div>
            )}
          </div>
        </section>

        <section className="min-w-0 rounded-xl border border-border bg-surface">
          <div className="border-b border-border px-3 py-2 text-sm font-medium">
            Copy To Selected Company
            {!copyToAll && toCompany && (
              <span className="ml-1 font-normal text-muted-foreground">({targetLedgers.length})</span>
            )}
          </div>
          <TargetLedgerList
            copyToAll={copyToAll}
            toCompany={toCompany}
            rows={targetLedgers}
            className="max-h-[62vh]"
          />
        </section>
      </div>

      {/* Mobile: stacked cards */}
      <div className="space-y-2 md:hidden">
        {!copyToAll && toCompany && (
          <Collapsible className="rounded-xl border border-border bg-surface">
            <CollapsibleTrigger className="group flex w-full items-center justify-between px-3 py-2.5 text-sm font-medium">
              <span className="truncate">
                Already in {toCompany} ({targetLedgers.length})
              </span>
              <ChevronDown className="h-4 w-4 shrink-0 transition-transform group-data-[state=open]:rotate-180" />
            </CollapsibleTrigger>
            <CollapsibleContent>
              <TargetLedgerList copyToAll={false} toCompany={toCompany} rows={targetLedgers} className="max-h-72 border-t border-border" />
            </CollapsibleContent>
          </Collapsible>
        )}

        {rows.slice(0, mobileVisible).map((r) => (
          <MobileLedgerCard
            key={r.srNo}
            row={r}
            checked={selected.has(r.srNo)}
            disabled={!isSelectable(r)}
            showExists={!copyToAll && r.existsInTarget}
            onToggle={toggle}
            onEdit={canEdit ? openEdit : undefined}
          />
        ))}
        {!loading && rows.length === 0 && (
          <p className="py-8 text-center text-sm text-muted-foreground">No ledgers found.</p>
        )}
        {rows.length > mobileVisible && (
          <Button variant="outline" className="w-full" onClick={() => setMobileVisible((v) => v + MOBILE_PAGE)}>
            Show more ({rows.length - mobileVisible} left)
          </Button>
        )}
        <div className="pb-action" aria-hidden />
      </div>

      <div className="app-sticky-actions fixed inset-x-0 z-20 border-t border-border bg-surface/95 p-3 backdrop-blur md:hidden">
        <Button
          type="button"
          className="h-11 w-full"
          disabled={!canCopy}
          onClick={() => setConfirmOpen(true)}
        >
          {copying ? <Loader2 className="mr-1.5 h-4 w-4 animate-spin" /> : <CopyPlus className="mr-1.5 h-4 w-4" />}
          Create Ledger For Selected ({selectedCount})
        </Button>
        {!hasTarget && selectedCount > 0 && (
          <p className="mt-1.5 text-center text-[11px] text-muted-foreground">Pick a Copy To company or turn on All.</p>
        )}
      </div>

      <AlertDialog open={confirmOpen} onOpenChange={(o) => !copying && setConfirmOpen(o)}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Create {selectedCount} ledger(s)?</AlertDialogTitle>
            <AlertDialogDescription>
              Copy {selectedCount} selected ledger(s) from <b>{fromCompany}</b> to <b>{targetLabel || "—"}</b>.
              Ledgers that already exist there are skipped. Opening balance is set to 0.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel disabled={copying}>Cancel</AlertDialogCancel>
            <AlertDialogAction
              disabled={copying}
              onClick={(e) => {
                e.preventDefault();
                void runCopy();
              }}
            >
              {copying && <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />}
              Create ledgers
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>

      {setup.canCreate && (
        <AddLedgerDialog
          open={addOpen}
          onOpenChange={setAddOpen}
          username={username}
          copyTarget={addCopyTarget}
          onCreated={() => setReloadKey((k) => k + 1)}
        />
      )}

      {canEdit && (
        <AddLedgerDialog
          mode="edit"
          open={editOpen}
          onOpenChange={setEditOpen}
          username={username}
          editTarget={editTarget}
          canRename={setup.canRename}
          onUpdated={() => setReloadKey((k) => k + 1)}
        />
      )}
    </div>
  );
}

function MobileLedgerCard({
  row,
  checked,
  disabled,
  showExists,
  onToggle,
  onEdit,
}: {
  row: CopyLedgerRow;
  checked: boolean;
  disabled: boolean;
  showExists: boolean;
  onToggle: (srNo: number) => void;
  onEdit?: (row: CopyLedgerRow) => void;
}) {
  return (
    <div
      className={cn(
        "rounded-xl border border-border bg-surface",
        checked && "border-primary/60 bg-primary/5",
      )}
    >
      <label
        className={cn("flex gap-3 rounded-xl p-3 active:bg-muted/60", disabled && "opacity-60")}
      >
        <Checkbox
          className="mt-0.5 h-5 w-5"
          checked={checked}
          disabled={disabled}
          onCheckedChange={() => onToggle(row.srNo)}
          aria-label={`Select ${row.ledgerName}`}
        />
        <div className="min-w-0 flex-1">
          <div className="flex items-start justify-between gap-2">
            <span className="text-sm font-medium leading-snug">{row.ledgerName}</span>
            {showExists ? (
              <Badge variant="outline" className="shrink-0 px-1.5 py-0 text-[10px]">
                Exists
              </Badge>
            ) : (
              <span className="shrink-0 text-[11px] tabular-nums text-muted-foreground">
                #{row.srNo}
              </span>
            )}
          </div>
          <div className="mt-1 text-xs text-muted-foreground">{row.groupName || "—"}</div>
          <div className="mt-1.5 flex flex-wrap gap-x-3 gap-y-0.5 text-[11px] text-muted-foreground">
            {row.category && <span>{row.category}</span>}
            {row.mainCategory && <span>{row.mainCategory}</span>}
            {row.gstin && row.gstin !== "N.A." && <span className="font-mono">{row.gstin}</span>}
            {row.repName && row.repName !== "." && <span>Rep: {row.repName}</span>}
          </div>
        </div>
      </label>
      {onEdit && (
        <div className="flex justify-end border-t border-border/60 px-3 py-2">
          <Button
            type="button"
            variant="outline"
            className="h-10 min-w-[6.5rem]"
            onClick={() => onEdit(row)}
            aria-label={`Edit ${row.ledgerName}`}
          >
            <Pencil className="mr-1.5 h-4 w-4" />
            Edit
          </Button>
        </div>
      )}
    </div>
  );
}

function TargetLedgerList({
  copyToAll,
  toCompany,
  rows,
  className,
}: {
  copyToAll: boolean;
  toCompany: string;
  rows: { ledgerName: string; groupName: string }[];
  className?: string;
}) {
  if (copyToAll) {
    return (
      <p className={cn("p-4 text-sm text-muted-foreground", className)}>
        Copying to all companies — existing ledgers are skipped per company.
      </p>
    );
  }
  if (!toCompany) {
    return <p className={cn("p-4 text-sm text-muted-foreground", className)}>Select a Copy To company.</p>;
  }
  return (
    <div className={cn("overflow-auto", className)}>
      <table className="w-full text-sm">
        <thead className="sticky top-0 bg-muted/90 text-left text-xs text-muted-foreground backdrop-blur">
          <tr>
            <th className="px-3 py-2">Ledger Name</th>
            <th className="px-3 py-2">Group Name</th>
          </tr>
        </thead>
        <tbody>
          {rows.map((t, i) => (
            <tr key={`${t.ledgerName}-${i}`} className="border-t border-border/60">
              <td className="px-3 py-1.5">{t.ledgerName}</td>
              <td className="px-3 py-1.5 text-muted-foreground">{t.groupName}</td>
            </tr>
          ))}
          {rows.length === 0 && (
            <tr>
              <td colSpan={2} className="px-3 py-6 text-center text-muted-foreground">
                No ledgers in this company yet.
              </td>
            </tr>
          )}
        </tbody>
      </table>
    </div>
  );
}

function Notice({ title, message }: { title: string; message: string }) {
  return (
    <div className="rounded-xl border border-destructive/40 bg-destructive/5 p-4">
      <div className="text-sm font-medium">{title}</div>
      <p className="mt-1 text-sm text-muted-foreground">{message}</p>
    </div>
  );
}
