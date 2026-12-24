import { useCallback, useEffect, useState } from "react";
import { createFileRoute, Link } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import {
  cancelMrn,
  getMrnCancelScreen,
  getMrnCompanies,
  getMrnScreenDetail,
  searchMrns,
  uncancelMrn,
  type MrnScreenDetail,
} from "@/lib/mrn-api";
import { WALK_COMPANY } from "@/lib/test-walk";
import { useWalkApply } from "@/lib/test-walk-bus";
import { getApiUrl } from "@/lib/api-config";

export const Route = createFileRoute("/_app/stock/mrn/cancel")({
  head: () => ({ meta: [{ title: "Cancel MRN" }] }),
  component: CancelMrnPage,
});

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm";

const REPORT_TYPES = ["GENERAL", "RAW MATERIAL", "JOB IN", "JOB OUT", "OTHER"];

function CancelMrnPage() {
  const [company, setCompany] = useState("");
  const [reportType, setReportType] = useState("GENERAL");
  const [year, setYear] = useState("");
  const [srNo, setSrNo] = useState("");
  const [category, setCategory] = useState("");
  const [subCategory, setSubCategory] = useState("");
  const [mrNo, setMrNo] = useState("");
  const [poNo, setPoNo] = useState("");
  const [detail, setDetail] = useState<MrnScreenDetail | null>(null);
  const [busy, setBusy] = useState(false);
  const companiesQuery = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies });
  const screenQuery = useQuery({
    queryKey: ["mrn-cancel-screen", company, year, reportType, category, subCategory],
    queryFn: () => getMrnCancelScreen({ companyName: company, year, reportType, category, subCategory }),
    enabled: company.length > 0,
  });

  const applyDetail = useCallback((row: MrnScreenDetail) => {
    setDetail(row);
    setSrNo(row.srNo);
    setMrNo(row.mrNo);
    setYear(row.year);
    setCategory(row.category);
    setSubCategory(row.subCategory);
    setPoNo(row.poNos[0] ?? (row.lines[0]?.poNo === "No PO" ? "No PO" : ""));
  }, []);

  const loadDetail = useCallback(async (nextSr: string, nextCompany: string) => {
    if (!nextSr || !nextCompany) {
      setDetail(null);
      return;
    }
    try {
      applyDetail(await getMrnScreenDetail(nextSr, nextCompany));
    } catch (error) {
      setDetail(null);
      toast.error(error instanceof Error ? error.message : "MRN not found");
    }
  }, [applyDetail]);

  useEffect(() => {
    if (srNo && company) void loadDetail(srNo, company);
  }, [srNo, company, loadDetail]);

  const loadCancelWalk = useCallback(() => {
    setCompany(WALK_COMPANY);
    void (async () => {
      try {
        const response = await fetch(getApiUrl("/api/test-walk/purchase-sr"));
        const data = await response.json() as { srNo?: string };
        if (response.ok && data.srNo) {
          setSrNo(data.srNo);
          return;
        }
      } catch {
        /* Fall through to the MRN search. */
      }
      const found = await searchMrns({ companyName: WALK_COMPANY, query: "P1", page: 0, pageSize: 30 });
      const row = found.rows.find((item) => item.mrNo === "P1") ?? found.rows[0];
      if (row) setSrNo(row.srNo);
    })();
  }, []);
  useWalkApply(111, loadCancelWalk);

  const screen = screenQuery.data;
  const inwards = screen?.inwards ?? [];
  const inwardOptions = srNo && !inwards.some((row) => row.srNo === srNo)
    ? [{ srNo, mrNo, partyName: detail?.partyName ?? "", year, category, subCategory, reportType, requestStatus: detail?.requestStatus ?? "" }, ...inwards]
    : inwards;
  const mrOptions = mrNo && !(screen?.mrNos ?? []).includes(mrNo) ? [mrNo, ...(screen?.mrNos ?? [])] : (screen?.mrNos ?? []);
  const poList = (detail?.poNos ?? []).filter((name) => name && name !== "No PO");
  const poOptions = poNo && poNo !== "No PO" && !poList.includes(poNo) ? [poNo, ...poList] : poList;
  const subs = (screen?.subCategories ?? []).filter((row) => !category || row.category === category);
  const cancelled = screen?.cancelled ?? [];

  async function save() {
    if (!window.confirm(`Do you really want to cancel inward ${srNo}?`)) return;
    setBusy(true);
    try {
      toast.success(await cancelMrn(srNo, company));
      await screenQuery.refetch();
      await loadDetail(srNo, company);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  async function undo() {
    if (!window.confirm(`Uncancel inward ${srNo}?`)) return;
    setBusy(true);
    try {
      toast.success(await uncancelMrn(srNo, company));
      await screenQuery.refetch();
      await loadDetail(srNo, company);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-6xl space-y-4">
      <Link to="/stock/mrn" className="inline-flex items-center gap-1 text-sm text-muted-foreground">
        <ArrowLeft className="h-4 w-4" /> MRN hub
      </Link>
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Cancel MRN</h1>
        <p className="mt-1 text-sm text-muted-foreground">frmCancelMRN. Pick the inward, check the lines, then cancel or uncancel.</p>
      </div>

      <div className="grid gap-3 rounded-lg border border-border p-4 sm:grid-cols-3">
        <div className="space-y-1.5">
          <Label>Company Name</Label>
          <select className={fieldClass} value={company} onChange={(e) => { setCompany(e.target.value); setSrNo(""); setDetail(null); }}>
            <option value="">Choose company</option>
            {(companiesQuery.data ?? []).map((name) => <option key={name} value={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Report Type</Label>
          <select className={fieldClass} value={reportType} onChange={(e) => setReportType(e.target.value)}>
            {(screen?.reportTypes ?? REPORT_TYPES).map((name) => <option key={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Year</Label>
          <select className={fieldClass} value={year} onChange={(e) => setYear(e.target.value)}>
            <option value="">All years</option>
            {(screen?.years ?? []).map((name) => <option key={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Store Inwards No</Label>
          <select className={fieldClass} value={srNo} onChange={(e) => setSrNo(e.target.value)}>
            <option value="">Choose inward</option>
            {inwardOptions.map((row) => <option key={row.srNo} value={row.srNo}>{row.srNo} · {row.mrNo} · {row.partyName}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Category</Label>
          <select className={fieldClass} value={category} onChange={(e) => { setCategory(e.target.value); setSubCategory(""); }}>
            <option value="">All categories</option>
            {(screen?.categories ?? []).map((name) => <option key={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Sub-Category</Label>
          <select className={fieldClass} value={subCategory} onChange={(e) => setSubCategory(e.target.value)}>
            <option value="">All sub-categories</option>
            {subs.map((row) => <option key={`${row.category}-${row.subCategory}`}>{row.subCategory}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>MRN</Label>
          <select className={fieldClass} value={mrNo} onChange={(e) => {
            const next = e.target.value;
            setMrNo(next);
            const match = inwardOptions.find((row) => row.mrNo === next);
            if (match) setSrNo(match.srNo);
          }}>
            <option value="">Choose MRN</option>
            {mrOptions.map((name) => <option key={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>PO No</Label>
          <select className={fieldClass} value={poNo} onChange={(e) => setPoNo(e.target.value)}>
            <option value="">No PO</option>
            {poOptions.map((name) => <option key={name}>{name}</option>)}
          </select>
        </div>
      </div>

      {detail && (
        <div className="space-y-2 rounded-lg border border-border p-4">
          <h2 className="text-sm font-medium">Selected inward</h2>
          <div className="grid gap-2 text-sm sm:grid-cols-3">
            <p>Party: {detail.partyName}</p>
            <p>Bill No: {detail.billNo}</p>
            <p>Challan No: {detail.challanNo}</p>
            <p>Date: {detail.sysDate ?? ""}</p>
            <p>Bill Date: {detail.billDate ?? ""}</p>
            <p>Godown: {detail.godownName}</p>
            <p>Status: {detail.cancel || "Open"}</p>
            <p>Cancellation request: {detail.requestStatus || "none"}</p>
          </div>
          <div className="overflow-x-auto">
            <table className="w-full text-sm">
              <thead>
                <tr className="text-left text-xs text-muted-foreground">
                  <th className="px-2 py-1">ItemCode</th>
                  <th className="px-2 py-1">ItemName</th>
                  <th className="px-2 py-1">Unit</th>
                  <th className="px-2 py-1">AcceptedQty</th>
                  <th className="px-2 py-1">PONo</th>
                  <th className="px-2 py-1">Godown</th>
                </tr>
              </thead>
              <tbody>
                {detail.lines.map((line) => (
                  <tr key={`${line.itemCode}-${line.poNo}`}>
                    <td className="px-2 py-1">{line.itemCode}</td>
                    <td className="px-2 py-1">{line.itemName}</td>
                    <td className="px-2 py-1">{line.unit}</td>
                    <td className="px-2 py-1">{line.acceptedQty}</td>
                    <td className="px-2 py-1">{line.poNo}</td>
                    <td className="px-2 py-1">{line.godownName || detail.godownName}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      <div className="flex flex-wrap gap-2">
        <Button type="button" disabled={busy || !srNo || !company} onClick={() => void save()}>Cancel</Button>
        <Button type="button" variant="outline" disabled={busy || !srNo || !company || detail?.cancel !== "Cancelled"} onClick={() => void undo()}>UnCancel</Button>
      </div>

      <div className="space-y-2">
        <h2 className="text-sm font-medium">Cancelled MRN</h2>
        <div className="overflow-x-auto rounded-lg border border-border">
          <table className="w-full text-sm">
            <thead>
              <tr className="text-left text-xs text-muted-foreground">
                <th className="px-2 py-2">srno</th>
                <th className="px-2 py-2">partyname</th>
                <th className="px-2 py-2">mrno</th>
              </tr>
            </thead>
            <tbody>
              {cancelled.length === 0 && (
                <tr><td className="px-2 py-2 text-muted-foreground" colSpan={3}>No cancelled inward for this company.</td></tr>
              )}
              {cancelled.map((row) => (
                <tr key={row.srNo} className="cursor-pointer hover:bg-muted/40" onDoubleClick={() => setSrNo(row.srNo)}>
                  <td className="px-2 py-1">{row.srNo}</td>
                  <td className="px-2 py-1">{row.partyName}</td>
                  <td className="px-2 py-1">{row.mrNo}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        <p className="text-xs text-muted-foreground">Double-click a cancelled row to load it, then UnCancel.</p>
      </div>
    </div>
  );
}
