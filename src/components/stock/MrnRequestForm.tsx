import { useState } from "react";
import { Link } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  deleteMrnRequest,
  getMrnBillDateList,
  getMrnCompanies,
  getMrnRequests,
  getMrnScreenDetail,
  getMrnYears,
  saveMrnRequest,
  updateMrnRequest,
  type MrnRequestRow,
  type MrnScreenDetail,
} from "@/lib/mrn-api";

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm";

const REPORT_TYPES = ["GENERAL", "RAW MATERIAL", "JOB IN", "JOB OUT", "OTHER"];

export function MrnRequestForm({ kind }: { kind: "cancellation" | "modification" }) {
  const title = kind === "cancellation" ? "MRN Cancellation Request" : "MRN Modification Request";
  const erp = kind === "cancellation" ? "FrmMRNCancellationReuest" : "FrmMRNModificationReuest";
  const [company, setCompany] = useState("");
  const [date, setDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [year, setYear] = useState("");
  const [reportType, setReportType] = useState("GENERAL");
  const [srNo, setSrNo] = useState("");
  const [mrNo, setMrNo] = useState("");
  const [reason, setReason] = useState("");
  const [things, setThings] = useState("");
  const [requestSr, setRequestSr] = useState(0);
  const [view, setView] = useState<MrnScreenDetail | null>(null);
  const [busy, setBusy] = useState(false);
  const companiesQuery = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies });
  const yearsQuery = useQuery({ queryKey: ["mrn-years"], queryFn: getMrnYears });
  const listQuery = useQuery({
    queryKey: ["mrn-bill-date-list", company, year],
    queryFn: () => getMrnBillDateList(company, year),
    enabled: company.length > 0,
  });
  const requestsQuery = useQuery({
    queryKey: ["mrn-requests", kind, company],
    queryFn: () => getMrnRequests(kind, company),
    enabled: company.length > 0,
  });

  function initialize() {
    setReason("");
    setThings("");
    setRequestSr(0);
    setView(null);
  }

  async function pickSr(next: string) {
    setSrNo(next);
    const row = listQuery.data?.rows.find((item) => item.srNo === next);
    if (row) setMrNo(row.mrNo);
    if (company && next) {
      try {
        const detail = await getMrnScreenDetail(next, company);
        setMrNo(detail.mrNo);
        if (detail.reportType && REPORT_TYPES.includes(detail.reportType)) setReportType(detail.reportType);
      } catch {
        /* Keep the typed selection. */
      }
    }
  }

  async function viewMrn() {
    if (!company || !srNo) {
      toast.message("Select an inward first.");
      return;
    }
    try {
      setView(await getMrnScreenDetail(srNo, company));
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "MRN not found");
    }
  }

  function loadRequest(row: MrnRequestRow) {
    setRequestSr(row.srNo);
    setCompany(row.companyName || company);
    if (row.requestDate) setDate(row.requestDate);
    if (row.reportType) setReportType(row.reportType);
    setMrNo(row.mrNo);
    setSrNo(row.storeInwardNo);
    setReason(row.reason);
    setThings(row.thingsToModify);
  }

  async function save() {
    setBusy(true);
    try {
      toast.success(await saveMrnRequest(kind, {
        companyName: company,
        reportType,
        mrNo,
        storeInwardNo: srNo,
        reason,
        thingsToModify: things,
        requestDate: date,
      }));
      initialize();
      await requestsQuery.refetch();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  async function update() {
    setBusy(true);
    try {
      toast.success(await updateMrnRequest(kind, {
        srNo: requestSr,
        companyName: company,
        reportType,
        mrNo,
        storeInwardNo: srNo,
        reason,
        thingsToModify: things,
        requestDate: date,
      }));
      initialize();
      await requestsQuery.refetch();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  async function remove() {
    if (!window.confirm(`Delete request ${requestSr}?`)) return;
    setBusy(true);
    try {
      toast.success(await deleteMrnRequest(kind, requestSr, company));
      initialize();
      await requestsQuery.refetch();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  const rows = listQuery.data?.rows ?? [];
  const requests = requestsQuery.data ?? [];

  return (
    <div className="mx-auto max-w-6xl space-y-4">
      <Link to="/stock/mrn" className="inline-flex items-center gap-1 text-sm text-muted-foreground">
        <ArrowLeft className="h-4 w-4" /> MRN hub
      </Link>
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">{title}</h1>
        <p className="mt-1 text-sm text-muted-foreground">{erp}. Save a request against the selected inward.</p>
      </div>
      <div className="grid gap-3 rounded-lg border border-border p-4 sm:grid-cols-3">
        <div className="space-y-1.5">
          <Label>Company Name</Label>
          <select className={fieldClass} value={company} onChange={(e) => { setCompany(e.target.value); setSrNo(""); setMrNo(""); setView(null); }}>
            <option value="">Choose company</option>
            {(companiesQuery.data ?? []).map((name) => <option key={name} value={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Select SI No</Label>
          <select className={fieldClass} value={srNo} onChange={(e) => void pickSr(e.target.value)}>
            <option value="">Choose inward</option>
            {rows.map((row) => <option key={row.srNo} value={row.srNo}>{row.srNo}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Date</Label>
          <Input type="date" value={date} onChange={(e) => setDate(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>Select Report Type</Label>
          <select className={fieldClass} value={reportType} onChange={(e) => setReportType(e.target.value)}>
            {REPORT_TYPES.map((name) => <option key={name}>{name}</option>)}
            {reportType && !REPORT_TYPES.includes(reportType) && <option>{reportType}</option>}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Select MRN No</Label>
          <select className={fieldClass} value={mrNo} onChange={(e) => {
            const next = e.target.value;
            setMrNo(next);
            const match = rows.find((row) => row.mrNo === next);
            if (match) setSrNo(match.srNo);
          }}>
            <option value="">Choose MRN</option>
            {rows.map((row) => <option key={`${row.srNo}-${row.mrNo}`} value={row.mrNo}>{row.mrNo}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Year</Label>
          <select className={fieldClass} value={year} onChange={(e) => setYear(e.target.value)}>
            <option value="">All years</option>
            {(yearsQuery.data ?? []).map((name) => <option key={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5 sm:col-span-3">
          <Label>{kind === "cancellation" ? "Reason for Cancellation" : "Reason for Modification"}</Label>
          <textarea className="min-h-20 w-full rounded-md border border-input bg-background px-3 py-2 text-sm" value={reason} onChange={(e) => setReason(e.target.value)} />
        </div>
        {kind === "modification" && (
          <div className="space-y-1.5 sm:col-span-3">
            <Label>Things to be Modified</Label>
            <textarea className="min-h-20 w-full rounded-md border border-input bg-background px-3 py-2 text-sm" value={things} onChange={(e) => setThings(e.target.value)} />
          </div>
        )}
      </div>
      <div className="flex flex-wrap gap-2">
        <Button type="button" variant="outline" disabled={!srNo} onClick={() => void viewMrn()}>View MRN</Button>
        <Button type="button" variant="outline" onClick={initialize}>Initialize</Button>
        <Button type="button" disabled={busy || !company || !srNo || !reason.trim() || requestSr > 0} onClick={() => void save()}>Save</Button>
        <Button type="button" variant="outline" disabled={busy || requestSr <= 0 || !reason.trim()} onClick={() => void update()}>Update</Button>
        <Button type="button" variant="outline" disabled={busy || requestSr <= 0} onClick={() => void remove()}>Delete</Button>
      </div>
      {view && (
        <div className="space-y-2 rounded-lg border border-border p-4">
          <h2 className="text-sm font-medium">View MRN</h2>
          <div className="grid gap-2 text-sm sm:grid-cols-3">
            <p>Store Inwards No: {view.srNo}</p>
            <p>MRN: {view.mrNo}</p>
            <p>Party: {view.partyName}</p>
            <p>Bill No: {view.billNo}</p>
            <p>Challan No: {view.challanNo}</p>
            <p>Date: {view.sysDate ?? ""}</p>
            <p>Bill Date: {view.billDate ?? ""}</p>
            <p>Year: {view.year}</p>
            <p>Godown: {view.godownName}</p>
            <p>Category: {view.category || "—"}</p>
            <p>Sub-Category: {view.subCategory || "—"}</p>
            <p>Status: {view.cancel || "Open"}</p>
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
                {view.lines.map((line) => (
                  <tr key={`${line.itemCode}-${line.poNo}`}>
                    <td className="px-2 py-1">{line.itemCode}</td>
                    <td className="px-2 py-1">{line.itemName}</td>
                    <td className="px-2 py-1">{line.unit}</td>
                    <td className="px-2 py-1">{line.acceptedQty}</td>
                    <td className="px-2 py-1">{line.poNo}</td>
                    <td className="px-2 py-1">{line.godownName || view.godownName}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}
      <div className="overflow-x-auto rounded-lg border border-border">
        <table className="w-full text-sm">
          <thead>
            <tr className="text-left text-xs text-muted-foreground">
              <th className="px-2 py-2">CompanyName</th>
              <th className="px-2 py-2">RequestDate</th>
              <th className="px-2 py-2">ReportType</th>
              <th className="px-2 py-2">MRNNo</th>
              <th className="px-2 py-2">StoreinwardNo</th>
              <th className="px-2 py-2">{kind === "cancellation" ? "ReasonforCancellation" : "ReasonforModification"}</th>
              {kind === "modification" && <th className="px-2 py-2">ThingstobeModified</th>}
              <th className="px-2 py-2">Loginname</th>
              <th className="px-2 py-2">srno</th>
              <th className="px-2 py-2">status</th>
              <th className="px-2 py-2">HODApproval</th>
              <th className="px-2 py-2">HoApproval</th>
            </tr>
          </thead>
          <tbody>
            {requests.length === 0 && (
              <tr><td className="px-2 py-2 text-muted-foreground" colSpan={kind === "modification" ? 12 : 11}>No request for this company.</td></tr>
            )}
            {requests.map((row) => (
              <tr key={row.srNo} className="cursor-pointer hover:bg-muted/40" onDoubleClick={() => loadRequest(row)}>
                <td className="px-2 py-1">{row.companyName}</td>
                <td className="px-2 py-1">{row.requestDate}</td>
                <td className="px-2 py-1">{row.reportType}</td>
                <td className="px-2 py-1">{row.mrNo}</td>
                <td className="px-2 py-1">{row.storeInwardNo}</td>
                <td className="px-2 py-1">{row.reason}</td>
                {kind === "modification" && <td className="px-2 py-1">{row.thingsToModify}</td>}
                <td className="px-2 py-1">{row.loginName}</td>
                <td className="px-2 py-1">{row.srNo}</td>
                <td className="px-2 py-1">{row.status}</td>
                <td className="px-2 py-1">{row.hodApproval}</td>
                <td className="px-2 py-1">{row.hoApproval}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="text-xs text-muted-foreground">Double-click a request row to load it, then Update or Delete.</p>
    </div>
  );
}
