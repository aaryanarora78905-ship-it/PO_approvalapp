import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { getMrnCompanies } from "@/lib/mrn-api";
import { saveChallanDocument, saveExportDocument, saveFibcDocument, savePackingDocument, saveSmallBagDocument, saveSubsidiaryDocument } from "@/lib/invoice-rule-api";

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

function Field({ label, value, onChange, placeholder }: { label: string; value: string; onChange: (v: string) => void; placeholder?: string }) {
  return (
    <div className="space-y-1.5">
      <Label>{label}</Label>
      <Input value={value} placeholder={placeholder} onChange={(e) => onChange(e.target.value)} className="bg-background" />
    </div>
  );
}

function LineGrid({ columns, rows, onChange }: { columns: { key: string; label: string }[]; rows: Line[]; onChange: (rows: Line[]) => void }) {
  function setCell(index: number, key: string, value: string) {
    onChange(rows.map((row, i) => (i === index ? { ...row, [key]: value } : row)));
  }
  return (
    <div className="space-y-2 overflow-x-auto">
      {rows.map((row, index) => (
        <div key={index} className="grid gap-2" style={{ gridTemplateColumns: `repeat(${columns.length}, minmax(7rem, 1fr))` }}>
          {columns.map((column) => (
            <Input key={column.key} placeholder={column.label} value={row[column.key] ?? ""} onChange={(e) => setCell(index, column.key, e.target.value)} className="bg-background" />
          ))}
        </div>
      ))}
      <Button type="button" variant="outline" size="sm" onClick={() => onChange([...rows, Object.fromEntries(columns.map((c) => [c.key, ""]))])}>Add line</Button>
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

export function ExportInvoiceForm({ againstOrder }: { againstOrder: boolean }) {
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
        <Field label="Buyer" value={buyer} onChange={setBuyer} />
        <Field label="Invoice number" value={invoiceNo} onChange={setInvoiceNo} />
        <Field label="Invoice date" value={invoiceDate} onChange={setInvoiceDate} />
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
      <LineGrid columns={goodsColumns} rows={lines} onChange={setLines} />
      <Button type="button" disabled={busy} onClick={() => void save()}>Save invoice</Button>
    </div>
  );
}

export function PackingListForm() {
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
        <Field label="Buyer" value={buyer} onChange={setBuyer} />
        <Field label="Invoice number" value={invoiceNo} onChange={setInvoiceNo} />
        <Field label="Invoice date" value={invoiceDate} onChange={setInvoiceDate} />
        <Field label="Year" value={year} onChange={setYear} />
        <Field label="I/E code" value={ieCode} onChange={setIeCode} />
        <Field label="Buyer order number" value={orderNo} onChange={setOrderNo} />
        <Field label="Order date" value={orderDate} onChange={setOrderDate} />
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
        <Field label="Consignee" value={consignee} onChange={setConsignee} />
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
      <LineGrid columns={goodsColumns} rows={lines} onChange={setLines} />
      <Button type="button" disabled={busy} onClick={() => void save()}>Save packing list</Button>
    </div>
  );
}

const challanColumns = [
  { key: "itemCode", label: "Item code" },
  { key: "description", label: "Description of goods" },
  { key: "identification", label: "Identification" },
  { key: "qty", label: "Qty" },
  { key: "qtyDesc", label: "Qty description" },
  { key: "unit", label: "Unit" },
  { key: "rate", label: "Rate" },
  { key: "value", label: "Value" },
  { key: "hsn", label: "Tariff / HSN" },
  { key: "subCode", label: "Sub code" },
  { key: "cgstRate", label: "CGST %" },
  { key: "cgstAmt", label: "CGST" },
  { key: "sgstRate", label: "SGST %" },
  { key: "sgstAmt", label: "SGST" },
  { key: "igstRate", label: "IGST %" },
  { key: "igstAmt", label: "IGST" },
];

