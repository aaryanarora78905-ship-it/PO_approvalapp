import { useCallback, useEffect, useMemo, useState } from "react";
import { createFileRoute, redirect } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { ChevronDown, Loader2 } from "lucide-react";
import { LoomPanel } from "@/components/plant-entry/production-panels";
import { SearchableSelect } from "@/components/SearchableSelect";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/lib/auth-context";
import { canViewAllLoomReports } from "@/lib/feature-flags";
import { usePlantAccess } from "@/lib/plant-access-api";
import { listLoomRegister } from "@/lib/plant-production-api";
import { getPlantCompanies } from "@/lib/plant-consumption-api";
import { cn } from "@/lib/utils";
import { WALK_COMPANY, walkLoadDate } from "@/lib/test-walk";
import { useWalkApply } from "@/lib/test-walk-bus";
import { isTestApiBase } from "@/lib/api-config";

export const Route = createFileRoute("/_app/loom-report")({
  beforeLoad: () => {
    throw redirect({ to: "/plant-reports", search: { tab: "loom" } });
  },
});

const SHIFTS = ["A", "B", "C"];
const DEFAULT_UNIT = "Plastene India Limited (Unit -II)";

function todayIso() {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

function fmt(n: number, digits = 2) {
  return n.toLocaleString("en-IN", { minimumFractionDigits: 0, maximumFractionDigits: digits });
}

export function LoomReportPage({ embedded = false }: { embedded?: boolean } = {}) {
  const { user } = useAuth();
  const plantAccess = usePlantAccess();
  const viewAll =
    (plantAccess.data?.canViewAllUnits ?? false) || canViewAllLoomReports(user?.username);
  const canEnter = plantAccess.data?.canAccessLoomEntry ?? false;
  const showEntryForms = canEnter || !viewAll;
  const companies = useQuery({
    queryKey: ["plant-companies", user?.username],
    queryFn: () => getPlantCompanies(user?.username),
    staleTime: 5 * 60_000,
    retry: 2,
    refetchOnMount: "always",
    enabled: Boolean(user?.username),
  });
  const unitOptions = useMemo(() => {
    const fromApi = (companies.data ?? []).map((c) => ({ value: c.name, label: c.name }));
    if (fromApi.length > 0) return fromApi;
    return DEFAULT_UNIT ? [{ value: DEFAULT_UNIT, label: DEFAULT_UNIT }] : [];
  }, [companies.data]);

  const [unit, setUnit] = useState(DEFAULT_UNIT);
  const [entryDate, setEntryDate] = useState(todayIso);
  const [shift, setShift] = useState("A");
  useWalkApply([11, 114], useCallback(() => {
    setUnit(WALK_COMPANY);
    setEntryDate(walkLoadDate());
    setShift("A");
  }, []));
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

  const register = useQuery({
    queryKey: ["loom-register", unit, viewAll, registerFrom, registerTo, user?.username],
    queryFn: () =>
      listLoomRegister({
        company: viewAll ? undefined : unit,
        from: registerFrom,
        to: registerTo,
        username: user?.username,
        viewAll,
      }),
    enabled: Boolean(user?.username),
  });

  const unitPlaceholder = companies.isError
    ? "Failed to load units — retry"
    : companies.isPending && !companies.data
      ? "Loading units…"
      : "Select unit";

  return (
    <div className="space-y-5 md:space-y-6">
      {!embedded ? (
        <div className="space-y-1.5">
          <p className="text-[11px] font-semibold uppercase tracking-[0.18em] text-primary">Plant entry</p>
          <h1 className="text-xl font-semibold tracking-tight sm:text-2xl md:text-3xl">Loom Entry</h1>
          <p className="max-w-3xl text-sm leading-relaxed text-muted-foreground">
            Loom allocation from ERP loads when you pick a loom. Rolls save to{" "}
            <span className="font-medium text-foreground">MISLOOMProductionEntryNew</span>
            {isTestApiBase() ? " and consume Loom WIP." : " and consume the allocated bobbins."}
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
              <h2 className="text-sm font-semibold">Loom production register (all units)</h2>
              <p className="text-xs text-muted-foreground">
                Live from ERP — last 30 days by default. Tap to {registerOpen ? "hide" : "show"}.
              </p>
            </div>
            <ChevronDown className={cn("mt-1 h-4 w-4 shrink-0 text-muted-foreground transition", registerOpen && "rotate-180")} />
          </button>
          {registerOpen ? (
            <>
              <div className="grid grid-cols-2 gap-2 border-t border-border px-3 py-3 sm:flex sm:flex-wrap sm:items-end sm:gap-3 sm:px-4">
                <div className="space-y-1">
                  <Label htmlFor="reg-from" className="text-[11px]">
                    From
                  </Label>
                  <Input id="reg-from" type="date" className="h-10 w-full sm:h-9 sm:w-[10.5rem]" value={registerFrom} onChange={(e) => setRegisterFrom(e.target.value)} />
                </div>
                <div className="space-y-1">
                  <Label htmlFor="reg-to" className="text-[11px]">
                    To
                  </Label>
                  <Input id="reg-to" type="date" className="h-10 w-full sm:h-9 sm:w-[10.5rem]" value={registerTo} onChange={(e) => setRegisterTo(e.target.value)} />
                </div>
                <Button type="button" variant="outline" className="col-span-2 h-10 sm:h-9 sm:w-auto" onClick={() => void register.refetch()}>
                  Refresh
                </Button>
              </div>
              <div className="border-t border-border">
                {register.isLoading ? (
                  <div className="flex items-center gap-2 px-4 py-6 text-sm text-muted-foreground">
                    <Loader2 className="h-4 w-4 animate-spin" /> Loading entries…
                  </div>
                ) : register.isError ? (
                  <div className="px-4 py-6 text-sm text-destructive">{(register.error as Error)?.message || "Failed to load register."}</div>
                ) : (register.data?.length ?? 0) === 0 ? (
                  <div className="px-4 py-6 text-sm text-muted-foreground">No loom production in this date range. Widen From/To and Refresh.</div>
                ) : (
                  <>
                    <div className="plant-portrait-cards space-y-2 p-3">
                      {(register.data ?? []).map((e) => (
                        <article key={`${e.companyName}-${e.recordLogId}`} className="rounded-xl border border-border bg-background px-3 py-3">
                          <div className="flex items-center gap-2">
                            <span className="text-sm font-medium">{e.entryDate}</span>
                            <span className="rounded-md bg-primary/10 px-2 py-0.5 text-xs font-semibold text-primary">Shift {e.shift}</span>
                            <span className="ml-auto font-mono text-xs text-muted-foreground">#{e.recordLogId}</span>
                          </div>
                          <p className="mt-1.5 break-words text-sm" title={e.companyName}>{e.companyName}</p>
                          <p className="text-xs text-muted-foreground">{e.userName || "—"}</p>
                          <div className="mt-2.5 grid grid-cols-4 gap-2 border-t border-border/50 pt-2.5 text-center">
                            <div>
                              <div className="text-[10px] uppercase text-muted-foreground">Looms</div>
                              <div className="text-sm font-semibold tabular-nums">{e.looms}</div>
                            </div>
                            <div>
                              <div className="text-[10px] uppercase text-muted-foreground">Rolls</div>
                              <div className="text-sm font-semibold tabular-nums">{e.rolls}</div>
                            </div>
                            <div>
                              <div className="text-[10px] uppercase text-muted-foreground">Mtr</div>
                              <div className="text-sm font-semibold tabular-nums">{fmt(e.metres)}</div>
                            </div>
                            <div>
                              <div className="text-[10px] uppercase text-muted-foreground">Net</div>
                              <div className="text-sm font-semibold tabular-nums">{fmt(e.netWt)}</div>
                            </div>
                          </div>
                        </article>
                      ))}
                    </div>
                    <div className="plant-wide-layout overflow-x-auto">
                      <table className="min-w-[980px] w-full border-collapse text-xs">
                        <thead>
                          <tr className="bg-secondary/40 text-left">
                            {["Record", "Date", "Shift", "Unit", "User", "Looms", "Rolls", "Metres", "Net kg"].map((h) => (
                              <th key={h} className="whitespace-nowrap px-2 py-2 font-semibold">
                                {h}
                              </th>
                            ))}
                          </tr>
                        </thead>
                        <tbody>
                          {(register.data ?? []).map((e) => (
                            <tr key={`${e.companyName}-${e.recordLogId}`} className="border-t border-border">
                              <td className="px-2 py-1.5 tabular-nums">{e.recordLogId}</td>
                              <td className="px-2 py-1.5 whitespace-nowrap">{e.entryDate}</td>
                              <td className="px-2 py-1.5">{e.shift}</td>
                              <td className="px-2 py-1.5 max-w-[16rem] truncate" title={e.companyName}>
                                {e.companyName}
                              </td>
                              <td className="px-2 py-1.5">{e.userName || "—"}</td>
                              <td className="px-2 py-1.5 tabular-nums">{e.looms}</td>
                              <td className="px-2 py-1.5 tabular-nums">{e.rolls}</td>
                              <td className="px-2 py-1.5 tabular-nums">{fmt(e.metres)}</td>
                              <td className="px-2 py-1.5 tabular-nums">{fmt(e.netWt)}</td>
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

      {showEntryForms ? (
        <>
          <section className="rounded-xl border border-border bg-card p-4 shadow-sm sm:p-5">
            <div className="grid gap-4 md:grid-cols-3">
              <div className="space-y-1.5 md:col-span-1">
                <Label>Unit / Plant</Label>
                <SearchableSelect
                  options={unitOptions}
                  value={unit}
                  onChange={setUnit}
                  placeholder={unitPlaceholder}
                  searchPlaceholder="Search unit…"
                />
                {companies.isError ? (
                  <button type="button" className="text-xs text-primary underline" onClick={() => void companies.refetch()}>
                    Retry loading units
                  </button>
                ) : null}
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="loom-date">Date</Label>
                <Input id="loom-date" type="date" value={entryDate} onChange={(e) => setEntryDate(e.target.value)} />
              </div>
              <div className="space-y-1.5">
                <Label>Shift</Label>
                <div className="flex gap-2">
                  {SHIFTS.map((s) => (
                    <button
                      key={s}
                      type="button"
                      onClick={() => setShift(s)}
                      className={cn(
                        "h-11 flex-1 rounded-md border text-sm font-medium transition md:h-10",
                        shift === s ? "border-primary bg-primary text-primary-foreground" : "border-border bg-background hover:bg-secondary/50",
                      )}
                    >
                      {s}
                    </button>
                  ))}
                </div>
              </div>
            </div>
          </section>

          {unit ? (
            <LoomPanel
              date={entryDate}
              shift={shift}
              company={unit}
              userName={user?.username ?? ""}
              onSaved={() => void register.refetch()}
            />
          ) : (
            <p className="text-sm text-muted-foreground">Select a unit to load loom allocation and enter rolls.</p>
          )}
        </>
      ) : (
        <p className="rounded-xl border border-dashed border-border bg-secondary/20 px-4 py-3 text-sm text-muted-foreground">
          Entry forms are hidden — this login has view-all register rights only. Saving still needs ERP CrLoomEntry.
        </p>
      )}
    </div>
  );
}
