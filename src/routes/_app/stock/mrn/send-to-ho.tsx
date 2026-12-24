import { useState } from "react";
import { createFileRoute, Link } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { getMrnCompanies, getMrnSendHo, saveMrnSendHo, type MrnSendHoRow } from "@/lib/mrn-api";

export const Route = createFileRoute("/_app/stock/mrn/send-to-ho")({
  head: () => ({ meta: [{ title: "Send MRN to HO" }] }),
  component: SendToHoPage,
});

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm";

const REPORT_TYPES = ["General", "Raw Material", "JOB IN", "JOB OUT", "OTHER"];

function SendToHoPage() {
  const today = new Date().toISOString().slice(0, 10);
  const [company, setCompany] = useState("");
  const [reportType, setReportType] = useState("Raw Material");
  const [from, setFrom] = useState(today);
  const [to, setTo] = useState(today);
  const [courierDate, setCourierDate] = useState(today);
  const [rows, setRows] = useState<MrnSendHoRow[]>([]);
  const [busy, setBusy] = useState(false);
  const companiesQuery = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies });

  async function load() {
    setBusy(true);
    try {
      setRows(await getMrnSendHo(company, reportType, from, to));
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  async function save() {
    setBusy(true);
    try {
      toast.success(await saveMrnSendHo(company, rows, courierDate));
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
        <h1 className="text-2xl font-semibold tracking-tight">Send MRN to HO</h1>
        <p className="mt-1 text-sm text-muted-foreground">frmUpdateAccounHeadofMRN. Set the account head and send flag for each inward.</p>
      </div>
      <div className="grid gap-3 rounded-lg border border-border p-4 sm:grid-cols-3">
        <div className="space-y-1.5">
          <Label>Company Name</Label>
          <select className={fieldClass} value={company} onChange={(e) => setCompany(e.target.value)}>
            <option value="">Choose company</option>
            {(companiesQuery.data ?? []).map((name) => <option key={name} value={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Report Type</Label>
          <select className={fieldClass} value={reportType} onChange={(e) => setReportType(e.target.value)}>
            {REPORT_TYPES.map((name) => <option key={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Courier Date</Label>
          <Input type="date" value={courierDate} onChange={(e) => setCourierDate(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>Date From</Label>
          <Input type="date" value={from} onChange={(e) => setFrom(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>To</Label>
          <Input type="date" value={to} onChange={(e) => setTo(e.target.value)} />
        </div>
      </div>
      <div className="flex flex-wrap gap-2">
        <Button type="button" variant="outline" disabled={busy || !company} onClick={() => void load()}>Show</Button>
        <Button type="button" disabled={busy || rows.length === 0} onClick={() => void save()}>Save</Button>
      </div>
      <div className="overflow-x-auto rounded-lg border border-border">
        <table className="w-full text-sm">
          <thead>
            <tr className="text-left text-xs text-muted-foreground">
              <th className="px-2 py-2">SrNo</th>
              <th className="px-2 py-2">MRNo</th>
              <th className="px-2 py-2">Date</th>
              <th className="px-2 py-2">PartyName</th>
              <th className="px-2 py-2">BillNo</th>
              <th className="px-2 py-2">BillAmount</th>
              <th className="px-2 py-2">Account Head</th>
              <th className="px-2 py-2">SendToHO</th>
              <th className="px-2 py-2">CourierDate</th>
              <th className="px-2 py-2">SendTo</th>
            </tr>
          </thead>
          <tbody>
            {rows.length === 0 && (
              <tr><td className="px-2 py-2 text-muted-foreground" colSpan={10}>Show the date range to list inwards.</td></tr>
            )}
            {rows.map((row, index) => (
              <tr key={row.srNo}>
                <td className="px-2 py-1">{row.srNo}</td>
                <td className="px-2 py-1">{row.mrNo}</td>
                <td className="px-2 py-1">{row.date}</td>
                <td className="px-2 py-1">{row.partyName}</td>
                <td className="px-2 py-1">{row.billNo}</td>
                <td className="px-2 py-1">{row.billAmount}</td>
                <td className="px-2 py-1">
                  <Input value={row.accountHead} onChange={(e) => setRows((current) => current.map((item, i) => i === index ? { ...item, accountHead: e.target.value } : item))} />
                </td>
                <td className="px-2 py-1">
                  <select className={fieldClass} value={row.sendTo} onChange={(e) => setRows((current) => current.map((item, i) => i === index ? { ...item, sendTo: e.target.value } : item))}>
                    <option value=""> </option>
                    <option value="yes">yes</option>
                    <option value="no">no</option>
                  </select>
                </td>
                <td className="px-2 py-1">{row.courierDate || courierDate}</td>
                <td className="px-2 py-1">{row.sendTo}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}
