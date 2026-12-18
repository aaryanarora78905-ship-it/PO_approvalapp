import { useState } from "react";
import { createFileRoute } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useAuth } from "@/lib/auth-context";
import { getApiUrl } from "@/lib/api-config";
import { getMrnCompanies } from "@/lib/mrn-api";

export const Route = createFileRoute("/_app/stock/lamination")({
  head: () => ({ meta: [{ title: "Lamination entry" }] }),
  component: LaminationPage,
});

const fieldClass = "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm";

type RollRow = {
  tick: boolean;
  sourceRoll: string;
  sourceMetre: string;
  sourceGross: string;
  sourceTare: string;
  sourceNet: string;
  originalNet: number;
  lamRoll: string;
  lamSize: string;
  lamGsm: string;
  colour: string;
  quality: string;
  outsideRoll: string;
  category: string;
  lamMetre: string;
  lamGross: string;
  lamTare: string;
  actualGpm: string;
  actualGsm: string;
  remarks: string;
  sector: string;
  internalRoll: string;
  party: string;
  orderNo: string;
  ulCode: string;
  lamCode: string;
};

function num(value: string) {
  const n = Number(value);
  return Number.isFinite(n) ? n : 0;
}

function lamRollForSplit(sourceRoll: string, index: number) {
  const parts = sourceRoll.split("-");
  const tail = parts[parts.length - 1] ?? "";
  const head = tail.slice(0, 5);
  if (!head) return `${sourceRoll}-${index}L`;
  return sourceRoll.replace(head, `${head}-${index}L`);
}