export function Challan5AForm() {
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
  const [lines, setLines] = useState<Line[]>([blankLine(challanColumns)]);
  const [busy, setBusy] = useState(false);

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
        <Field label="Challan date" value={challanDate} onChange={setChallanDate} />
        <Field label="Year" value={year} onChange={setYear} />
        <Field label="Job worker" value={worker} onChange={setWorker} />
        <Field label="Godown the material leaves" value={godown} onChange={setGodown} />
        <Field label="Nature of processing" value={nature} onChange={setNature} />
        <Field label="Expected days" value={days} onChange={setDays} />
        <Field label="Vehicle number" value={vehicle} onChange={setVehicle} />
        <Field label="Transporter" value={transporter} onChange={setTransporter} />
        <Field label="LR number" value={lrNo} onChange={setLrNo} />
        <Field label="Consignee" value={consignee} onChange={setConsignee} />
        <Field label="E-way number" value={eway} onChange={setEway} />
        <Field label="Description of goods" value={description} onChange={setDescription} />
        <Field label="Quantity" value={qty} onChange={setQty} />
        <Field label="Unit" value={unit} onChange={setUnit} />
        <Field label="Value" value={value} onChange={setValue} />
        <Field label="Remarks" value={remarks} onChange={setRemarks} />
      </div>
      <LineGrid columns={challanColumns} rows={lines} onChange={setLines} />
      <Button type="button" disabled={busy} onClick={() => void save()}>Save challan</Button>
    </div>
  );
}

const subsidiaryColumns = [
  { key: "mainChallanNo", label: "Main challan" },
  { key: "challanDate", label: "Challan date" },
  { key: "commodity", label: "Commodity" },
  { key: "hsn", label: "Heading" },
  { key: "packages", label: "Packages" },
  { key: "qty", label: "Qty" },
  { key: "unit", label: "Unit" },
  { key: "balanceQty", label: "Balance qty" },
  { key: "itemCode", label: "Item code" },
];

