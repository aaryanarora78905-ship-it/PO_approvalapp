import { useEffect, useState } from "react";

type Apply = () => void;
const appliers = new Map<number, Set<Apply>>();
const listeners = new Set<() => void>();
let pendingStep: number | null = null;
let loadingStep: number | null = null;

function emit() {
  listeners.forEach((fn) => fn());
}

export function loadingWalkStep() {
  return loadingStep;
}

export function beginWalkLoad(stepId: number) {
  loadingStep = stepId;
}

export function registerWalkApply(stepId: number, apply: Apply) {
  const set = appliers.get(stepId) ?? new Set<Apply>();
  set.add(apply);
  appliers.set(stepId, set);
  emit();
  if (pendingStep === stepId) {
    pendingStep = null;
    loadingStep = stepId;
    set.forEach((fn) => fn());
  }
  return () => {
    const current = appliers.get(stepId);
    if (!current) return;
    current.delete(apply);
    if (current.size === 0) appliers.delete(stepId);
    emit();
  };
}

export function walkApply(stepId: number) {
  loadingStep = stepId;
  const set = appliers.get(stepId);
  if (!set || set.size === 0) {
    pendingStep = stepId;
    return false;
  }
  pendingStep = null;
  set.forEach((fn) => fn());
  return true;
}

export function walkCanApply(stepId: number) {
  return (appliers.get(stepId)?.size ?? 0) > 0;
}

export function useWalkRegistry() {
  const [, setTick] = useState(0);
  useEffect(() => {
    const fn = () => setTick((n) => n + 1);
    listeners.add(fn);
    return () => { listeners.delete(fn); };
  }, []);
  return appliers;
}

export type WalkMode = "old" | "dated";

const MODE_KEY = "zz-test-walk-mode";

export function readWalkMode(): WalkMode {
  try {
    return localStorage.getItem(MODE_KEY) === "old" ? "old" : "dated";
  } catch {
    return "dated";
  }
}

export function writeWalkMode(mode: WalkMode) {
  localStorage.setItem(MODE_KEY, mode);
  emit();
}

function ackKey(mode = readWalkMode()) {
  return mode === "old" ? "zz-test-walk-acks" : "zz-test-walk-acks-dated";
}

export function readAcks(): number[] {
  try {
    const raw = JSON.parse(localStorage.getItem(ackKey()) || "[]") as unknown;
    return Array.isArray(raw) ? raw.filter((n) => typeof n === "number") : [];
  } catch {
    return [];
  }
}

export function ackStep(id: number) {
  const next = [...new Set([...readAcks(), id])];
  localStorage.setItem(ackKey(), JSON.stringify(next));
  emit();
}

export function useWalkApply(stepId: number | number[], apply: Apply) {
  const ids = Array.isArray(stepId) ? stepId.join(",") : String(stepId);
  useEffect(() => {
    const list = ids.split(",").map(Number);
    const stops = list.map((id) => registerWalkApply(id, apply));
    return () => stops.forEach((stop) => stop());
  }, [ids, apply]);
}
