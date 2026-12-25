import { useCallback, useLayoutEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { useQuery } from "@tanstack/react-query";
import { ChevronDown } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { getMrnCompanies } from "@/lib/mrn-api";
import { getConsignees, getLookups, type DomesticLookups } from "@/lib/domestic-invoice-api";
import { getSubsidiaryLookups, saveChallanDocument, saveExportDocument, savePackingDocument, saveSubsidiaryDocument } from "@/lib/invoice-rule-api";
import { WALK_COMPANY, walkLoadDate, walkLoadSourceDate } from "@/lib/test-walk";
import { withResetOnSave, type SavedProps } from "@/lib/reset-on-save";
import { useWalkApply } from "@/lib/test-walk-bus";
import { DesktopOnly, PhoneField, PhoneOnly, PhoneStrip } from "@/components/phone-entry";

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring";

type Line = Record<string, string>;

function CompanySelect({ value, onChange }: { value: string; onChange: (v: string) => void }) {
  const companies = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies, staleTime: 30 * 60_000 });
  return (
    <select className={fieldClass} value={value} onChange={(e) => onChange(e.target.value)}>
      <option value="">Choose company</option>
      {(companies.data ?? []).map((name) => (
        <option key={name} value={name}>{name}</option>
      ))}
    </select>
  );
}

function dateValue(value: string) {
  return value ? value.slice(0, 10) : "";
}

function Field({ label, value, onChange, placeholder, type = "text" }: { label: string; value: string; onChange: (v: string) => void; placeholder?: string; type?: "text" | "date" }) {
  return (
    <div className="space-y-1.5">
      <Label>{label}</Label>
      <Input type={type} value={type === "date" ? dateValue(value) : value} placeholder={placeholder} onChange={(e) => onChange(e.target.value)} className="bg-background" />
    </div>
  );
}

type ItemOption = DomesticLookups["items"][number];

function itemFill(row: Line, item: ItemOption, columns: { key: string }[], commodities: DomesticLookups["commodities"]): Line {
  const has = (key: string) => columns.some((c) => c.key === key);
  const next: Line = { ...row, itemCode: item.code };
  if (has("description") && !row.description) next.description = item.name;
  if (has("deptt")) next.deptt = item.deptt || row.deptt || "";
  if (has("unit") && item.unit) next.unit = item.unit.toUpperCase();
  const commodity = item.commodity ? commodities.find((c) => c.name.toLowerCase() === item.commodity!.toLowerCase()) : undefined;
  if (has("commodity") && commodity && !row.commodity) next.commodity = commodity.name;
  if (has("hsn") && !row.hsn) next.hsn = commodity?.tariffHeading || item.hsn || "";
  return next;
}

function LineGrid({ columns, rows, onChange, lookups }: {
  columns: { key: string; label: string }[];
  rows: Line[];
  onChange: (rows: Line[]) => void;
  lookups?: DomesticLookups;
}) {
  const items = lookups?.items ?? [];
  const listId = useRef(`items-${Math.random().toString(36).slice(2)}`).current;
  function setCell(index: number, key: string, value: string) {
    onChange(rows.map((row, i) => {
      if (i !== index) return row;
      let next: Line = { ...row, [key]: value };
      if (key === "itemCode") {
        const item = items.find((option) => option.code.toLowerCase() === value.trim().toLowerCase());
        if (item) next = itemFill(next, item, columns, lookups?.commodities ?? []);
      }
      if (key === "commodity") {
        const commodity = lookups?.commodities.find((c) => c.name.toLowerCase() === value.trim().toLowerCase());
        if (commodity && columns.some((c) => c.key === "hsn")) next.hsn = commodity.tariffHeading || next.hsn;
      }
      if ((key === "qty" || key === "rate") && columns.some((c) => c.key === "amount")) {
        const qty = Number(next.qty);
        const rate = Number(next.rate);
        if (qty > 0 && rate > 0) next.amount = String(Math.round(qty * rate * 100) / 100);
      }
      return next;
    }));
  }
  const template = { gridTemplateColumns: `repeat(${columns.length}, minmax(7rem, 1fr))` };
  return (
    <div className="space-y-2 overflow-x-auto">
      <div className="grid gap-2 text-xs font-medium text-muted-foreground" style={template}>
        {columns.map((column) => <span key={column.key}>{column.label}</span>)}
      </div>
      {rows.map((row, index) => (
        <div key={index} className="grid gap-2" style={template}>
          {columns.map((column) => (
            <Input
              key={column.key}
              list={column.key === "itemCode" && items.length > 0 ? listId : undefined}
              aria-label={column.label}
              value={row[column.key] ?? ""}
              onChange={(e) => setCell(index, column.key, e.target.value)}
              className="bg-background"
            />
          ))}
        </div>
      ))}
      {items.length > 0 && (
        <datalist id={listId}>
          {items.map((item) => <option key={item.code} value={item.code}>{item.name}</option>)}
        </datalist>
      )}
      <Button type="button" variant="outline" size="sm" onClick={() => onChange([...rows, Object.fromEntries(columns.map((c) => [c.key, ""]))])}>Add line</Button>
    </div>
  );
}

function useInvoiceLookups(company: string, asOn: string) {
  return useQuery({
    queryKey: ["invoice-rule-lookups", company, asOn],
    queryFn: () => getLookups(company, asOn || new Date().toISOString().slice(0, 10)),
    enabled: Boolean(company),
    staleTime: 5 * 60_000,
  });
}

function BuyerChoice({ label, value, onChange, lookups }: { label: string; value: string; onChange: (v: string) => void; lookups?: DomesticLookups }) {
  const options = [...new Set([...(lookups?.buyers ?? []), ...(lookups?.vendors ?? [])])].sort();
  return (
    <div className="space-y-1.5">
      <Label>{label}</Label>
      <Choice value={value} options={options} placeholder={`Select ${label.toLowerCase()}`} onChange={onChange} />
    </div>
  );
}