function LaminationPage() {
  const { user } = useAuth();
  const [company, setCompany] = useState("");
  const [entryDate, setEntryDate] = useState("2026-12-18");
  const [shift, setShift] = useState("A");
  const [category, setCategory] = useState("*");
  const [rows, setRows] = useState<RollRow[]>([]);
  const [busy, setBusy] = useState(false);
  const [note, setNote] = useState("");
  const companies = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies, staleTime: 30 * 60_000 });
  const visible = rows.filter((row) => category === "*" || row.category === category);

  function patch(index: number, next: Partial<RollRow>) {
    setRows((current) => current.map((row, i) => (i === index ? { ...row, ...next } : row)));
  }

  async function loadRolls() {
    if (!company) {
      toast.error("Choose a company.");
      return;
    }
    setBusy(true);
    setNote("");
    try {
      const response = await fetch(getApiUrl(`/api/lamination/rolls?companyName=${encodeURIComponent(company)}&date=${entryDate}`));
      const data = (await response.json()) as { message?: string } | Array<Record<string, unknown>>;
      if (!response.ok) throw new Error("message" in data ? data.message || "Get Roll No failed" : "Get Roll No failed");
      const list = (data as Array<Record<string, unknown>>).map((row) => {
        const quality = String(row.quality ?? "");
        const parts = quality.split(" ");
        return {
          tick: false,
          sourceRoll: String(row.rollNo ?? ""),
          sourceMetre: String(row.metre ?? ""),
          sourceGross: String(row.gross ?? ""),
          sourceTare: String(row.tare ?? ""),
          sourceNet: String(row.net ?? ""),
          originalNet: Number(row.originalNet ?? row.net ?? 0),
          lamRoll: String(row.lamRoll ?? ""),
          lamSize: parts.length > 2 ? parts[1] : "",
          lamGsm: String(row.gsm ?? ""),
          colour: parts.length > 3 ? parts[3] : "",
          quality,
          outsideRoll: String(row.outsideRoll ?? ""),
          category: String(row.category ?? ""),
          lamMetre: "",
          lamGross: "",
          lamTare: "",
          actualGpm: "",
          actualGsm: "",
          remarks: "",
          sector: "",
          internalRoll: "",
          party: String(row.party ?? ""),
          orderNo: String(row.order ?? ""),
          ulCode: String(row.ulCode ?? ""),
          lamCode: String(row.lamCode ?? ""),
        } satisfies RollRow;
      });
      setRows(list);
      if (list.length === 0) setNote("No rolls are waiting in Lamination Godown for this company and date.");
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Get Roll No failed");
    } finally {
      setBusy(false);
    }
  }

  function splitSelected() {
    const index = rows.findIndex((row) => row.tick);
    if (index < 0) {
      toast.error("Tick the roll to split.");
      return;
    }
    const source = rows[index];
    if (!window.confirm(`Do you want to Split Selected Roll : '${source.sourceRoll}' ?`)) return;
    const copy: RollRow = { ...source, tick: false, lamMetre: "", lamGross: "", lamTare: "", actualGpm: "", actualGsm: "" };
    const next = rows.map((row, i) => (i === index ? { ...row, tick: false } : row));
    next.splice(index + 1, 0, copy);
    let k = 1;
    for (let i = 1; i < next.length; i++) {
      if (next[i].sourceRoll.toUpperCase() === next[i - 1].sourceRoll.toUpperCase()) {
        next[i] = { ...next[i], lamRoll: lamRollForSplit(next[i - 1].sourceRoll, k) };
        k += 1;
      } else {
        k = 1;
      }
    }
    setRows(next);
  }

  async function save() {
    const ticked = rows.filter((row) => row.tick);
    if (ticked.length === 0) {
      toast.error("Tick at least one roll.");
      return;
    }
    if (ticked.some((row) => row.lamRoll.trim() === "" || row.actualGpm.trim() === "" || row.actualGsm.trim() === "" || row.lamGross.trim() === "")) {
      toast.error("Pls fill data properly one of the field is blank");
      return;
    }
    setBusy(true);
    try {
      const response = await fetch(getApiUrl("/api/lamination"), {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          company,
          userName: user?.username ?? "tester",
          entryDate,
          shift,
          rolls: ticked.map((row) => ({
            sourceRoll: row.sourceRoll,
            sourceMetre: num(row.sourceMetre),
            sourceGross: num(row.sourceGross),
            sourceTare: num(row.sourceTare),
            sourceNet: num(row.sourceNet),
            originalNet: row.originalNet,
            lamRoll: row.lamRoll,
            lamSize: num(row.lamSize),
            lamGsm: num(row.lamGsm),
            colour: row.colour,
            quality: row.quality,
            category: row.category,
            lamMetre: num(row.lamMetre),
            lamGross: num(row.lamGross),
            lamTare: num(row.lamTare),
            lamNet: num(row.lamGross) - num(row.lamTare),
            actualGpm: num(row.actualGpm),
            actualGsm: num(row.actualGsm),
            remarks: row.remarks,
            sector: row.sector,
            internalRoll: row.internalRoll,
            party: row.party,
            order: row.orderNo,
            ulCode: row.ulCode,
            lamCode: row.lamCode,
          })),
        }),
      });
      const data = (await response.json()) as { message?: string; laminated?: number; source?: number };
      if (!response.ok) throw new Error(data.message || "Save failed");
      toast.success(`Lamination saved. ${data.source ?? 0} kg consumed and ${data.laminated ?? 0} kg produced in Lamination Godown.`);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Save failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Lamination Entry</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          FrmMISLaminationEntry_New. Get Roll No lists approved loom rolls whose latest movement is into Lamination Godown. Laminated net weight is gross minus tare and must be at least the unlaminated net weight. Both stock changes stay in Lamination Godown.
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-4">
        <div className="space-y-1.5">
          <Label>Company Name</Label>
          <select className={fieldClass} value={company} onChange={(e) => setCompany(e.target.value)}>
            <option value="">Choose company</option>
            {(companies.data ?? []).map((name) => <option key={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Date</Label>
          <Input type="date" value={entryDate} onChange={(e) => setEntryDate(e.target.value)} className="bg-background" />
        </div>
        <div className="space-y-1.5">
          <Label>Shift</Label>
          <select className={fieldClass} value={shift} onChange={(e) => setShift(e.target.value)}>
            <option>A</option>
            <option>B</option>
            <option>C</option>
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Category</Label>
          <select className={fieldClass} value={category} onChange={(e) => setCategory(e.target.value)}>
            <option value="*">*</option>
            <option value="IN">IN</option>
            <option value="OUT">OUT</option>
          </select>
        </div>
      </div>
      <div className="flex flex-wrap gap-2">
        <Button type="button" variant="outline" onClick={() => void loadRolls()} disabled={busy}>Get Roll No</Button>
        <Button type="button" variant="outline" onClick={() => setRows((current) => current.map((row) => ({ ...row, tick: true })))}>Select all</Button>
        <Button type="button" variant="outline" onClick={() => setRows((current) => current.map((row) => ({ ...row, tick: false })))}>Unselect all</Button>
        <Button type="button" variant="outline" onClick={splitSelected}>Split Roll</Button>
      </div>
      {note && <p className="text-sm text-muted-foreground">{note}</p>}
      <div className="overflow-x-auto rounded-lg border border-border">
        <table className="w-full min-w-[2200px] border-collapse text-sm">
          <thead>
            <tr className="text-left text-xs text-muted-foreground">
              {["#", "Roll No", "Metre", "GrossWt", "TareWt", "NetWt", "Lam Roll No", "Lam Size", "Lam GSM", "Colour", "Lam Quality", "OutSide RollNo", "Category", "Lam Metre", "Lam GrossWt", "Lam TareWt", "Lam NetWt", "Actual GPM", "Actual GSM", "Remarks", "Sector", "Internal Roll No.", "Party Name", "Buyer Order No", "FGULCode", "FGLAMCode"].map((head) => (
                <th key={head} className="whitespace-nowrap px-2 py-2">{head}</th>
              ))}
            </tr>
          </thead>
          <tbody>
            {visible.map((row) => {
              const index = rows.indexOf(row);
              const lamNet = num(row.lamGross) - num(row.lamTare);
              return (
                <tr key={`${row.sourceRoll}-${index}`}>
                  <td className="p-1"><input type="checkbox" checked={row.tick} onChange={(e) => patch(index, { tick: e.target.checked })} /></td>
                  <td className="p-1">{row.sourceRoll}</td>
                  <td className="p-1"><Input value={row.sourceMetre} onChange={(e) => patch(index, { sourceMetre: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.sourceGross} onChange={(e) => patch(index, { sourceGross: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.sourceTare} onChange={(e) => patch(index, { sourceTare: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.sourceNet} onChange={(e) => patch(index, { sourceNet: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.lamRoll} onChange={(e) => patch(index, { lamRoll: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.lamSize} onChange={(e) => patch(index, { lamSize: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.lamGsm} onChange={(e) => patch(index, { lamGsm: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.colour} onChange={(e) => patch(index, { colour: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.quality} onChange={(e) => patch(index, { quality: e.target.value })} /></td>
                  <td className="p-1">{row.outsideRoll}</td>
                  <td className="p-1">{row.category}</td>
                  <td className="p-1"><Input value={row.lamMetre} onChange={(e) => patch(index, { lamMetre: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.lamGross} onChange={(e) => patch(index, { lamGross: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.lamTare} onChange={(e) => patch(index, { lamTare: e.target.value })} /></td>
                  <td className="p-1">{row.lamGross || row.lamTare ? lamNet : ""}</td>
                  <td className="p-1"><Input value={row.actualGpm} onChange={(e) => patch(index, { actualGpm: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.actualGsm} onChange={(e) => patch(index, { actualGsm: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.remarks} onChange={(e) => patch(index, { remarks: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.sector} onChange={(e) => patch(index, { sector: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.internalRoll} onChange={(e) => patch(index, { internalRoll: e.target.value })} /></td>
                  <td className="p-1">{row.party}</td>
                  <td className="p-1">{row.orderNo}</td>
                  <td className="p-1"><Input value={row.ulCode} onChange={(e) => patch(index, { ulCode: e.target.value })} /></td>
                  <td className="p-1"><Input value={row.lamCode} onChange={(e) => patch(index, { lamCode: e.target.value })} /></td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      <Button type="button" onClick={() => void save()} disabled={busy}>{busy ? "Saving" : "Save lamination"}</Button>
    </div>
  );
}
