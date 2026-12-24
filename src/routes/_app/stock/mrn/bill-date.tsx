import { useEffect, useState } from "react";
import { createFileRoute, Link } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { changeMrnBillDate, getMrnBillDateList, getMrnCompanies, getMrnYears } from "@/lib/mrn-api";

export const Route = createFileRoute("/_app/stock/mrn/bill-date")({
  head: () => ({ meta: [{ title: "Store Inwards Bill Date Change" }] }),
  component: BillDatePage,
});

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm";

function BillDatePage() {
  const [company, setCompany] = useState("");
  const [year, setYear] = useState("");
  const [srNo, setSrNo] = useState("");
  const [mrNo, setMrNo] = useState("");
  const [billDate, setBillDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [challanDate, setChallanDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [busy, setBusy] = useState(false);
  const companiesQuery = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies });
  const yearsQuery = useQuery({ queryKey: ["mrn-years"], queryFn: getMrnYears });
  const listQuery = useQuery({
    queryKey: ["mrn-bill-date-list", company, year],
    queryFn: () => getMrnBillDateList(company, year),
    enabled: company.length > 0,
  });

  useEffect(() => {
    if (!year && (yearsQuery.data?.[0] || listQuery.data?.years[0]))
      setYear(yearsQuery.data?.[0] || listQuery.data?.years[0] || "");
  }, [year, yearsQuery.data, listQuery.data]);

  function pickSr(next: string) {
    setSrNo(next);
    const row = listQuery.data?.rows.find((item) => item.srNo === next);
    if (!row) return;
    setMrNo(row.mrNo);
    if (row.billDate) setBillDate(row.billDate);
    if (row.challanDate) setChallanDate(row.challanDate);
  }

  function pickMr(next: string) {
    setMrNo(next);
    const row = listQuery.data?.rows.find((item) => item.mrNo === next);
    if (!row) return;
    setSrNo(row.srNo);
    if (row.billDate) setBillDate(row.billDate);
    if (row.challanDate) setChallanDate(row.challanDate);
  }

  async function save() {
    setBusy(true);
    try {
      toast.success(await changeMrnBillDate(srNo, company, billDate, challanDate));
      await listQuery.refetch();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  const rows = listQuery.data?.rows ?? [];

  return (
    <div className="mx-auto max-w-3xl space-y-4">
      <Link to="/stock/mrn" className="inline-flex items-center gap-1 text-sm text-muted-foreground">
        <ArrowLeft className="h-4 w-4" /> MRN hub
      </Link>
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Store Inwards Bill Date Change</h1>
        <p className="mt-1 text-sm text-muted-foreground">FrmStoreInwardsBillDateChange. Updates bill date and challan date on a saved inward.</p>
      </div>
      <div className="grid gap-3 rounded-lg border border-border p-4 sm:grid-cols-2">
        <div className="space-y-1.5">
          <Label>Company Name</Label>
          <select className={fieldClass} value={company} onChange={(e) => { setCompany(e.target.value); setSrNo(""); setMrNo(""); }}>
            <option value="">Choose company</option>
            {(companiesQuery.data ?? []).map((name) => <option key={name} value={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Year</Label>
          <select className={fieldClass} value={year} onChange={(e) => setYear(e.target.value)}>
            <option value="">All years</option>
            {(listQuery.data?.years ?? yearsQuery.data ?? []).map((name) => <option key={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Store Inward No</Label>
          <select className={fieldClass} value={srNo} onChange={(e) => pickSr(e.target.value)}>
            <option value="">Choose inward</option>
            {rows.map((row) => <option key={row.srNo} value={row.srNo}>{row.srNo}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>MRN No</Label>
          <select className={fieldClass} value={mrNo} onChange={(e) => pickMr(e.target.value)}>
            <option value="">Choose MRN</option>
            {rows.map((row) => <option key={`${row.srNo}-${row.mrNo}`} value={row.mrNo}>{row.mrNo}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Bill Date</Label>
          <Input type="date" value={billDate} onChange={(e) => setBillDate(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>Challan Date</Label>
          <Input type="date" value={challanDate} onChange={(e) => setChallanDate(e.target.value)} />
        </div>
      </div>
      <Button type="button" disabled={busy || !srNo || !company} onClick={() => void save()}>Update</Button>
    </div>
  );
}
