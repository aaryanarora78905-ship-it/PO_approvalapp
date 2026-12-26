import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { useQuery } from "@tanstack/react-query";
import { Calculator, ChevronDown, Loader2, Printer, RefreshCw, RotateCcw, Save } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Dialog, DialogContent, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { Textarea } from "@/components/ui/textarea";
import { useAuth } from "@/lib/auth-context";
import {
  blankInvoice, checkPacking, getBuyerTax, getCommodityTax, getConsignees, getCurrencyValue, getInsurance,
  getInvoice, getInvoices, getLookups, getPackingLists, getPrint, getTcs, getVendorAddress,
  previewInvoicePdf, saveInvoice, updateEway, updateInvoice, type DomesticInvoice, type InvoiceLine,
} from "@/lib/domestic-invoice-api";
import { blankLine, calculateInvoice, FIBCO_COMPANY, OEL_COMPANY } from "@/lib/domestic-invoice-calc";
import { WALK_COMPANY, walkLoadDate } from "@/lib/test-walk";
import { useWalkApply } from "@/lib/test-walk-bus";
import { DesktopOnly, PhoneField, PhoneOnly, PhoneStrip } from "@/components/phone-entry";

const card = "rounded-xl border border-border bg-card shadow-md";

function Field({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <label className="grid gap-1.5 text-sm">
      <span className="text-xs font-medium uppercase tracking-wide text-muted-foreground">{label}</span>
      {children}
    </label>
  );
}

function Picker({ value, options, onChange, placeholder, disabled, compact }: {
  value: string;
  options: string[];
  onChange: (v: string) => void;
  placeholder: string;
  disabled?: boolean;
  compact?: boolean;
}) {
  const [open, setOpen] = useState(false);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const menuRef = useRef<HTMLDivElement>(null);
  const [box, setBox] = useState({ top: 0, left: 0, width: 160, maxHeight: 240 });
  const choices = value && !options.includes(value) ? [value, ...options] : options;

  useLayoutEffect(() => {
    if (!open) return;
    const place = () => {
      const rect = buttonRef.current?.getBoundingClientRect();
      if (!rect) return;
      const gap = 4;
      const measured = menuRef.current?.offsetHeight ?? 0;
      const below = window.innerHeight - rect.bottom - gap;
      const above = rect.top - gap;
      const openUp = measured > below && above > below;
      const maxHeight = Math.max(80, Math.min(240, openUp ? above : below));
      const height = Math.min(measured || maxHeight, maxHeight);
      const width = Math.max(rect.width, 160);
      let left = rect.left;
      if (left + width > window.innerWidth - 8) left = Math.max(8, window.innerWidth - 8 - width);
      const top = openUp ? Math.max(8, rect.top - height - gap) : rect.bottom + gap;
      setBox({ top, left, width, maxHeight });
    };
    const close = (event: MouseEvent) => {
      const target = event.target as Node;
      if (buttonRef.current?.contains(target) || menuRef.current?.contains(target)) return;
      setOpen(false);
    };
    const follow = (event: Event) => {
      if (menuRef.current?.contains(event.target as Node)) return;
      place();
    };
    place();
    document.addEventListener("mousedown", close);
    window.addEventListener("resize", place);
    window.addEventListener("scroll", follow, true);
    return () => {
      document.removeEventListener("mousedown", close);
      window.removeEventListener("resize", place);
      window.removeEventListener("scroll", follow, true);
    };
  }, [open, choices.length]);

  return (
    <>
      <button
        ref={buttonRef}
        type="button"
        disabled={disabled}
        onClick={() => setOpen((current) => !current)}
        className={`flex w-full items-center justify-between gap-2 rounded-md border border-input bg-background text-left text-sm text-foreground shadow-sm hover:border-primary/40 disabled:opacity-50 ${compact ? "h-8 px-2" : "h-9 px-3"}`}
      >
        <span className={`truncate ${value ? "" : "text-muted-foreground"}`}>{value || placeholder}</span>
        <ChevronDown className="h-4 w-4 shrink-0 opacity-60" />
      </button>
      {open && createPortal(
        <div
          ref={menuRef}
          className="fixed z-50 max-h-60 overflow-y-auto rounded-md border border-border bg-popover p-1 text-popover-foreground shadow-lg"
          style={{ top: box.top, left: box.left, width: box.width, maxHeight: box.maxHeight }}
        >
          {choices.length === 0 && <p className="px-2 py-1.5 text-sm text-muted-foreground">Nothing to choose</p>}
          {choices.map((option) => (
            <button
              key={option}
              type="button"
              className={`block w-full rounded px-2 py-1.5 text-left text-sm hover:bg-accent hover:text-accent-foreground ${option === value ? "bg-accent/70" : ""}`}
              onClick={() => {
                onChange(option);
                setOpen(false);
              }}
            >
              {option}
            </button>
          ))}
        </div>,
        document.body,
      )}
    </>
  );
}

function applyLine(line: InvoiceLine, partial: Partial<InvoiceLine>): InvoiceLine {
  const next = { ...line, ...partial };
  const editingWeights = partial.netWt !== undefined || partial.grossWt !== undefined;
  const driving = partial.qty !== undefined || partial.uom !== undefined || partial.itemCode !== undefined;
  if (!editingWeights && driving && next.uom.trim().toLowerCase() === "kgs" && next.qty > 0) {
    next.netWt = next.qty;
    next.grossWt = next.qty;
  }
  return next;
}

function Combo({ value, options, onChange, disabled }: { id?: string; value: string; options: string[]; onChange: (v: string) => void; disabled?: boolean }) {
  return <Picker value={value} options={options} onChange={onChange} placeholder="Select" disabled={disabled} compact />;
}

function DropDown({ value, options, onChange, placeholder }: { value: string; options: string[]; onChange: (v: string) => void; placeholder: string }) {
  return <Picker value={value} options={options} onChange={onChange} placeholder={placeholder} />;
}