const goodsColumns = [
  { key: "itemCode", label: "Item code" },
  { key: "description", label: "Description" },
  { key: "commodity", label: "Commodity" },
  { key: "deptt", label: "Department" },
  { key: "hsn", label: "HSN" },
  { key: "packages", label: "Packages" },
  { key: "qty", label: "Qty" },
  { key: "unit", label: "Unit" },
  { key: "rate", label: "Rate" },
  { key: "amount", label: "Amount" },
  { key: "netWt", label: "Net wt" },
  { key: "grossWt", label: "Gross wt" },
  { key: "igstRate", label: "IGST %" },
  { key: "igstAmt", label: "IGST amt" },
];

function blankLine(columns: { key: string }[]): Line {
  return Object.fromEntries(columns.map((c) => [c.key, ""]));
}

export const ExportInvoiceForm = withResetOnSave(ExportInvoiceFormBody);

function ExportInvoiceFormBody({ againstOrder, onSaved }: { againstOrder: boolean } & SavedProps) {
  const [company, setCompany] = useState("");
  const [buyer, setBuyer] = useState("");
  const [invoiceNo, setInvoiceNo] = useState("");
  const [invoiceDate, setInvoiceDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [orderNo, setOrderNo] = useState("");
  const [year, setYear] = useState("26-27");
  const [currency, setCurrency] = useState("USD");
  const [terms, setTerms] = useState("");
  const [portLoad, setPortLoad] = useState("");
  const [portDischarge, setPortDischarge] = useState("");
  const [shippingBill, setShippingBill] = useState("");
  const [vehicle, setVehicle] = useState("");
  const [remarks, setRemarks] = useState("");
  const [packingList, setPackingList] = useState("");
  const [previousList, setPreviousList] = useState("");
  const [updating, setUpdating] = useState(false);
  const [lines, setLines] = useState<Line[]>([blankLine(goodsColumns)]);
  const [busy, setBusy] = useState(false);
  const lookups = useInvoiceLookups(company, invoiceDate);

  async function save() {
    if (!company || !buyer || !invoiceNo.trim()) {
      toast.error("Company, buyer, and invoice number are required.");
      return;
    }
    if (againstOrder && !orderNo.trim()) {
      toast.error("Buyer order number is required on export by order.");
      return;
    }
    setBusy(true);
    try {
      const result = await saveExportDocument({
        companyName: company, buyer, invoiceNo, invoiceDate, orderNo, year, currency, terms,
        portOfLoading: portLoad, portOfDischarge: portDischarge, shippingBill, vehicle, remarks,
        packingListNo: packingList, previousPackingList: previousList, againstOrder, updating, lines,
      });
      toast.success(result.message);
      onSaved();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-6xl space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">{againstOrder ? "Export invoice against order" : "Export invoice"}</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          {againstOrder
            ? "frmExportInvoice_OrderNo. The order number and the lines are stored. Updating puts the previous packing list back on Despatch, then takes the new list off."
            : "frmExportInvoice. Buyer, currency, ports, shipping bill, and lines are stored. A packing list number maps that list and takes it off Despatch."}
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-3">
        <div className="space-y-1.5"><Label>Company</Label><CompanySelect value={company} onChange={setCompany} /></div>
        <BuyerChoice label="Buyer" value={buyer} onChange={setBuyer} lookups={lookups.data} />
        <Field label="Invoice number" value={invoiceNo} onChange={setInvoiceNo} />
        <Field label="Invoice date" type="date" value={invoiceDate} onChange={setInvoiceDate} />
        <Field label="Year" value={year} onChange={setYear} />
        <Field label="Buyer order number" value={orderNo} onChange={setOrderNo} />
        <Field label="Terms of payment" value={terms} onChange={setTerms} />
        <Field label="Currency" value={currency} onChange={setCurrency} />
        <Field label="Port of loading" value={portLoad} onChange={setPortLoad} />
        <Field label="Port of discharge" value={portDischarge} onChange={setPortDischarge} />
        <Field label="Shipping bill number" value={shippingBill} onChange={setShippingBill} />
        <Field label="Vehicle number" value={vehicle} onChange={setVehicle} />
        <Field label="Remarks" value={remarks} onChange={setRemarks} />
        <Field label="Packing list" value={packingList} onChange={setPackingList} placeholder="One number, or several separated by commas" />
      </div>
      {againstOrder && (
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" checked={updating} onChange={(e) => setUpdating(e.target.checked)} />
          This is an update of an invoice that already has a packing list
        </label>
      )}
      {updating && <Field label="Previous packing list" value={previousList} onChange={setPreviousList} />}
      <LineGrid columns={goodsColumns} rows={lines} onChange={setLines} lookups={lookups.data} />
      <Button type="button" disabled={busy} onClick={() => void save()}>Save invoice</Button>
    </div>
  );
}

export const PackingListForm = withResetOnSave(PackingListFormBody);

function PackingListFormBody({ onSaved }: SavedProps) {
  const [company, setCompany] = useState("");
  const [buyer, setBuyer] = useState("");
  const [invoiceNo, setInvoiceNo] = useState("");
  const [invoiceDate, setInvoiceDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [orderNo, setOrderNo] = useState("");
  const [orderDate, setOrderDate] = useState("");
  const [year, setYear] = useState("26-27");
  const [ieCode, setIeCode] = useState("");
  const [origin, setOrigin] = useState("India");
  const [destination, setDestination] = useState("");
  const [terms, setTerms] = useState("");
  const [preCarriage, setPreCarriage] = useState("");
  const [placeReceipt, setPlaceReceipt] = useState("");
  const [vessel, setVessel] = useState("");
  const [portLoad, setPortLoad] = useState("");
  const [portDischarge, setPortDischarge] = useState("");
  const [placeDelivery, setPlaceDelivery] = useState("");
  const [container, setContainer] = useState("");
  const [lineSeal, setLineSeal] = useState("");
  const [customSeal, setCustomSeal] = useState("");
  const [gross, setGross] = useState("");
  const [tare, setTare] = useState("");
  const [pallet, setPallet] = useState("");
  const [net, setNet] = useState("");
  const [currency, setCurrency] = useState("USD");
  const [consignee, setConsignee] = useState("");
  const [city, setCity] = useState("");
  const [notifier, setNotifier] = useState("");
  const [hts, setHts] = useState("");
  const [commodity, setCommodity] = useState("");
  const [bank, setBank] = useState("");
  const [epcg, setEpcg] = useState("");
  const [advance, setAdvance] = useState("");
  const [lut, setLut] = useState("");
  const [fob, setFob] = useState("");
  const [freight, setFreight] = useState("");
  const [insurance, setInsurance] = useState("");
  const [gr, setGr] = useState("");
  const [shipment, setShipment] = useState("");
  const [contract, setContract] = useState("");
  const [remarks, setRemarks] = useState("");
  const [listNo, setListNo] = useState("");
  const [mapList, setMapList] = useState(false);
  const [lines, setLines] = useState<Line[]>([blankLine(goodsColumns)]);
  const [busy, setBusy] = useState(false);
  const lookups = useInvoiceLookups(company, invoiceDate);
  const consignees = useQuery({
    queryKey: ["packing-consignees", buyer],
    queryFn: () => getConsignees(buyer),
    enabled: Boolean(buyer),
  });

  async function save() {
    if (!company || !buyer || !invoiceNo.trim()) {
      toast.error("Company, buyer, and invoice number are required.");
      return;
    }
    setBusy(true);
    try {
      const result = await savePackingDocument({
        companyName: company, buyer, invoiceNo, invoiceDate, orderNo, orderDate, year, ieCode,
        countryOrigin: origin, countryDestination: destination, terms, preCarriage, placeOfReceipt: placeReceipt,
        vessel, portOfLoading: portLoad, portOfDischarge: portDischarge, placeOfDelivery: placeDelivery,
        containerNo: container, lineSeal, customSeal, grossWt: gross, tareWt: tare, palletWt: pallet, netWt: net,
        currency, consignee, consigneeCity: city, notifier, htsCode: hts, commodity, bank, epcgNo: epcg,
        advanceLicense: advance, lutBond: lut, fob, freight, insurance, grNo: gr, shipmentType: shipment,
        contractNature: contract, remarks, packingListNo: listNo, mapPackingList: mapList, lines,
      });
      toast.success(result.message);
      onSaved();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-6xl space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Packing list</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          frmpackinglist. Direct export and SEZ. The header and the lines are stored. Mapping the list is a separate tick, and only that tick takes the kilograms off Despatch.
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-3">
        <div className="space-y-1.5"><Label>Company</Label><CompanySelect value={company} onChange={setCompany} /></div>
        <BuyerChoice label="Buyer" value={buyer} onChange={(next) => { setBuyer(next); setConsignee(""); setCity(""); }} lookups={lookups.data} />
        <Field label="Invoice number" value={invoiceNo} onChange={setInvoiceNo} />
        <Field label="Invoice date" type="date" value={invoiceDate} onChange={setInvoiceDate} />
        <Field label="Year" value={year} onChange={setYear} />
        <Field label="I/E code" value={ieCode} onChange={setIeCode} />
        <Field label="Buyer order number" value={orderNo} onChange={setOrderNo} />
        <Field label="Order date" type="date" value={orderDate} onChange={setOrderDate} />
        <Field label="Country of origin" value={origin} onChange={setOrigin} />
        <Field label="Country of final destination" value={destination} onChange={setDestination} />
        <Field label="Terms of payment" value={terms} onChange={setTerms} />
        <Field label="Pre-carriage by" value={preCarriage} onChange={setPreCarriage} />
        <Field label="Place of receipt" value={placeReceipt} onChange={setPlaceReceipt} />
        <Field label="Vessel / flight" value={vessel} onChange={setVessel} />
        <Field label="Port of loading" value={portLoad} onChange={setPortLoad} />
        <Field label="Port of discharge" value={portDischarge} onChange={setPortDischarge} />
        <Field label="Place of delivery" value={placeDelivery} onChange={setPlaceDelivery} />
        <Field label="Container number" value={container} onChange={setContainer} />
        <Field label="Line seal" value={lineSeal} onChange={setLineSeal} />
        <Field label="Custom seal" value={customSeal} onChange={setCustomSeal} />
        <Field label="Gross weight" value={gross} onChange={setGross} />
        <Field label="Tare weight" value={tare} onChange={setTare} />
        <Field label="Pallet weight" value={pallet} onChange={setPallet} />
        <Field label="Net weight" value={net} onChange={setNet} />
        <Field label="Currency" value={currency} onChange={setCurrency} />
        <div className="space-y-1.5">
          <Label>Consignee</Label>
          <Choice value={consignee} options={(consignees.data ?? []).map((row) => row.name)} placeholder="Select consignee" onChange={(name) => {
            setConsignee(name);
            const row = consignees.data?.find((c) => c.name === name);
            if (row?.city) setCity(row.city);
          }} />
        </div>
        <Field label="Consignee city" value={city} onChange={setCity} />
        <Field label="Notifier" value={notifier} onChange={setNotifier} />
        <Field label="HTS code" value={hts} onChange={setHts} />
        <Field label="Commodity" value={commodity} onChange={setCommodity} />
        <Field label="Bank" value={bank} onChange={setBank} />
        <Field label="EPCG licence" value={epcg} onChange={setEpcg} />
        <Field label="Advance licence" value={advance} onChange={setAdvance} />
        <Field label="LUT bond" value={lut} onChange={setLut} />
        <Field label="FOB value" value={fob} onChange={setFob} />
        <Field label="Freight" value={freight} onChange={setFreight} />
        <Field label="Insurance" value={insurance} onChange={setInsurance} />
        <Field label="GR number" value={gr} onChange={setGr} />
        <Field label="Type of shipment" value={shipment} onChange={setShipment} />
        <Field label="Nature of contract" value={contract} onChange={setContract} />
        <Field label="Remarks" value={remarks} onChange={setRemarks} />
        <Field label="Packing list number to map" value={listNo} onChange={setListNo} />
      </div>
      <label className="flex items-center gap-2 text-sm">
        <input type="checkbox" checked={mapList} onChange={(e) => setMapList(e.target.checked)} />
        Map this packing list and take it off Despatch
      </label>
      <LineGrid columns={goodsColumns} rows={lines} onChange={setLines} lookups={lookups.data} />
      <Button type="button" disabled={busy} onClick={() => void save()}>Save packing list</Button>
    </div>
  );
}

const emptyChallanLine = (): Line => ({
  mainGroup: "", itemCode: "", description: "", identification: "", qty: "", qtyDesc: "", unit: "KGS",
  rate: "", value: "", hsn: "", subCode: "", cgstRate: "", cgstAmt: "", sgstRate: "", sgstAmt: "", igstRate: "", igstAmt: "",
});

export const Challan5AForm = withResetOnSave(Challan5AFormBody);

function Challan5AFormBody({ onSaved }: SavedProps) {
  const [company, setCompany] = useState("");
  const [challanNo, setChallanNo] = useState("");
  const [challanDate, setChallanDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [year, setYear] = useState("26-27");
  const [worker, setWorker] = useState("");
  const [godown, setGodown] = useState("Raw Material Godown");
  const [nature, setNature] = useState("");
  const [days, setDays] = useState("");
  const [vehicle, setVehicle] = useState("");
  const [transporter, setTransporter] = useState("");
  const [lrNo, setLrNo] = useState("");
  const [consignee, setConsignee] = useState("");
  const [eway, setEway] = useState("");
  const [description, setDescription] = useState("");
  const [qty, setQty] = useState("");
  const [unit, setUnit] = useState("KGS");
  const [value, setValue] = useState("");
  const [remarks, setRemarks] = useState("");
  const [lines, setLines] = useState<Line[]>([emptyChallanLine(), emptyChallanLine()]);
  const [busy, setBusy] = useState(false);
  useWalkApply([5, 107], useCallback(() => {
    setCompany(WALK_COMPANY);
    setChallanNo("ZZT-JW-1");
    setChallanDate(walkLoadDate());
    setYear("26-27");
    setWorker("ZZ Test Supplier");
    setGodown("Raw Material Godown");
    setNature("Job work");
    setUnit("KGS");
    setLines([
      { ...emptyChallanLine(), itemCode: "RAW06298", qty: "1000", unit: "KGS", subCode: "1" },
      { ...emptyChallanLine(), itemCode: "RAW06198", qty: "200", unit: "KGS", subCode: "2" },
    ]);
  }, []));
  const lists = useQuery({
    queryKey: ["challan-lists", company, challanDate],
    queryFn: () => getLookups(company, challanDate),
    enabled: Boolean(company),
  });
  const extra = useQuery({
    queryKey: ["challan-godowns", company],
    queryFn: () => getSubsidiaryLookups(company),
    enabled: Boolean(company),
  });
  const consignees = useQuery({
    queryKey: ["challan-consignees", worker],
    queryFn: () => getConsignees(worker),
    enabled: Boolean(worker),
  });
  const L = lists.data;
  const parties = [...new Set([...(L?.vendors ?? []), ...(L?.buyers ?? [])])].sort();
  const itemName = (code: string) => L?.items.find((item) => item.code === code)?.name ?? code;

  function patchLine(index: number, patch: Line) {
    setLines((rows) => rows.map((row, i) => (i === index ? { ...row, ...patch } : row)));
  }

  async function save() {
    if (!company || !challanNo.trim() || !worker.trim() || !nature.trim() || !godown.trim()) {
      toast.error("Company, challan number, job worker, godown, and nature of processing are required.");
      return;
    }
    setBusy(true);
    try {
      const result = await saveChallanDocument({
        companyName: company, challanNo, challanDate, year, jobWorker: worker, godown, nature, days, vehicle,
        transporter, lrNo, consignee, eway, description, qty, unit, value, remarks, lines,
      });
      toast.success(result.message);
      onSaved();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-6xl space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Challan 5A</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          frmChallan5A. Goods leave the godown for a job worker. The report shows them as Sent for JW (Own). This is not a tax invoice.
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-3">
        <div className="space-y-1.5"><Label>Company</Label><CompanySelect value={company} onChange={setCompany} /></div>
        <Field label="Challan number" value={challanNo} onChange={setChallanNo} />
        <Field label="Challan date" type="date" value={challanDate} onChange={setChallanDate} />
        <div className="space-y-1.5"><Label>Year</Label><Choice value={year} options={L?.years ?? []} placeholder="Select year" onChange={setYear} /></div>
        <div className="space-y-1.5"><Label>Job worker</Label><Choice value={worker} options={parties} placeholder="Select job worker" onChange={setWorker} /></div>
        <div className="space-y-1.5"><Label>Godown the material leaves</Label><Choice value={godown} options={extra.data?.godowns ?? []} placeholder="Select godown" onChange={setGodown} /></div>
        <Field label="Nature of processing" value={nature} onChange={setNature} />
        <Field label="Expected days" value={days} onChange={setDays} />
        <Field label="Vehicle number" value={vehicle} onChange={setVehicle} />
        <div className="space-y-1.5"><Label>Transporter</Label><Choice value={transporter} options={L?.transporters ?? []} placeholder="Select transporter" onChange={setTransporter} /></div>
        <Field label="LR number" value={lrNo} onChange={setLrNo} />
        <div className="space-y-1.5"><Label>Consignee</Label><Choice value={consignee} options={(consignees.data ?? []).map((row) => row.name)} placeholder="Select consignee" onChange={setConsignee} /></div>
        <Field label="E-way number" value={eway} onChange={setEway} />
        <div className="space-y-1.5"><Label>Description of goods</Label><Choice value={description} options={(L?.commodities ?? []).map((c) => c.name)} placeholder="Select commodity" onChange={setDescription} /></div>
        <Field label="Quantity" value={qty} onChange={setQty} />
        <div className="space-y-1.5"><Label>Unit</Label><Choice value={unit} options={L?.units ?? []} placeholder="Select unit" onChange={setUnit} /></div>
        <Field label="Value" value={value} onChange={setValue} />
        <Field label="Remarks" value={remarks} onChange={setRemarks} />
      </div>
      <PhoneOnly className="space-y-3">
        {lines.map((line, index) => (
          <PhoneStrip key={index} title={`Line ${index + 1}`}>
            <PhoneField label="Main group" wide>
              <Choice value={line.mainGroup} options={L?.departments ?? []} placeholder="Group" onChange={(mainGroup) => patchLine(index, { mainGroup })} />
            </PhoneField>
            <PhoneField label="Item" wide>
              <Choice value={itemName(line.itemCode)} options={(L?.items ?? []).filter((item) => !line.mainGroup || item.deptt === line.mainGroup).map((item) => item.name)} placeholder="Item" onChange={(name) => {
                const item = L?.items.find((row) => row.name === name);
                const commodity = item?.commodity ? L?.commodities.find((c) => c.name.toLowerCase() === item.commodity!.toLowerCase()) : undefined;
                patchLine(index, {
                  itemCode: item?.code ?? "",
                  mainGroup: item?.deptt || line.mainGroup,
                  unit: item?.unit ? item.unit.toUpperCase() : line.unit,
                  description: line.description || commodity?.name || "",
                  hsn: line.hsn || commodity?.tariffHeading || item?.hsn || "",
                });
              }} />
            </PhoneField>
            <PhoneField label="Commodity" wide>
              <Choice value={line.description} options={(L?.commodities ?? []).map((c) => c.name)} placeholder="Commodity" onChange={(name) => {
                const tax = L?.commodities.find((c) => c.name === name);
                patchLine(index, { description: name, hsn: tax?.tariffHeading || line.hsn });
              }} />
            </PhoneField>
            <PhoneField label="Qty">
              <Input placeholder="Qty" value={line.qty} onChange={(e) => patchLine(index, { qty: e.target.value })} className="bg-background" />
            </PhoneField>
            <PhoneField label="Unit">
              <Choice value={line.unit} options={L?.units ?? []} placeholder="Unit" onChange={(next) => patchLine(index, { unit: next })} />
            </PhoneField>
            <PhoneField label="Rate">
              <Input placeholder="Rate" value={line.rate} onChange={(e) => patchLine(index, { rate: e.target.value })} className="bg-background" />
            </PhoneField>
            <PhoneField label="Value">
              <Input placeholder="Value" value={line.value} onChange={(e) => patchLine(index, { value: e.target.value })} className="bg-background" />
            </PhoneField>
            <PhoneField label="Packages">
              <Input placeholder="Packages" value={line.qtyDesc} onChange={(e) => patchLine(index, { qtyDesc: e.target.value })} className="bg-background" />
            </PhoneField>
          </PhoneStrip>
        ))}
        <Button type="button" variant="outline" onClick={() => setLines([...lines, emptyChallanLine()])}>Add line</Button>
      </PhoneOnly>
      <DesktopOnly>
      <div className="space-y-2 overflow-x-auto">
        <div className="grid min-w-[92rem] grid-cols-[10rem_14rem_12rem_8rem_6rem_7rem_6rem_5rem_6rem_7rem_5rem] gap-2 text-xs text-muted-foreground">
          <span>Main group</span><span>Item</span><span>Description of goods</span><span>Identification</span><span>Qty</span><span>No of pkg</span><span>Unit</span><span>Rate</span><span>Value</span><span>Tariff</span><span>Sub code</span>
        </div>
        {lines.map((line, index) => (
          <div key={index} className="grid min-w-[92rem] grid-cols-[10rem_14rem_12rem_8rem_6rem_7rem_6rem_5rem_6rem_7rem_5rem] gap-2">
            <Choice value={line.mainGroup} options={L?.departments ?? []} placeholder="Group" onChange={(mainGroup) => patchLine(index, { mainGroup })} />
            <Choice value={itemName(line.itemCode)} options={(L?.items ?? []).filter((item) => !line.mainGroup || item.deptt === line.mainGroup).map((item) => item.name)} placeholder="Item" onChange={(name) => {
              const item = L?.items.find((row) => row.name === name);
              const commodity = item?.commodity ? L?.commodities.find((c) => c.name.toLowerCase() === item.commodity!.toLowerCase()) : undefined;
              patchLine(index, {
                itemCode: item?.code ?? "",
                mainGroup: item?.deptt || line.mainGroup,
                unit: item?.unit ? item.unit.toUpperCase() : line.unit,
                description: line.description || commodity?.name || "",
                hsn: line.hsn || commodity?.tariffHeading || item?.hsn || "",
              });
            }} />
            <Choice value={line.description} options={(L?.commodities ?? []).map((c) => c.name)} placeholder="Commodity" onChange={(name) => {
              const tax = L?.commodities.find((c) => c.name === name);
              patchLine(index, { description: name, hsn: tax?.tariffHeading || line.hsn });
            }} />
            <Input placeholder="Marks" value={line.identification} onChange={(e) => patchLine(index, { identification: e.target.value })} className="bg-background" />
            <Input placeholder="Qty" value={line.qty} onChange={(e) => patchLine(index, { qty: e.target.value })} className="bg-background" />
            <Input placeholder="Packages" value={line.qtyDesc} onChange={(e) => patchLine(index, { qtyDesc: e.target.value })} className="bg-background" />
            <Choice value={line.unit} options={L?.units ?? []} placeholder="Unit" onChange={(next) => patchLine(index, { unit: next })} />
            <Input placeholder="Rate" value={line.rate} onChange={(e) => patchLine(index, { rate: e.target.value })} className="bg-background" />
            <Input placeholder="Value" value={line.value} onChange={(e) => patchLine(index, { value: e.target.value })} className="bg-background" />
            <Input placeholder="Tariff" value={line.hsn} onChange={(e) => patchLine(index, { hsn: e.target.value })} className="bg-background" />
            <Input placeholder="Sub" value={line.subCode} onChange={(e) => patchLine(index, { subCode: e.target.value })} className="bg-background" />
          </div>
        ))}
        <Button type="button" variant="outline" size="sm" onClick={() => setLines([...lines, emptyChallanLine()])}>Add line</Button>
      </div>
      </DesktopOnly>
      <div className="hidden md:block">
        <Button type="button" disabled={busy} onClick={() => void save()}>Save challan</Button>
      </div>
      <div className="app-sticky-actions fixed inset-x-0 z-20 border-t border-border bg-surface/95 p-3 backdrop-blur md:hidden">
        <Button type="button" className="w-full" disabled={busy} onClick={() => void save()}>Save challan</Button>
      </div>
      <div className="pb-action md:hidden" aria-hidden />
    </div>
  );
}

function Choice({ value, options, onChange, placeholder }: { value: string; options: string[]; onChange: (v: string) => void; placeholder: string }) {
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
      const width = Math.max(rect.width, 180);
      let left = rect.left;
      if (left + width > window.innerWidth - 8) left = Math.max(8, window.innerWidth - 8 - width);
      setBox({ top: openUp ? Math.max(8, rect.top - height - gap) : rect.bottom + gap, left, width, maxHeight });
    };
    const close = (event: MouseEvent) => {
      const target = event.target as Node;
      if (buttonRef.current?.contains(target) || menuRef.current?.contains(target)) return;
      setOpen(false);
    };
    place();
    document.addEventListener("mousedown", close);
    window.addEventListener("resize", place);
    window.addEventListener("scroll", place, true);
    return () => {
      document.removeEventListener("mousedown", close);
      window.removeEventListener("resize", place);
      window.removeEventListener("scroll", place, true);
    };
  }, [open, choices.length]);

  return (
    <>
      <button ref={buttonRef} type="button" onClick={() => setOpen((current) => !current)} className={`${fieldClass} flex items-center justify-between gap-2 text-left`}>
        <span className={`truncate ${value ? "" : "text-muted-foreground"}`}>{value || placeholder}</span>
        <ChevronDown className="h-4 w-4 shrink-0 opacity-60" />
      </button>
      {open && createPortal(
        <div ref={menuRef} className="fixed z-50 overflow-y-auto rounded-md border border-border bg-popover p-1 text-popover-foreground shadow-lg" style={{ top: box.top, left: box.left, width: box.width, maxHeight: box.maxHeight }}>
          {choices.length === 0 && <p className="px-2 py-1.5 text-sm text-muted-foreground">Nothing to choose</p>}
          {choices.map((option) => (
            <button key={option} type="button" className={`block w-full rounded px-2 py-1.5 text-left text-sm hover:bg-accent ${option === value ? "bg-accent/70" : ""}`} onClick={() => { onChange(option); setOpen(false); }}>
              {option}
            </button>
          ))}
        </div>,
        document.body,
      )}
    </>
  );
}

const transactionNatures = ["Inter State Sale", "Transfer of documents of title", "Depot Transfer", "Consignment to Branch/Agent", "For Job Work/Works Contract", "For Export", "Any Other"];

const emptySubsidiaryLine = (): Line => ({
  year: "", mainGroup: "", itemCode: "", mainChallanNo: "", challanDate: "", commodity: "", hsn: "", packages: "", qty: "", unit: "", balanceQty: "",
});

const subsidiaryColumns = "grid min-w-[96rem] grid-cols-[5rem_9rem_16rem_9rem_8rem_14rem_7rem_6rem_7rem_6rem_7rem] gap-2";

export const SubsidiaryChallanForm = withResetOnSave(SubsidiaryChallanFormBody);

function SubsidiaryChallanFormBody({ onSaved }: SavedProps) {
  const [company, setCompany] = useState("");
  const [buyer, setBuyer] = useState("");
  const [processor, setProcessor] = useState("");
  const [godown, setGodown] = useState("Roll Material Godown");
  const [year, setYear] = useState("26-27");
  const [issueDate, setIssueDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [lrNo, setLrNo] = useState("");
  const [lrDate, setLrDate] = useState("");
  const [qtyDesc, setQtyDesc] = useState("");
  const [remarks, setRemarks] = useState("");
  const [vatType, setVatType] = useState("");
  const [vatPercent, setVatPercent] = useState("");
  const [vatAmount, setVatAmount] = useState("");
  const [total, setTotal] = useState("");
  const [nature, setNature] = useState("");
  const [vehicle, setVehicle] = useState("");
  const [transporter, setTransporter] = useState("");
  const [place, setPlace] = useState("");
  const [placeDate, setPlaceDate] = useState("");
  const [driver, setDriver] = useState("");
  const [driverAddress, setDriverAddress] = useState("");
  const [destination, setDestination] = useState("");
  const [licence, setLicence] = useState("");
  const [licenceState, setLicenceState] = useState("");
  const [transaction, setTransaction] = useState("");
  const [origin, setOrigin] = useState("");
  const [lines, setLines] = useState<Line[]>([emptySubsidiaryLine()]);
  const [busy, setBusy] = useState(false);
  useWalkApply([38, 134], useCallback(() => {
    setCompany(WALK_COMPANY);
    setProcessor(WALK_COMPANY);
    setBuyer("ZZ Test Supplier");
    setGodown("Roll Material Godown");
    setYear("26-27");
    setIssueDate(walkLoadDate());
    setNature("Job work");
    setLines([{ ...emptySubsidiaryLine(), mainChallanNo: "J1", challanDate: walkLoadSourceDate(), commodity: "Laminated fabric", hsn: "392690", qty: "1000", unit: "KGS", itemCode: "WIP00023" }]);
  }, []));
  const lists = useQuery({
    queryKey: ["subsidiary-lists", processor || company, issueDate],
    queryFn: () => getLookups(processor || company, issueDate),
    enabled: Boolean(processor || company),
  });
  const extra = useQuery({
    queryKey: ["subsidiary-extra", processor || company, buyer, year],
    queryFn: () => getSubsidiaryLookups(processor || company, buyer, year),
    enabled: Boolean(processor || company),
  });
  const L = lists.data;
  const parties = [...new Set([...(L?.vendors ?? []), ...(L?.buyers ?? [])])].sort();
  const itemName = (code: string) => L?.items.find((item) => item.code === code)?.name ?? code;
  const challans = extra.data?.challans ?? [];
  const totalQty = lines.reduce((sum, line) => sum + (Number(line.qty) || 0), 0);

  function patchLine(index: number, patch: Line) {
    setLines((rows) => rows.map((row, i) => (i === index ? { ...row, ...patch } : row)));
  }

  function pickChallan(index: number, no: string) {
    const found = challans.find((c) => c.no === no);
    const patch: Line = { mainChallanNo: no, challanDate: found?.date ?? "" };
    if (found?.commodity) {
      patch.commodity = found.commodity;
      patch.hsn = found.heading;
      patch.unit = found.unit.toUpperCase();
      patch.balanceQty = String(found.balance);
      if (found.itemCode) {
        patch.itemCode = found.itemCode;
        patch.mainGroup = L?.items.find((item) => item.code === found.itemCode)?.deptt ?? "";
      }
    }
    patchLine(index, patch);
  }

  async function save() {
    if (!company || !buyer.trim() || !processor.trim()) {
      toast.error("Company, subsidiary buyer, and processor are required.");
      return;
    }
    const used = lines.filter((line) => line.mainChallanNo || Number(line.qty) > 0);
    if (used.length === 0) {
      toast.error("Enter at least one row with a main challan and a dispatch quantity.");
      return;
    }
    for (const line of used) {
      if (!line.mainChallanNo) {
        toast.error("Choose the main challan on every row.");
        return;
      }
      if (!(Number(line.qty) > 0)) {
        toast.error("Dispatch quantity must be positive.");
        return;
      }
      if (line.balanceQty && Number(line.qty) > Number(line.balanceQty)) {
        toast.error("Dispatch quantity must be less than balance quantity.");
        return;
      }
    }
    setBusy(true);
    try {
      const result = await saveSubsidiaryDocument({
        companyName: company, buyer, processor, godown, year, issueDate, lrNo, lrDate, qtyDesc, remarks, vatType,
        vatPercent, vatAmount, total, nature, vehicle, transporter, place, placeDate, driverName: driver,
        driverAddress, destination, licenceNo: licence, licenceState, transactionNature: transaction,
        placeOfOrigin: origin, lines: used.map((line) => ({ ...line, year })),
      });
      toast.success(result.message);
      onSaved();
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-6xl space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">Subsidiary challan</h1>
        <p className="mt-1 text-sm text-muted-foreground">
          frmSubsidaryChallanIssueMulti. One challan carries several quantity rows. It is stored separately from Challan 5A and does not map a packing list.
        </p>
      </div>
      <div className="grid gap-3 sm:grid-cols-3">
        <div className="space-y-1.5"><Label>Company</Label><CompanySelect value={company} onChange={setCompany} /></div>
        <div className="space-y-1.5"><Label>Processor</Label><Choice value={processor} options={L?.companies ?? []} placeholder="Select processor" onChange={setProcessor} /></div>
        <div className="space-y-1.5"><Label>Subsidiary buyer</Label><Choice value={buyer} options={parties} placeholder="Select buyer" onChange={setBuyer} /></div>
        <div className="space-y-1.5"><Label>Godown the return lands in</Label><Choice value={godown} options={extra.data?.godowns ?? []} placeholder="Select godown" onChange={setGodown} /></div>
        <div className="space-y-1.5"><Label>Year</Label><Choice value={year} options={L?.years ?? []} placeholder="Select year" onChange={setYear} /></div>
        <Field label="Date of issue" type="date" value={issueDate} onChange={setIssueDate} />
        <Field label="LR number" value={lrNo} onChange={setLrNo} />
        <Field label="LR date" type="date" value={lrDate} onChange={setLrDate} />
        <Field label="Quantity description" value={qtyDesc} onChange={setQtyDesc} />
        <Field label="Remarks" value={remarks} onChange={setRemarks} />
        <div className="space-y-1.5"><Label>VAT / CST type</Label><Choice value={vatType} options={["VAT", "CST"]} placeholder="Select type" onChange={setVatType} /></div>
        <Field label="VAT %" value={vatPercent} onChange={setVatPercent} />
        <Field label="VAT amount" value={vatAmount} onChange={setVatAmount} />
        <Field label="Total amount" value={total} onChange={setTotal} />
        <Field label="Nature of processing" value={nature} onChange={setNature} />
        <Field label="Vehicle number" value={vehicle} onChange={setVehicle} />
        <div className="space-y-1.5"><Label>Transporter</Label><Choice value={transporter} options={L?.transporters ?? []} placeholder="Select transporter" onChange={setTransporter} /></div>
        <Field label="Place" value={place} onChange={setPlace} />
        <Field label="Place date" type="date" value={placeDate} onChange={setPlaceDate} />
        <Field label="Driver name" value={driver} onChange={setDriver} />
        <Field label="Driver address" value={driverAddress} onChange={setDriverAddress} />
        <div className="space-y-1.5"><Label>Destination</Label><Choice value={destination} options={L?.destinations ?? []} placeholder="Select destination" onChange={setDestination} /></div>
        <Field label="Driver licence" value={licence} onChange={setLicence} />
        <div className="space-y-1.5"><Label>Licence issuing state</Label><Choice value={licenceState} options={L?.states ?? []} placeholder="Select state" onChange={setLicenceState} /></div>
        <div className="space-y-1.5"><Label>Nature of transaction</Label><Choice value={transaction} options={transactionNatures} placeholder="Select nature" onChange={setTransaction} /></div>
        <div className="space-y-1.5"><Label>Place of origin</Label><Choice value={origin} options={L?.states ?? []} placeholder="Select place" onChange={setOrigin} /></div>
      </div>
      <PhoneOnly className="space-y-3">
        {lines.map((line, index) => (
          <PhoneStrip key={index} title={`Line ${index + 1}`}>
            <PhoneField label="Main group" wide>
              <Choice value={line.mainGroup} options={L?.departments ?? []} placeholder="Group" onChange={(mainGroup) => patchLine(index, { mainGroup })} />
            </PhoneField>
            <PhoneField label="Item" wide>
              <Choice value={line.itemCode ? itemName(line.itemCode) : ""} options={(L?.items ?? []).filter((item) => !line.mainGroup || item.deptt === line.mainGroup).map((item) => item.name)} placeholder="Item" onChange={(name) => {
                const item = L?.items.find((row) => row.name === name);
                const commodity = item?.commodity ? L?.commodities.find((c) => c.name.toLowerCase() === item.commodity!.toLowerCase()) : undefined;
                patchLine(index, {
                  itemCode: item?.code ?? "",
                  mainGroup: item?.deptt || line.mainGroup,
                  unit: line.unit || (item?.unit ? item.unit.toUpperCase() : ""),
                  commodity: line.commodity || commodity?.name || "",
                  hsn: line.hsn || commodity?.tariffHeading || item?.hsn || "",
                });
              }} />
            </PhoneField>
            <PhoneField label="Main challan" wide>
              <Choice value={line.mainChallanNo} options={[...new Set(challans.map((c) => c.no))]} placeholder={buyer ? "Main challan" : "Buyer first"} onChange={(no) => pickChallan(index, no)} />
            </PhoneField>
            <PhoneField label="Commodity" wide>
              <Choice value={line.commodity} options={(L?.commodities ?? []).map((c) => c.name)} placeholder="Commodity" onChange={(name) => {
                const tax = L?.commodities.find((c) => c.name === name);
                patchLine(index, { commodity: name, hsn: tax?.tariffHeading || line.hsn });
              }} />
            </PhoneField>
            <PhoneField label="Packages">
              <Input inputMode="numeric" value={line.packages} onChange={(e) => patchLine(index, { packages: e.target.value.replace(/\D/g, "") })} className="bg-background text-right" />
            </PhoneField>
            <PhoneField label="Dispatch qty">
              <Input inputMode="decimal" value={line.qty} onChange={(e) => patchLine(index, { qty: e.target.value.replace(/[^\d.]/g, "") })} className="bg-background text-right" />
            </PhoneField>
            <PhoneField label="Unit">
              <Choice value={line.unit} options={L?.units ?? []} placeholder="Unit" onChange={(unit) => patchLine(index, { unit })} />
            </PhoneField>
            <PhoneField label="Balance">
              <p className="phone-read">{line.balanceQty || "—"}</p>
            </PhoneField>
          </PhoneStrip>
        ))}
        <Button type="button" variant="outline" onClick={() => setLines([...lines, emptySubsidiaryLine()])}>Add line</Button>
        <p className="text-sm">Total dispatch qty <strong className="tabular-nums">{totalQty.toLocaleString("en-IN", { maximumFractionDigits: 3 })}</strong></p>
      </PhoneOnly>
      <DesktopOnly>
      <div className="space-y-2 overflow-x-auto">
        <div className={`${subsidiaryColumns} text-xs font-medium text-muted-foreground`}>
          <span>Year</span><span>Main group</span><span>Item name</span><span>Main challan no.</span><span>Main challan date</span><span>Commodity name</span><span>T-heading</span><span>No. of pkgs</span><span>Dispatch qty</span><span>Qty unit</span><span>Balanced qty</span>
        </div>
        {lines.map((line, index) => (
          <div key={index} className={subsidiaryColumns}>
            <Input value={year} readOnly className="bg-muted/40" />
            <Choice value={line.mainGroup} options={L?.departments ?? []} placeholder="Group" onChange={(mainGroup) => patchLine(index, { mainGroup })} />
            <Choice value={line.itemCode ? itemName(line.itemCode) : ""} options={(L?.items ?? []).filter((item) => !line.mainGroup || item.deptt === line.mainGroup).map((item) => item.name)} placeholder="Item" onChange={(name) => {
              const item = L?.items.find((row) => row.name === name);
              const commodity = item?.commodity ? L?.commodities.find((c) => c.name.toLowerCase() === item.commodity!.toLowerCase()) : undefined;
              patchLine(index, {
                itemCode: item?.code ?? "",
                mainGroup: item?.deptt || line.mainGroup,
                unit: line.unit || (item?.unit ? item.unit.toUpperCase() : ""),
                commodity: line.commodity || commodity?.name || "",
                hsn: line.hsn || commodity?.tariffHeading || item?.hsn || "",
              });
            }} />
            <Choice value={line.mainChallanNo} options={[...new Set(challans.map((c) => c.no))]} placeholder={buyer ? "Main challan" : "Buyer first"} onChange={(no) => pickChallan(index, no)} />
            <Input type="date" value={dateValue(line.challanDate)} readOnly className="bg-muted/40" />
            <Choice value={line.commodity} options={(L?.commodities ?? []).map((c) => c.name)} placeholder="Commodity" onChange={(name) => {
              const tax = L?.commodities.find((c) => c.name === name);
              patchLine(index, { commodity: name, hsn: tax?.tariffHeading || line.hsn });
            }} />
            <Input value={line.hsn} readOnly className="bg-muted/40" />
            <Input inputMode="numeric" value={line.packages} onChange={(e) => patchLine(index, { packages: e.target.value.replace(/\D/g, "") })} className="bg-background text-right" />
            <Input inputMode="decimal" value={line.qty} onChange={(e) => patchLine(index, { qty: e.target.value.replace(/[^\d.]/g, "") })} className="bg-background text-right" />
            <Choice value={line.unit} options={L?.units ?? []} placeholder="Unit" onChange={(unit) => patchLine(index, { unit })} />
            <Input value={line.balanceQty} readOnly className="bg-muted/40 text-right" />
          </div>
        ))}
        <div className="flex items-center gap-3">
          <Button type="button" variant="outline" size="sm" onClick={() => setLines([...lines, emptySubsidiaryLine()])}>Add line</Button>
          <span className="ml-auto text-sm">Total dispatch qty <strong className="tabular-nums">{totalQty.toLocaleString("en-IN", { maximumFractionDigits: 3 })}</strong></span>
        </div>
      </div>
      </DesktopOnly>
      <div className="hidden md:block">
        <Button type="button" disabled={busy} onClick={() => void save()}>Save challan</Button>
      </div>
      <div className="app-sticky-actions fixed inset-x-0 z-20 border-t border-border bg-surface/95 p-3 backdrop-blur md:hidden">
        <Button type="button" className="w-full" disabled={busy} onClick={() => void save()}>Save challan</Button>
      </div>
      <div className="pb-action md:hidden" aria-hidden />
    </div>
  );
}