export function SubsidiaryChallanForm() {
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
  const [lines, setLines] = useState<Line[]>([blankLine(subsidiaryColumns)]);
  const [busy, setBusy] = useState(false);

  async function save() {
    if (!company || !buyer.trim() || !processor.trim()) {
      toast.error("Company, subsidiary buyer, and processor are required.");
      return;
    }
    setBusy(true);
    try {
      const result = await saveSubsidiaryDocument({
        companyName: company, buyer, processor, godown, year, issueDate, lrNo, lrDate, qtyDesc, remarks, vatType,
        vatPercent, vatAmount, total, nature, vehicle, transporter, place, placeDate, driverName: driver,
        driverAddress, destination, licenceNo: licence, licenceState, transactionNature: transaction,
        placeOfOrigin: origin, lines,
      });
      toast.success(result.message);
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
        <Field label="Subsidiary buyer" value={buyer} onChange={setBuyer} />
        <Field label="Processor" value={processor} onChange={setProcessor} />
        <Field label="Godown the return lands in" value={godown} onChange={setGodown} />
        <Field label="Year" value={year} onChange={setYear} />
        <Field label="Date of issue" value={issueDate} onChange={setIssueDate} />
        <Field label="LR number" value={lrNo} onChange={setLrNo} />
        <Field label="LR date" value={lrDate} onChange={setLrDate} />
        <Field label="Quantity description" value={qtyDesc} onChange={setQtyDesc} />
        <Field label="Remarks" value={remarks} onChange={setRemarks} />
        <Field label="VAT / CST type" value={vatType} onChange={setVatType} />
        <Field label="VAT %" value={vatPercent} onChange={setVatPercent} />
        <Field label="VAT amount" value={vatAmount} onChange={setVatAmount} />
        <Field label="Total amount" value={total} onChange={setTotal} />
        <Field label="Nature of processing" value={nature} onChange={setNature} />
        <Field label="Vehicle number" value={vehicle} onChange={setVehicle} />
        <Field label="Transporter" value={transporter} onChange={setTransporter} />
        <Field label="Place" value={place} onChange={setPlace} />
        <Field label="Place date" value={placeDate} onChange={setPlaceDate} />
        <Field label="Driver name" value={driver} onChange={setDriver} />
        <Field label="Driver address" value={driverAddress} onChange={setDriverAddress} />
        <Field label="Destination" value={destination} onChange={setDestination} />
        <Field label="Driver licence" value={licence} onChange={setLicence} />
        <Field label="Licence issuing state" value={licenceState} onChange={setLicenceState} />
        <Field label="Nature of transaction" value={transaction} onChange={setTransaction} />
        <Field label="Place of origin" value={origin} onChange={setOrigin} />
      </div>
      <LineGrid columns={subsidiaryColumns} rows={lines} onChange={setLines} />
      <Button type="button" disabled={busy} onClick={() => void save()}>Save challan</Button>
    </div>
  );
}

const bailColumns = [
  { key: "entryDate", label: "Date" },
  { key: "marketingOrder", label: "Marketing order" },
  { key: "buyerOrder", label: "Buyer order" },
  { key: "bailNo", label: "Bail no" },
  { key: "pieces", label: "Pieces" },
  { key: "weight", label: "Weight" },
  { key: "palletWt", label: "Pallet wt" },
  { key: "coverWt", label: "Cover wt" },
  { key: "colour", label: "Colour" },
  { key: "itemCode", label: "Bag item" },
  { key: "containerNo", label: "Container" },
  { key: "deptt", label: "Department" },
  { key: "remarks", label: "Remarks" },
];

function BagForm({ title, note, save }: { title: string; note: string; save: (body: unknown) => Promise<{ message: string }> }) {
  const [company, setCompany] = useState("");
  const [party, setParty] = useState("");
  const [invoiceNo, setInvoiceNo] = useState("");
  const [vehicle, setVehicle] = useState("");
  const [packingList, setPackingList] = useState("");
  const [remarks, setRemarks] = useState("");
  const [receiving, setReceiving] = useState("");
  const [internalMove, setInternalMove] = useState(false);
  const [lines, setLines] = useState<Line[]>([blankLine(bailColumns)]);
  const [busy, setBusy] = useState(false);

  async function onSave() {
    if (!company || !party.trim() || !invoiceNo.trim()) {
      toast.error("Company, party, and invoice number are required.");
      return;
    }
    setBusy(true);
    try {
      const result = await save({
        companyName: company, party, invoiceNo, vehicle, packingListNo: packingList, remarks,
        receivingCompany: receiving, internalMove, lines,
      });
      toast.success(result.message);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Failed");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto max-w-6xl space-y-4">
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">{title}</h1>
        <p className="mt-1 text-sm text-muted-foreground">{note}</p>
      </div>
      <div className="grid gap-3 sm:grid-cols-3">
        <div className="space-y-1.5"><Label>Company</Label><CompanySelect value={company} onChange={setCompany} /></div>
        <Field label="Party" value={party} onChange={setParty} />
        <Field label="Invoice number" value={invoiceNo} onChange={setInvoiceNo} />
        <Field label="Vehicle number" value={vehicle} onChange={setVehicle} />
        <Field label="Packing list number" value={packingList} onChange={setPackingList} />
        <Field label="Remarks" value={remarks} onChange={setRemarks} />
        <Field label="Receiving company" value={receiving} onChange={setReceiving} />
      </div>
      <label className="flex items-center gap-2 text-sm">
        <input type="checkbox" checked={internalMove} onChange={(e) => setInternalMove(e.target.checked)} />
        Internal despatch
      </label>
      <LineGrid columns={bailColumns} rows={lines} onChange={setLines} />
      <Button type="button" disabled={busy} onClick={() => void onSave()}>Save despatch</Button>
    </div>
  );
}

export function FibcDespatchForm() {
  return (
    <BagForm
      title="FIBC despatch"
      note="FrmFIBCDespatchEntry. Each bail is stored, then its weight leaves FIBC Bag Godown and the same kilograms land on Despatch."
      save={saveFibcDocument}
    />
  );
}

export function SmallBagDespatchForm() {
  return (
    <BagForm
      title="Small bag despatch"
      note="FrmSmallBagBailForDespatch_New. Party, invoice, and the bail rows are stored. The weight leaves Small Bag Godown and sits on Despatch."
      save={saveSmallBagDocument}
    />
  );
}