export function DomesticInvoiceScreen() {
  const { user } = useAuth();
  const [invoice, setInvoice] = useState<DomesticInvoice>(() => blankInvoice());
  const loadSale = useCallback((qty: number, rate: number, deptt: string, lr: string, itemCode: string, itemDesc: string, pkgs: string) => {
    const date = walkLoadDate();
    const row: InvoiceLine = {
      ...blankLine(), noOfPkg: pkgs, itemCode, itemDesc, commodity: "Laminated fabric",
      deptt, uom: "KGS", hsn: "392690", qty, rate, netWt: qty, grossWt: qty,
    };
    const next = calculateInvoice({
      ...blankInvoice(WALK_COMPANY, "26-27"),
      typeOfInvoice: "Tax Invoice", buyerName: "ZZ Test Buyer", invDate: date,
      lrNo: lr, state: "Gujarat", buyerOrderNo: "ZZ-BO-1", buyerOrderDate: date,
      termsOfPayment: "30 days", department: deptt, transportName: "ZZ Test Transport", lines: [row],
    });
    setInvoice(next);
    void (async () => {
      try {
        const rows = await getPackingLists(WALK_COMPANY);
        const hit = rows.find((item) => Math.abs(item.netWt - qty) < 0.05 && item.partyName === "ZZ Test Buyer");
        if (!hit) return;
        const result = await checkPacking(WALK_COMPANY, qty, [hit.packingListNo || hit.invNo], next.lines);
        setInvoice((current) => ({ ...current, packingListNo: result.packingListNo }));
      } catch {
        /* The packing list can still be selected by hand if it is not ready yet. */
      }
    })();
  }, []);
  useWalkApply([33, 129], useCallback(() => loadSale(1000, 200, "SF", "LR-1", "WIP00023", "PP UL Fabric With UV", "4"), [loadSale]));
  useWalkApply([36, 132], useCallback(() => loadSale(500, 150, "FG", "LR-2", "WIP00003", "FIBC Bags With UV With Liner", "1"), [loadSale]));
  const [editing, setEditing] = useState(false);
  const [busy, setBusy] = useState(false);
  const [loadNo, setLoadNo] = useState("");
  const [packingOpen, setPackingOpen] = useState(false);
  const [packingRows, setPackingRows] = useState<{ no: string; party: string; date: string; net: number; checked: boolean }[]>([]);
  const [consignees, setConsignees] = useState<{ code: string; name: string; city: string; address: string }[]>([]);

  const asOn = invoice.invDate.slice(0, 10);
  const lookups = useQuery({
    queryKey: ["domestic-invoice-lookups", invoice.companyName, asOn],
    queryFn: () => getLookups(invoice.companyName, asOn),
  });
  const numbers = useQuery({
    queryKey: ["domestic-invoice-nos", invoice.companyName, invoice.suffix, invoice.merchantExport],
    queryFn: () => getInvoices(invoice.companyName, invoice.suffix, invoice.merchantExport),
    enabled: Boolean(invoice.companyName && invoice.suffix),
  });

  useEffect(() => {
    if (lookups.error instanceof Error) toast.error(lookups.error.message);
  }, [lookups.error]);

  useEffect(() => {
    const data = lookups.data;
    if (!data) return;
    setInvoice((prev) => ({
      ...prev,
      suffix: prev.suffix || data.years[0] || "",
      currency: prev.currency || data.currencies[0] || "",
      transportName: prev.transportName || data.transporters[0] || "",
      exDuty: prev.exDuty || data.exciseDuty,
      eduCess: prev.eduCess || data.eduCess,
      sheCess: prev.sheCess || data.sheCess,
      oelCvd: prev.oelCvd || data.exciseDuty,
      oelCess1: prev.oelCess1 || data.eduCess,
      oelShe1: prev.oelShe1 || data.sheCess,
    }));
  }, [lookups.data]);

  const priced = useMemo(() => calculateInvoice(invoice), [invoice]);
  const gstEra = new Date(invoice.invDate) > new Date("2017-06-30");
  const showPurchaseReturn = new Date(invoice.invDate) < new Date("2019-01-01");
  const oel = invoice.companyName === OEL_COMPANY;
  const fibco = invoice.companyName === FIBCO_COMPANY;
  const L = lookups.data;

  function patch(partial: Partial<DomesticInvoice>) {
    setInvoice((prev) => ({ ...prev, ...partial }));
  }
  function patchLine(index: number, partial: Partial<InvoiceLine>) {
    setInvoice((prev) => ({
      ...prev,
      lines: prev.lines.map((line, i) => (i === index ? applyLine(line, partial) : line)),
    }));
  }

  async function onCommodity(index: number, name: string) {
    patchLine(index, { commodity: name });
    if (!name || !invoice.companyName) return;
    try {
      const tax = await getCommodityTax(invoice.companyName, name, asOn);
      const sameState = invoice.state.trim().toUpperCase() === (L?.factoryState ?? "").trim().toUpperCase();
      patchLine(index, {
        commodity: name,
        hsn: tax.tariffHeading,
        cgstRate: fibco || invoice.merchantExport || !sameState ? 0 : tax.cgst,
        sgstRate: fibco || invoice.merchantExport || !sameState ? 0 : tax.sgst,
        igstRate: fibco || invoice.merchantExport || sameState ? 0 : tax.igst,
      });
      if (!invoice.tariffHeading) patch({ tariffHeading: tax.tariffHeading });
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Could not load GST rates");
    }
  }

  async function applyInvoiceType(state: string, buyer: string, date: string) {
    if (!state) {
      patch({ typeOfInvoice: "" });
      return;
    }
    const preGst = new Date(date) < new Date("2017-07-01");
    if (!preGst) {
      patch({ typeOfInvoice: "Tax Invoice" });
      return;
    }
    if (state.trim().toUpperCase() !== "GUJARAT") {
      patch({ typeOfInvoice: "Retail Invoice" });
      return;
    }
    if (!buyer) {
      patch({ typeOfInvoice: "Retail Invoice" });
      return;
    }
    try {
      const tax = await getBuyerTax(buyer);
      const registered = tax.isAfTin || tax.vatNo.length >= 11 || tax.gstNo.length >= 11 || tax.newGstNo.length > 12;
      patch({ typeOfInvoice: registered ? "Tax Invoice" : "Retail Invoice" });
    } catch {
      patch({ typeOfInvoice: "Retail Invoice" });
    }
  }

  function onYear(suffix: string) {
    setEditing(false);
    setLoadNo("");
    setInvoice((prev) => ({ ...prev, suffix, invNo: 0, gstInvNo: "", invType: "", despatchNo: "" }));
  }

  function onCompany(companyName: string) {
    setEditing(false);
    setLoadNo("");
    setConsignees([]);
    setInvoice((prev) => ({
      ...prev,
      companyName,
      buyerName: "",
      consigneeName: "",
      consigneeCode: "",
      consigneeCity: "",
      consigneeAddress: "",
      packingListNo: "",
      invNo: 0,
      gstInvNo: "",
      invType: "",
      ...(companyName === FIBCO_COMPANY ? { taxType: "VAT", vat: prev.vat || 5, vatApplicable: "AMOUNT" } : {}),
    }));
  }

  async function onBuyer(name: string) {
    patch({ buyerName: name });
    if (!name) {
      setConsignees([]);
      return;
    }
    try { setConsignees(await getConsignees(name)); } catch { setConsignees([]); }
    if (invoice.state) void applyInvoiceType(invoice.state, name, invoice.invDate);
  }

  async function loadExisting() {
    if (!loadNo) return;
    setBusy(true);
    try {
      const loaded = await getInvoice(Number(loadNo), invoice.companyName, invoice.suffix, invoice.merchantExport);
      if (loaded.marketing) toast.message("This is a marketing invoice. Update it against the order.");
      setInvoice({ ...blankInvoice(), ...loaded, lines: loaded.lines.length ? [...loaded.lines, blankLine()] : [blankLine()] });
      setEditing(true);
      if (loaded.buyerName) setConsignees(await getConsignees(loaded.buyerName));
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Invoice not found");
    } finally {
      setBusy(false);
    }
  }

  async function openPacking() {
    if (!L?.mapPackingList) {
      toast.message("This company does not map packing lists.");
      return;
    }
    const rows = await getPackingLists(invoice.companyName);
    setPackingRows(rows.map((r) => ({
      no: r.packingListNo || r.invNo, party: r.partyName, date: r.despatchDate, net: r.netWt, checked: false,
    })));
    setPackingOpen(true);
  }

  async function acceptPacking() {
    const chosen = packingRows.filter((r) => r.checked);
    const net = priced.lines.reduce((sum, line) => sum + (line.commodity ? line.netWt : 0), 0);
    try {
      const result = await checkPacking(invoice.companyName, net, chosen.map((r) => r.no), priced.lines);
      patch({ packingListNo: result.packingListNo });
      setPackingOpen(false);
      toast.success("Packing list matched.");
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Packing list does not match");
    }
  }

  async function save() {
    const benefit = invoice.availBenefit ? "You have availed benefit 39-A." : "You have not availed benefit 39-A.";
    const ok = window.confirm(`Generate ${invoice.typeOfInvoice || "invoice"} for ${invoice.companyName}?\n${benefit}`);
    if (!ok) return;
    if (L?.mapPackingList && !invoice.packingListNo) {
      toast.error("Select a packing list before saving.");
      return;
    }
    setBusy(true);
    try {
      const body = { ...priced, lines: priced.lines.filter((l) => l.commodity) };
      const result = editing ? await updateInvoice(body, user?.username ?? "") : await saveInvoice(body, user?.username ?? "");
      toast.success(result.message + (result.gstInvNo ? ` GST no ${result.gstInvNo}` : ""));
      setInvoice(blankInvoice(invoice.companyName, invoice.suffix));
      setEditing(false);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Save failed");
    } finally {
      setBusy(false);
    }
  }

  function openPdf(blob: Blob) {
    const url = URL.createObjectURL(blob);
    window.open(url, "_blank", "noopener");
    window.setTimeout(() => URL.revokeObjectURL(url), 60_000);
  }

  async function preview() {
    setBusy(true);
    try {
      const body = { ...priced, lines: priced.lines.filter((line) => line.commodity) };
      openPdf(await previewInvoicePdf(body));
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Could not build the PDF");
    } finally {
      setBusy(false);
    }
  }

  async function recordPrint() {
    if (!invoice.invNo) {
      toast.error("Save or open an invoice before recording a print.");
      return;
    }
    setBusy(true);
    try {
      const doc = await getPrint(invoice.invNo, invoice.companyName, invoice.suffix, invoice.merchantExport, true, user?.username ?? "");
      openPdf(await previewInvoicePdf(doc.invoice.lines?.length ? doc.invoice : priced));
      toast.success(doc.alreadyPrinted ? "Extra copy recorded." : "Original print recorded. The invoice can no longer be edited.");
      if (!doc.alreadyPrinted) patch({ printed: true });
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Print failed");
    } finally {
      setBusy(false);
    }
  }

  function initialize() {
    setEditing(false);
    setLoadNo("");
    setConsignees([]);
    setInvoice({
      ...blankInvoice(invoice.companyName, L?.years[0] ?? invoice.suffix),
      ...(invoice.companyName === FIBCO_COMPANY ? { taxType: "VAT", vat: 5, vatApplicable: "AMOUNT" } : {}),
      currency: L?.currencies[0] ?? "",
      transportName: L?.transporters[0] ?? "",
      exDuty: L?.exciseDuty ?? 0,
      eduCess: L?.eduCess ?? 0,
      sheCess: L?.sheCess ?? 0,
      oelCvd: L?.exciseDuty ?? 0,
      oelCess1: L?.eduCess ?? 0,
      oelShe1: L?.sheCess ?? 0,
    });
  }

  const lineHeads: { label: string; width: number }[] = [
    { label: "Pkg", width: 130 },
    { label: "Main group", width: 180 },
    { label: "Group", width: 170 },
    { label: "Sub group", width: 170 },
    { label: "Item", width: 240 },
    { label: "Commodity", width: 220 },
    { label: "Description", width: 280 },
    { label: "Deptt", width: 150 },
    { label: "UOM", width: 110 },
    { label: "HSN", width: 140 },
    { label: "Qty", width: 130 },
    { label: "Rate", width: 150 },
    { label: "Total", width: 160 },
    ...(fibco
      ? [{ label: "VAT %", width: 110 }, { label: "VAT", width: 150 }]
      : [
          { label: "CGST %", width: 110 },
          { label: "CGST", width: 140 },
          { label: "SGST %", width: 110 },
          { label: "SGST", width: 140 },
          { label: "IGST %", width: 110 },
          { label: "IGST", width: 140 },
        ]),
    { label: "Net", width: 130 },
    { label: "Gross", width: 130 },
    { label: "Non qty", width: 130 },
    { label: "Qty remarks", width: 220 },
    { label: "Commodity remarks", width: 240 },
  ];

  return (
    <div className="space-y-5">
      <header className={`${card} flex flex-wrap items-center justify-between gap-4 border-t-4 border-t-primary p-5`}>
        <div>
          <h1 className="text-2xl font-semibold tracking-tight">Domestic Invoice</h1>
          <p className="mt-1 text-sm text-muted-foreground">
            Choose the invoice year before opening a saved invoice. It is stored with the invoice.
            {invoice.gstInvNo || invoice.invType ? ` Printed number ${invoice.gstInvNo || invoice.invType}.` : ""}
          </p>
        </div>
        <div className="flex gap-2">
          <Button variant="outline" disabled={busy} onClick={() => void preview()}><Printer className="mr-2 h-4 w-4" />Preview PDF</Button>
          <Button variant="outline" disabled={busy || !invoice.invNo} onClick={() => void recordPrint()}>Record print</Button>
        </div>
      </header>

      <div className={`${card} grid gap-4 p-5 md:grid-cols-4`}>
        <Field label="Company"><DropDown value={invoice.companyName} options={L?.companies ?? []} placeholder={lookups.isFetching ? "Loading companies" : "Select company"} onChange={onCompany} /></Field>
        <Field label="Year"><DropDown value={invoice.suffix} options={L?.years ?? []} placeholder={lookups.isFetching ? "Loading years" : "Select year"} onChange={onYear} /></Field>
        <Field label="Type of invoice"><DropDown value={invoice.typeOfInvoice} options={["Tax Invoice", "Retail Invoice"]} placeholder="Select type" onChange={(typeOfInvoice) => patch({ typeOfInvoice })} /></Field>
        <Field label="Buyer"><DropDown value={invoice.buyerName} options={L?.buyers ?? []} placeholder={lookups.isFetching ? "Loading buyers" : invoice.companyName ? "Select buyer" : "Company is required first"} onChange={(v) => void onBuyer(v)} /></Field>
        <Field label="Inv no">
          <div className="flex gap-2">
            <Input value={editing ? String(invoice.invNo) : loadNo} onChange={(e) => setLoadNo(e.target.value)} list="inv-nos" />
            <datalist id="inv-nos">{(numbers.data ?? []).map((n) => <option key={n} value={n} />)}</datalist>
            <Button type="button" variant="secondary" onClick={() => void loadExisting()}>Open</Button>
          </div>
        </Field>
        <Field label="Inv date"><Input type="date" value={invoice.invDate.slice(0, 10)} onChange={(e) => { patch({ invDate: e.target.value }); if (invoice.state) void applyInvoiceType(invoice.state, invoice.buyerName, e.target.value); }} /></Field>
        <Field label="Delivery order no"><Input value={invoice.delChallanNo} onChange={(e) => patch({ delChallanNo: e.target.value })} /></Field>
        <Field label="Order date"><Input type="date" value={invoice.delChallanDate.slice(0, 10)} onChange={(e) => patch({ delChallanDate: e.target.value })} /></Field>
        <Field label="LR no"><Input value={invoice.lrNo} onChange={(e) => patch({ lrNo: e.target.value })} /></Field>
        <Field label="LR date"><Input type="date" value={invoice.lrDate.slice(0, 10)} onChange={(e) => patch({ lrDate: e.target.value })} /></Field>
        <Field label="Despatch no"><Input readOnly value={invoice.despatchNo} /></Field>
        <Field label="Despatch date"><Input type="date" value={invoice.despatchDate.slice(0, 10)} onChange={(e) => patch({ despatchDate: e.target.value })} /></Field>
        <Field label="E-way no">
          <div className="flex gap-2">
            <Input value={invoice.ewayNo} onChange={(e) => patch({ ewayNo: e.target.value })} />
            <Button type="button" variant="secondary" disabled={!invoice.invNo} onClick={() => void updateEway(invoice.invNo, invoice.companyName, invoice.suffix, invoice.ewayNo).then(() => toast.success("E-way updated")).catch((e) => toast.error(e.message))}>Update</Button>
          </div>
        </Field>
        <Field label="Packing list">
          <p className="mb-1 text-xs text-muted-foreground">Saving the map takes these kg off Despatch. Changing the list puts the old one back.</p>
          <div className="flex gap-2">
            <Input readOnly value={invoice.packingListNo} />
            <Button type="button" variant="secondary" onClick={() => void openPacking()}>Select</Button>
          </div>
        </Field>
        <label className="flex items-end gap-2 pb-2 text-sm"><Checkbox checked={invoice.directExport} onCheckedChange={(v) => patch({ directExport: v === true })} />Is direct export</label>
      </div>

      <PhoneOnly className="space-y-3">
        {invoice.lines.map((line, index) => (
          <PhoneStrip key={index} title={`Line ${index + 1}`}>
            <PhoneField label="Item" wide>
              <Combo id={`phone-it${index}`} value={L?.items.find((i) => i.code === line.itemCode)?.name ?? line.itemCode} options={(L?.items ?? []).map((i) => i.name)} onChange={(itemName) => {
                const item = L?.items.find((i) => i.name === itemName);
                const uom = item?.unit ? (L?.units ?? []).find((u) => u.toLowerCase() === item.unit!.toLowerCase()) ?? item.unit.toUpperCase() : "";
                const commodity = item?.commodity ? (L?.commodities ?? []).find((c) => c.name.toLowerCase() === item.commodity!.toLowerCase())?.name ?? "" : "";
                setInvoice((prev) => {
                  const lines = prev.lines.map((row, i) => i === index ? applyLine(row, {
                    itemCode: item?.code ?? "", itemDesc: item?.name ?? row.itemDesc, mainGroup: item?.deptt || row.mainGroup,
                    deptt: item?.deptt || row.deptt, groupName: item?.groupName || row.groupName,
                    subGroup: item?.subGroupName || row.subGroup, uom: uom || row.uom, hsn: row.hsn || item?.hsn || "",
                  }) : row);
                  return { ...prev, lines: index === prev.lines.length - 1 ? [...lines, blankLine()] : lines };
                });
                if (commodity && !line.commodity) void onCommodity(index, commodity);
              }} />
            </PhoneField>
            <PhoneField label="Commodity" wide>
              <Combo id={`phone-cm${index}`} value={line.commodity} options={(L?.commodities ?? []).map((c) => c.name)} onChange={(v) => void onCommodity(index, v)} />
            </PhoneField>
            <PhoneField label="Qty">
              <Input type="number" value={line.qty || ""} onChange={(e) => patchLine(index, { qty: Number(e.target.value) })} />
            </PhoneField>
            <PhoneField label="Rate">
              <Input type="number" value={line.rate || ""} onChange={(e) => patchLine(index, { rate: Number(e.target.value) })} />
            </PhoneField>
            <PhoneField label="Amount">
              <p className="phone-read">{priced.lines[index]?.amount.toFixed(2)}</p>
            </PhoneField>
            <PhoneField label="Unit">
              <Combo id={`phone-u${index}`} value={line.uom} options={L?.units ?? []} onChange={(uom) => patchLine(index, { uom })} />
            </PhoneField>
            <PhoneField label="Net wt">
              <Input type="number" value={line.netWt || ""} onChange={(e) => patchLine(index, { netWt: Number(e.target.value) })} />
            </PhoneField>
            <PhoneField label="Packages">
              <Input value={line.noOfPkg} onChange={(e) => patchLine(index, { noOfPkg: e.target.value })} />
            </PhoneField>
            {!fibco && (
              <>
                <PhoneField label="CGST %">
                  <Input type="number" value={line.cgstRate || ""} onChange={(e) => patchLine(index, { cgstRate: Number(e.target.value) })} />
                </PhoneField>
                <PhoneField label="SGST %">
                  <Input type="number" value={line.sgstRate || ""} onChange={(e) => patchLine(index, { sgstRate: Number(e.target.value) })} />
                </PhoneField>
                <PhoneField label="IGST %">
                  <Input type="number" value={line.igstRate || ""} onChange={(e) => patchLine(index, { igstRate: Number(e.target.value) })} />
                </PhoneField>
              </>
            )}
          </PhoneStrip>
        ))}
      </PhoneOnly>
      <DesktopOnly>
      <div className={`${card} overflow-x-auto`}>
        <table className="w-max border-collapse text-sm [&_input]:h-8 [&_input]:!w-auto [&_input]:min-w-full [&_input]:text-center [&_input]:[field-sizing:content] [&_select]:h-8 [&_td]:px-1.5 [&_td]:py-1.5 [&_td]:text-center [&_td]:align-middle">
          <colgroup>
            {lineHeads.map((column) => <col key={column.label} style={{ width: column.width }} />)}
          </colgroup>
          <thead className="bg-muted">
            <tr>
              {lineHeads.map((column) => (
                <th
                  key={column.label}
                  style={{ minWidth: column.width }}
                  className="whitespace-nowrap border-b border-border bg-muted px-2 py-2.5 text-center text-xs font-semibold uppercase tracking-wide text-muted-foreground"
                >
                  {column.label}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {invoice.lines.map((line, index) => (
              <tr key={index} className="border-b border-border/70 odd:bg-background even:bg-muted/30 hover:bg-primary/5">
                <td><Input value={line.noOfPkg} onChange={(e) => patchLine(index, { noOfPkg: e.target.value })} /></td>
                <td><Combo id={`mg${index}`} value={line.mainGroup} options={L?.mainGroups ?? []} onChange={(mainGroup) => patchLine(index, { mainGroup })} /></td>
                <td><Combo id={`g${index}`} value={line.groupName} options={(L?.groups ?? []).filter((g) => !line.mainGroup || g.deptt === line.mainGroup).map((g) => g.groupName)} onChange={(groupName) => patchLine(index, { groupName })} /></td>
                <td><Combo id={`sg${index}`} value={line.subGroup} options={(L?.subGroups ?? []).filter((g) => !line.groupName || g.groupName === line.groupName).map((g) => g.subGroupName)} onChange={(subGroup) => patchLine(index, { subGroup })} /></td>
                <td><Combo id={`it${index}`} value={L?.items.find((i) => i.code === line.itemCode)?.name ?? line.itemCode} options={(L?.items ?? []).map((i) => i.name)} onChange={(itemName) => {
                  const item = L?.items.find((i) => i.name === itemName);
                  const uom = item?.unit ? (L?.units ?? []).find((u) => u.toLowerCase() === item.unit!.toLowerCase()) ?? item.unit.toUpperCase() : "";
                  const commodity = item?.commodity ? (L?.commodities ?? []).find((c) => c.name.toLowerCase() === item.commodity!.toLowerCase())?.name ?? "" : "";
                  setInvoice((prev) => {
                    const lines = prev.lines.map((row, i) => i === index ? applyLine(row, {
                      itemCode: item?.code ?? "", itemDesc: item?.name ?? row.itemDesc, mainGroup: item?.deptt || row.mainGroup,
                      deptt: item?.deptt || row.deptt, groupName: item?.groupName || row.groupName,
                      subGroup: item?.subGroupName || row.subGroup, uom: uom || row.uom, hsn: row.hsn || item?.hsn || "",
                    }) : row);
                    return { ...prev, lines: index === prev.lines.length - 1 ? [...lines, blankLine()] : lines };
                  });
                  if (commodity && !line.commodity) void onCommodity(index, commodity);
                }} /></td>
                <td><Combo id={`cm${index}`} value={line.commodity} options={(L?.commodities ?? []).map((c) => c.name)} onChange={(v) => void onCommodity(index, v)} /></td>
                <td><Input value={line.itemDesc} onChange={(e) => patchLine(index, { itemDesc: e.target.value })} /></td>
                <td><Combo id={`dp${index}`} value={line.deptt} options={L?.departments ?? []} onChange={(deptt) => patchLine(index, { deptt })} /></td>
                <td><Combo id={`u${index}`} value={line.uom} options={L?.units ?? []} onChange={(uom) => patchLine(index, { uom })} /></td>
                <td><Input value={line.hsn} onChange={(e) => patchLine(index, { hsn: e.target.value })} /></td>
                <td><Input type="number" value={line.qty || ""} onChange={(e) => patchLine(index, { qty: Number(e.target.value) })} /></td>
                <td><Input type="number" value={line.rate || ""} onChange={(e) => patchLine(index, { rate: Number(e.target.value) })} /></td>
                <td className="whitespace-nowrap px-2 text-center font-medium tabular-nums">{priced.lines[index]?.amount.toFixed(2)}</td>
                {fibco ? <>
                  <td>{index === 0 ? <Input type="number" value={invoice.vat || ""} onChange={(e) => patch({ vat: Number(e.target.value), taxType: "VAT" })} /> : null}</td>
                  <td className="whitespace-nowrap px-2 text-center font-medium tabular-nums">{index === 0 ? priced.vatAmt.toFixed(2) : ""}</td>
                </> : <>
                  <td><Input type="number" value={line.cgstRate || ""} onChange={(e) => patchLine(index, { cgstRate: Number(e.target.value) })} /></td>
                  <td className="whitespace-nowrap px-2 text-center tabular-nums">{priced.lines[index]?.cgstAmt.toFixed(2)}</td>
                  <td><Input type="number" value={line.sgstRate || ""} onChange={(e) => patchLine(index, { sgstRate: Number(e.target.value) })} /></td>
                  <td className="whitespace-nowrap px-2 text-center tabular-nums">{priced.lines[index]?.sgstAmt.toFixed(2)}</td>
                  <td><Input type="number" value={line.igstRate || ""} onChange={(e) => patchLine(index, { igstRate: Number(e.target.value) })} /></td>
                  <td className="whitespace-nowrap px-2 text-center tabular-nums">{priced.lines[index]?.igstAmt.toFixed(2)}</td>
                </>}
                <td><Input type="number" value={line.netWt || ""} onChange={(e) => patchLine(index, { netWt: Number(e.target.value) })} /></td>
                <td><Input type="number" value={line.grossWt || ""} onChange={(e) => patchLine(index, { grossWt: Number(e.target.value) })} /></td>
                <td><Input type="number" value={line.nonDisplayQty || ""} onChange={(e) => patchLine(index, { nonDisplayQty: Number(e.target.value) })} /></td>
                <td><Input value={line.qtyRemarks} onChange={(e) => patchLine(index, { qtyRemarks: e.target.value })} /></td>
                <td><Input value={line.commodityRemarks} onChange={(e) => patchLine(index, { commodityRemarks: e.target.value })} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      </DesktopOnly>

      <section className={`${card} p-5`}>
      <Tabs defaultValue="transport">
        <TabsList className="mb-4 h-auto flex-wrap bg-muted/80 p-1">
          <TabsTrigger value="transport">Transport</TabsTrigger>
          <TabsTrigger value="sales">Sales order</TabsTrigger>
          <TabsTrigger value="tax">Taxation</TabsTrigger>
          <TabsTrigger value="remarks">Remarks</TabsTrigger>
          <TabsTrigger value="currency">Currency</TabsTrigger>
          <TabsTrigger value="consignee">Consignee</TabsTrigger>
          <TabsTrigger value="other">Other tax</TabsTrigger>
          <TabsTrigger value="merchant">Merchant export</TabsTrigger>
        </TabsList>
        <TabsContent value="transport" className="mt-0 grid gap-4 md:grid-cols-3">
          <Field label="Transporter"><Combo id="tr" value={invoice.transportName} options={L?.transporters ?? []} onChange={(transportName) => patch({ transportName })} /></Field>
          <Field label="Vehicle no"><Combo id="vh" value={invoice.vehicleNo} options={L?.vehicles ?? []} onChange={(vehicleNo) => patch({ vehicleNo })} /></Field>
          <Field label="Vehicle date"><Input type="date" value={invoice.vehicleDate.slice(0, 10)} onChange={(e) => patch({ vehicleDate: e.target.value })} /></Field>
          <Field label="Place of supply"><Combo id="dest" value={invoice.destination} options={L?.destinations ?? []} onChange={(destination) => patch({ destination })} /></Field>
          <div className="md:col-span-3">
            <Field label="Terms of delivery"><Textarea className="min-h-24" value={invoice.termsOfDelivery} onChange={(e) => patch({ termsOfDelivery: e.target.value })} /></Field>
          </div>
          <Field label="State"><Combo id="st" value={invoice.state} options={L?.states ?? []} onChange={(state) => { patch({ state }); void applyInvoiceType(state, invoice.buyerName, invoice.invDate); }} /></Field>
          <Field label="Mobile"><Input value={invoice.mobileNo} onChange={(e) => patch({ mobileNo: e.target.value })} /></Field>
          <Field label="Date and time of invoice"><Input type="datetime-local" value={invoice.invoiceDateTime.slice(0, 16)} onChange={(e) => patch({ invoiceDateTime: e.target.value })} /></Field>
          <Field label="Date and time of removal"><Input type="datetime-local" value={invoice.removalDateTime.slice(0, 16)} onChange={(e) => patch({ removalDateTime: e.target.value })} /></Field>
        </TabsContent>
        <TabsContent value="sales" className="mt-0 grid gap-4 md:grid-cols-3">
          <Field label="Buyer order no"><Input value={invoice.buyerOrderNo} onChange={(e) => patch({ buyerOrderNo: e.target.value })} /></Field>
          <Field label="Buyer order date"><Input type="date" value={invoice.buyerOrderDate.slice(0, 10)} onChange={(e) => patch({ buyerOrderDate: e.target.value })} /></Field>
          <Field label="Terms of payment"><Combo id="pay" value={invoice.termsOfPayment} options={L?.paymentTerms ?? []} onChange={(termsOfPayment) => patch({ termsOfPayment })} /></Field>
          <Field label="Department"><Combo id="dept" value={invoice.department} options={L?.departments ?? []} onChange={(department) => patch({ department })} /></Field>
          <Field label="Account head"><Combo id="ah" value={invoice.accountHead} options={L?.accountHeads ?? []} onChange={async (accountHead) => {
            patch({ accountHead });
            const commodity = invoice.lines.find((l) => l.commodity)?.commodity ?? "";
            if (commodity) {
              const tcs = await getTcs(invoice.companyName, accountHead, commodity, asOn);
              patch({ accountHead, tcsPercent: tcs.rate });
            }
          }} /></Field>
          <Field label="T. heading"><Input readOnly value={invoice.tariffHeading} /></Field>
          <label className="flex items-center gap-2 text-sm"><Checkbox checked={invoice.insurance} onCheckedChange={async (v) => {
            const insurance = v === true;
            let insurancePolicyNo = invoice.insurancePolicyNo;
            if (insurance) insurancePolicyNo = (await getInsurance(invoice.companyName)).policyNo ?? "";
            patch({ insurance, insurancePolicyNo });
          }} />Insurance</label>
          {invoice.insurance && <Field label="Policy no"><Input value={invoice.insurancePolicyNo} onChange={(e) => patch({ insurancePolicyNo: e.target.value })} /></Field>}
          {showPurchaseReturn && <label className="flex items-center gap-2 text-sm"><Checkbox checked={invoice.purchaseReturn} onCheckedChange={(v) => patch({ purchaseReturn: v === true })} />Purchase return</label>}
          {invoice.directExport && <>
            <Field label="Advance lic no"><Input value={invoice.advanceLicNo} onChange={(e) => patch({ advanceLicNo: e.target.value })} /></Field>
            <Field label="LUT bond no"><Combo id="ut" value={invoice.utBondNo} options={L?.utBonds ?? []} onChange={(utBondNo) => patch({ utBondNo })} /></Field>
            <Field label="ARE1 no"><Input value={invoice.are1No} onChange={(e) => patch({ are1No: e.target.value })} /></Field>
          </>}
        </TabsContent>
        <TabsContent value="tax" className="mt-0 grid gap-4 md:grid-cols-3">
          <Field label="Ex. duty %"><Input type="number" value={invoice.exDuty} onChange={(e) => patch({ exDuty: Number(e.target.value) })} /></Field>
          <Field label="Edu cess %"><Input type="number" value={invoice.eduCess} onChange={(e) => patch({ eduCess: Number(e.target.value) })} /></Field>
          <Field label="Sec. hi. edu. cess %"><Input type="number" value={invoice.sheCess} onChange={(e) => patch({ sheCess: Number(e.target.value) })} /></Field>
          {!gstEra && <Field label="Type"><Combo id="taxtype" value={invoice.taxType} options={["VAT", "CST"]} onChange={(taxType) => patch({ taxType, addVat: taxType === "CST" ? 0 : invoice.addVat })} /></Field>}
          <Field label={invoice.taxType === "CST" ? "CST %" : "VAT %"}><Input type="number" value={invoice.vat} onChange={(e) => patch({ vat: Number(e.target.value) })} /></Field>
          {fibco && <Field label="VAT amount"><Input readOnly value={priced.vatAmt.toFixed(2)} /></Field>}
          {!gstEra && invoice.taxType !== "CST" && <Field label="Add VAT %"><Input type="number" value={invoice.addVat} onChange={(e) => patch({ addVat: Number(e.target.value) })} /></Field>}
          <Field label="Excise"><Combo id="exapp" value={invoice.exciseApplicable} options={["NIL", "AMOUNT"]} onChange={(exciseApplicable) => patch({ exciseApplicable })} /></Field>
          <Field label="VAT"><Combo id="vatapp" value={invoice.vatApplicable} options={["NIL", "AMOUNT"]} onChange={(vatApplicable) => patch({ vatApplicable })} /></Field>
          {invoice.exciseApplicable === "NIL" && <Field label="Excise nil remarks"><Input value={invoice.exciseNilRemarks} onChange={(e) => patch({ exciseNilRemarks: e.target.value })} /></Field>}
          {invoice.vatApplicable === "NIL" && <Field label="VAT nil remarks"><Input value={invoice.vatNilRemarks} onChange={(e) => patch({ vatNilRemarks: e.target.value })} /></Field>}
          <Field label="Freight"><Input type="number" value={invoice.freight} onChange={(e) => patch({ freight: Number(e.target.value) })} /></Field>
          <Field label="TCS %"><Input type="number" value={invoice.tcsPercent} onChange={(e) => patch({ tcsPercent: Number(e.target.value) })} /></Field>
          <label className="flex items-center gap-2 text-sm"><Checkbox checked={invoice.gstAfterFreight} onCheckedChange={(v) => patch({ gstAfterFreight: v === true })} />GST calculation after freight</label>
        </TabsContent>
        <TabsContent value="remarks" className="mt-0 grid gap-4">
          <Field label="Remarks"><Input value={invoice.remarks} onChange={(e) => patch({ remarks: e.target.value })} /></Field>
          <Field label="Freight remarks"><Input value={invoice.freightRemarks} onChange={(e) => patch({ freightRemarks: e.target.value })} /></Field>
          <label className="flex items-center gap-2 text-sm"><Checkbox checked={invoice.igstNilNotification} onCheckedChange={(v) => patch({ igstNilNotification: v === true })} />IGST nil against notification 33/2015-2020 dated 13.10.2017</label>
        </TabsContent>
        <TabsContent value="currency" className="mt-0 grid gap-4 md:grid-cols-3">
          <Field label="Currency"><Combo id="cur" value={invoice.currency} options={L?.currencies ?? []} onChange={async (currency) => {
            const value = await getCurrencyValue(currency);
            patch({ currency, currencyValue: String(value.value) });
          }} /></Field>
          <Field label="Currency value"><Input value={invoice.currencyValue} onChange={(e) => patch({ currencyValue: e.target.value })} /></Field>
          <label className="flex items-center gap-2 text-sm"><Checkbox checked={invoice.availBenefit} onCheckedChange={(v) => patch({ availBenefit: v === true })} />Avail benefit 39-A</label>
          {invoice.availBenefit && <Field label="UT bond details"><Input value={invoice.utBondDetails} onChange={(e) => patch({ utBondDetails: e.target.value })} /></Field>}
        </TabsContent>
        <TabsContent value="consignee" className="mt-0 grid gap-4 md:grid-cols-2">
          <Field label="Consignee"><Combo id="cn" value={invoice.consigneeName} options={consignees.map((c) => c.name)} onChange={(consigneeName) => {
            const row = consignees.find((c) => c.name === consigneeName);
            patch({ consigneeName, consigneeCode: row?.code ?? "", consigneeCity: row?.city ?? invoice.consigneeCity, consigneeAddress: row?.address ?? invoice.consigneeAddress });
          }} /></Field>
          <Field label="City"><Combo id="cc" value={invoice.consigneeCity} options={[...new Set(consignees.map((c) => c.city))]} onChange={(consigneeCity) => patch({ consigneeCity })} /></Field>
          <Field label="Address if other than buyer"><Input value={invoice.consigneeAddress} onChange={(e) => patch({ consigneeAddress: e.target.value })} /></Field>
          <Field label="Notifier"><Input value={invoice.notifier} onChange={(e) => patch({ notifier: e.target.value })} /></Field>
          <label className="flex items-center gap-2 text-sm"><Checkbox checked={invoice.dispatchFrom} onCheckedChange={(v) => patch({ dispatchFrom: v === true })} />Is dispatch from</label>
          {invoice.dispatchFrom && <>
            <Field label="Dispatch from"><Combo id="df" value={invoice.dispatchFromName} options={L?.vendors ?? []} onChange={async (dispatchFromName) => {
              const address = await getVendorAddress(dispatchFromName);
              patch({ dispatchFromName, dispatchFromAddress: address.address });
            }} /></Field>
            <Field label="Address"><Input value={invoice.dispatchFromAddress} onChange={(e) => patch({ dispatchFromAddress: e.target.value })} /></Field>
          </>}
        </TabsContent>
        <TabsContent value="other" className="mt-0 grid gap-4 md:grid-cols-3">
          {([1, 2, 3] as const).map((n) => (
            <div key={n} className="space-y-3 rounded-lg border border-border bg-muted/20 p-4 shadow-sm">
              <Field label={`Special duty remarks ${n}`}><Input value={invoice[`spDutyRemarks${n}`]} onChange={(e) => patch({ [`spDutyRemarks${n}`]: e.target.value })} /></Field>
              <Field label={`Special duty amount ${n}`}><Input type="number" value={invoice[`spDutyAmt${n}`]} onChange={(e) => patch({ [`spDutyAmt${n}`]: Number(e.target.value) })} /></Field>
              <label className="flex items-center gap-2 text-sm"><Checkbox checked={invoice[`gstOnSpDuty${n}`]} onCheckedChange={(v) => patch({ [`gstOnSpDuty${n}`]: v === true })} />GST on special duty {n}</label>
            </div>
          ))}
        </TabsContent>
        <TabsContent value="merchant" className="mt-0 grid gap-4 md:grid-cols-3">
          <label className="flex items-center gap-2 text-sm md:col-span-3"><Checkbox checked={invoice.merchantExport} onCheckedChange={(v) => patch({ merchantExport: v === true, notification: v === true ? "Supply to Merchant Exporter" : "" })} />Sales to merchant exporter</label>
          <Field label="Notification"><Input value={invoice.notification} onChange={(e) => patch({ notification: e.target.value })} /></Field>
          <Field label="Advance license no"><Input value={invoice.advanceLicense} onChange={(e) => patch({ advanceLicense: e.target.value })} /></Field>
          {oel && <>
            <Field label="Basic %"><Input type="number" value={invoice.oelBasic} onChange={(e) => patch({ oelBasic: Number(e.target.value) })} /></Field>
            <Field label="CVD %"><Input type="number" value={invoice.oelCvd} onChange={(e) => patch({ oelCvd: Number(e.target.value) })} /></Field>
            <Field label="Edu cess 1 / SWS %"><Input type="number" value={invoice.oelCess1} onChange={(e) => patch({ oelCess1: Number(e.target.value) })} /></Field>
            <Field label="SHE cess 1 %"><Input type="number" value={invoice.oelShe1} onChange={(e) => patch({ oelShe1: Number(e.target.value) })} /></Field>
            <Field label="Edu cess 2 %"><Input type="number" value={invoice.oelCess2} onChange={(e) => patch({ oelCess2: Number(e.target.value) })} /></Field>
            <Field label="SHE cess 2 %"><Input type="number" value={invoice.oelShe2} onChange={(e) => patch({ oelShe2: Number(e.target.value) })} /></Field>
            <Field label="Edu cess 3 %"><Input type="number" value={invoice.oelCess3} onChange={(e) => patch({ oelCess3: Number(e.target.value) })} /></Field>
            <Field label="SHE cess 3 %"><Input type="number" value={invoice.oelShe3} onChange={(e) => patch({ oelShe3: Number(e.target.value) })} /></Field>
            <Field label="Add duty %"><Input type="number" value={invoice.oelAddDuty} onChange={(e) => patch({ oelAddDuty: Number(e.target.value) })} /></Field>
          </>}
        </TabsContent>
      </Tabs>
      </section>

      <div className={`${card} hidden flex-wrap items-center gap-2 p-3 md:flex`}>
        <Button variant="outline" disabled={lookups.isFetching} onClick={() => void lookups.refetch()}><RefreshCw className="mr-2 h-4 w-4" />Refresh</Button>
        <Button variant="outline" onClick={initialize}><RotateCcw className="mr-2 h-4 w-4" />Initialize</Button>
        <Button disabled={busy || editing || invoice.printed} onClick={() => void save()}>
          {busy && !editing ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Save className="mr-2 h-4 w-4" />}Save
        </Button>
        <Button disabled={busy || !editing || invoice.printed} onClick={() => void save()}>
          {busy && editing ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Save className="mr-2 h-4 w-4" />}Update
        </Button>
        <Button variant="secondary" onClick={() => toast.message(`Grand total ${priced.grandTotal.toFixed(2)}`)}><Calculator className="mr-2 h-4 w-4" />Calculation</Button>
        <span className="ml-auto rounded-lg bg-primary/10 px-3 py-1.5 text-sm font-semibold tabular-nums">Grand total {priced.grandTotal.toLocaleString("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</span>
      </div>
      <div className="app-sticky-actions fixed inset-x-0 z-20 border-t border-border bg-surface/95 p-3 backdrop-blur md:hidden">
        <div className="mb-2 text-center text-sm font-semibold tabular-nums">Grand total {priced.grandTotal.toLocaleString("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}</div>
        <Button className="w-full" disabled={busy || invoice.printed} onClick={() => void save()}>
          {busy ? <Loader2 className="mr-2 h-4 w-4 animate-spin" /> : <Save className="mr-2 h-4 w-4" />}
          {editing ? "Update" : "Save"}
        </Button>
      </div>
      <div className="pb-action md:hidden" aria-hidden />

      <Dialog open={packingOpen} onOpenChange={setPackingOpen}>
        <DialogContent className="max-w-3xl">
          <DialogHeader><DialogTitle>Pending packing lists</DialogTitle></DialogHeader>
          <div className="max-h-96 overflow-auto">
            <table className="w-full text-sm">
              <thead><tr><th /><th className="px-2 py-2 text-center">Packing list</th><th className="px-2 py-2 text-center">Party</th><th className="px-2 py-2 text-center">Date</th><th className="px-2 py-2 text-center">Net wt</th></tr></thead>
              <tbody>
                {packingRows.map((row, i) => (
                  <tr key={row.no + i} className="border-t">
                    <td><Checkbox checked={row.checked} onCheckedChange={(v) => setPackingRows((rows) => rows.map((r, j) => j === i ? { ...r, checked: v === true } : r))} /></td>
                    <td className="px-2 py-1.5 text-center">{row.no}</td><td className="px-2 py-1.5 text-center">{row.party}</td><td className="px-2 py-1.5 text-center">{row.date.slice(0, 10)}</td><td className="px-2 py-1.5 text-center tabular-nums">{row.net}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <Button onClick={() => void acceptPacking()}>Use selected</Button>
        </DialogContent>
      </Dialog>

    </div>
  );
}
