import { useEffect, useState } from "react";
import { useNavigate, useRouterState } from "@tanstack/react-router";
import { Check, ChevronDown, ListChecks } from "lucide-react";
import { toast } from "sonner";
import { getApiBaseUrl, getApiUrl, isTestApiBase } from "@/lib/api-config";
import { useAuth } from "@/lib/auth-context";
import { activeWalkSteps, setWalkBaseDate, walkStepDate, type WalkStep } from "@/lib/test-walk";
import { ackStep, beginWalkLoad, readAcks, readWalkMode, useWalkRegistry, walkApply, walkCanApply, writeWalkMode, type WalkMode } from "@/lib/test-walk-bus";

function done(step: WalkStep, proofs: string[], acks: number[]) {
  // A finished step stays finished. Later saves change stock and dates, and a
  // live re-check would put an earlier step back on Now.
  if (acks.includes(step.id)) return true;
  if (step.kind === "entry") return Boolean(step.proof && proofs.includes(step.proof));
  return false;
}

export function TestWalkDock() {
  const path = useRouterState({ select: (s) => s.location.pathname });
  const navigate = useNavigate();
  const { user } = useAuth();
  const [apiBase, setApiBase] = useState(() => getApiBaseUrl());
  const [open, setOpen] = useState(false);
  const [mode, setMode] = useState<WalkMode>(() => readWalkMode());
  const [proofs, setProofs] = useState<string[] | null>(null);
  const [acks, setAcks] = useState<number[]>(() => readAcks());
  useWalkRegistry();
  const steps = activeWalkSteps();
  const showWalk = (user?.username ?? "").trim().toLowerCase() === "tester" && isTestApiBase(apiBase);

  useEffect(() => {
    const sync = () => setApiBase(getApiBaseUrl());
    window.addEventListener("focus", sync);
    window.addEventListener("storage", sync);
    const timer = window.setInterval(sync, 2000);
    return () => {
      window.removeEventListener("focus", sync);
      window.removeEventListener("storage", sync);
      window.clearInterval(timer);
    };
  }, []);

  useEffect(() => {
    if (!showWalk) return;
    let stop = false;
    async function load() {
      try {
        const response = await fetch(getApiUrl(`/api/test-walk/status?walk=${mode}`));
        const data = await response.json() as { proofs?: string[]; baseDate?: string };
        if (!stop && response.ok) {
          setWalkBaseDate(mode === "dated" ? data.baseDate ?? null : null);
          const nextProofs = data.proofs ?? [];
          setProofs(nextProofs);
          for (const step of activeWalkSteps()) {
            if (step.kind === "entry" && step.proof && nextProofs.includes(step.proof)) ackStep(step.id);
          }
          setAcks(readAcks());
        }
      } catch {
        if (!stop) setProofs(null);
      }
    }
    void load();
    const timer = window.setInterval(() => void load(), 8000);
    return () => { stop = true; window.clearInterval(timer); };
  }, [path, open, mode, showWalk]);

  const known = proofs ?? [];
  const pending = steps.find((step) => !done(step, known, acks));
  const here = steps.filter((step) => path === step.route || path.startsWith(step.route + "/"));

  function blocked(step: WalkStep) {
    const earlier = steps.find((item) => item.id < step.id && !done(item, known, acks));
    return earlier ?? null;
  }

  function switchMode(next: WalkMode) {
    writeWalkMode(next);
    setMode(next);
    setAcks(readAcks());
    setWalkBaseDate(null);
    setProofs(null);
  }

  async function loadStep(step: WalkStep) {
    const block = blocked(step);
    if (block) {
      toast.error(`Step ${block.id} is pending: ${block.title}.`);
      return;
    }
    beginWalkLoad(step.id);
    if (step.tab) {
      await navigate({ to: "/plant-reports", search: { tab: step.tab } });
    } else if (path !== step.route && !path.startsWith(step.route + "/")) {
      await navigate({ to: step.route });
    }
    window.setTimeout(() => {
      beginWalkLoad(step.id);
      const applied = walkApply(step.id);
      if (!applied && !walkCanApply(step.id)) {
        toast.message("Open this step’s screen, then press Load.");
        return;
      }
      toast.success(`Step ${step.id} loaded for ${walkStepDate(step)}. Review it, then ${step.kind === "refuse" ? "Save and confirm the refusal" : step.kind === "check" ? "check the figures" : "Save"}.`);
    }, step.tab || path !== step.route ? 250 : 0);
  }

  async function confirmRefuse(step: WalkStep) {
    try {
      const response = await fetch(getApiUrl(`/api/test-walk/refuse?proof=${encodeURIComponent(step.proof ?? "")}`), { method: "POST" });
      const data = await response.json().catch(() => ({})) as { message?: string };
      if (!response.ok) throw new Error(data.message || "The refusal is not confirmed yet.");
      ackStep(step.id);
      setAcks(readAcks());
      setProofs((current) => [...new Set([...(current ?? []), step.proof ?? ""])]);
      toast.success(data.message || "Save was refused. Stock is unchanged.");
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "The refusal is not confirmed yet.");
    }
  }

  if (!showWalk) return null;

  return (
    <div className="pointer-events-none fixed bottom-4 right-4 z-[70] flex flex-col items-end gap-2">
      {open && (
        <section className="pointer-events-auto flex max-h-[min(70vh,36rem)] w-[min(24rem,calc(100vw-2rem))] flex-col overflow-hidden rounded-lg border border-border bg-popover text-popover-foreground shadow-xl">
          <header className="flex items-center justify-between border-b border-border px-3 py-2">
            <p className="text-sm font-medium">{mode === "dated" ? "ZZ dated test steps" : "ZZ test steps"}</p>
            <button type="button" className="text-xs text-muted-foreground" onClick={() => setOpen(false)}>Close</button>
          </header>
          <div className="flex gap-2 border-b border-border px-3 py-2">
            <button type="button" className={`rounded border px-2 py-1 text-xs ${mode === "dated" ? "border-primary" : "border-border"}`} onClick={() => switchMode("dated")}>Dated walk</button>
            <button type="button" className={`rounded border px-2 py-1 text-xs ${mode === "old" ? "border-primary" : "border-border"}`} onClick={() => switchMode("old")}>Old walk</button>
          </div>
          {proofs === null && <p className="px-3 py-2 text-xs text-amber-700 dark:text-amber-300">The test API on port 6004 did not answer. Loads stay locked until it does.</p>}
          <div className="space-y-2 overflow-y-auto p-2">
            {steps.map((step) => {
              const isDone = done(step, known, acks);
              const block = blocked(step);
              const current = pending?.id === step.id;
              return (
                <article key={step.id} className={`rounded-md border px-2 py-1.5 ${current ? "border-primary" : "border-border/70"}`}>
                  <p className="text-xs font-medium">
                    {isDone ? "Done" : current ? "Now" : "Waiting"} · {step.id}. {step.title}
                    {mode === "dated" ? ` · ${walkStepDate(step)}` : ""}
                  </p>
                  {current && (
                    <div className="mt-1 space-y-1 text-xs text-muted-foreground">
                      {step.do.map((line) => <p key={line}>{line}</p>)}
                      <p className="font-medium text-foreground">Check</p>
                      {step.check.map((line) => <p key={line}>{line}</p>)}
                      {block && <p>Step {block.id} is pending: {block.title}.</p>}
                      {!block && !isDone && (
                        <button
                          type="button"
                          className="mt-1 rounded border border-border px-2 py-1 text-foreground disabled:opacity-50"
                          disabled={proofs === null}
                          onClick={() => void loadStep(step)}
                        >
                          Load into this screen
                        </button>
                      )}
                      {step.kind === "refuse" && !block && !isDone && (
                        <button
                          type="button"
                          className="mt-1 inline-flex items-center gap-1 rounded border border-border px-2 py-1 text-foreground"
                          onClick={() => void confirmRefuse(step)}
                        >
                          <Check className="h-3 w-3" /> Save was refused
                        </button>
                      )}
                      {step.kind === "check" && !block && !isDone && (
                        <button
                          type="button"
                          className="mt-1 inline-flex items-center gap-1 rounded border border-border px-2 py-1 text-foreground"
                          onClick={() => { ackStep(step.id); setAcks(readAcks()); }}
                        >
                          <Check className="h-3 w-3" /> These figures match
                        </button>
                      )}
                    </div>
                  )}
                </article>
              );
            })}
          </div>
        </section>
      )}
      <div className="pointer-events-auto flex items-center gap-2">
        {here.filter((step) => !done(step, known, acks)).slice(0, 3).map((step) => {
          const block = blocked(step);
          return (
            <button
              key={step.id}
              type="button"
              title={block ? `Step ${block.id} is pending: ${block.title}` : step.title}
              disabled={Boolean(block) || proofs === null}
              className="rounded-full border border-border bg-popover px-3 py-1.5 text-xs shadow disabled:opacity-50"
              onClick={() => void loadStep(step)}
            >
              Load step {step.id}
            </button>
          );
        })}
        <button type="button" className="inline-flex items-center gap-1 rounded-full border border-border bg-popover px-3 py-1.5 text-xs shadow" onClick={() => setOpen((v) => !v)}>
          <ListChecks className="h-3.5 w-3.5" />
          Steps
          <ChevronDown className={`h-3.5 w-3.5 ${open ? "rotate-180" : ""}`} />
        </button>
      </div>
    </div>
  );
}
