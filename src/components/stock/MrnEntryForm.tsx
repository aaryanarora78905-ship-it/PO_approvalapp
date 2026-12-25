import { useEffect, useRef, useState } from "react";
import { Link } from "@tanstack/react-router";
import { useCallback } from "react";
import { useQuery } from "@tanstack/react-query";
import { useWalkApply } from "@/lib/test-walk-bus";
import { WALK_COMPANY, walkLoadDate } from "@/lib/test-walk";
import { withResetOnSave, type SavedProps } from "@/lib/reset-on-save";
import { ArrowLeft } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { getMrnCompanies, getMrnInternalRolls, getMrnLookups, getMrnYears, postMrn, type MrnFormKind } from "@/lib/mrn-api";
import { DesktopOnly, PhoneField, PhoneOnly, PhoneStrip, uniqueLabels } from "@/components/phone-entry";

const fieldClass =
  "flex h-9 w-full rounded-md border border-input bg-background px-3 text-sm shadow-sm focus-visible:outline-none focus-visible:ring-1 focus-visible:ring-ring";

const MATERIALS = ["PP", "HD", "RP", "Liner"];
const FABRIC_TYPES = [
  "TUBE", "FLAT", "CENTRE-CUT", "FLAT-GST", "TUBE-GST", "SULZER", "SPOUT", "LENO", "MOSQUITO",
  "FLAT BFL", "FLAT SPOUT", "GUZZET", "CONDUCTIVE", "TUBE CUT", "BFL", "S. FABRIC", "C. FABRIC",
];
const CSV_HEADERS = ["Material", "Party Roll No", "ROLL No", "Size(cm)", "Type", "Quality", "Metre", "GrossWt", "TareWt", "Remarks"];

const FORMS: Record<
  MrnFormKind,
  { title: string; blurb: string; documentLabel: string; needsDocument: boolean; lineGodown: boolean }
> = {
  withPo: {
    title: "Store Inwards with PO",
    blurb: "frmStoreInwardsMultiPO. Each line has its own godown. Roll Material opens one box per fabric item.",
    documentLabel: "PO number",
    needsDocument: true,
    lineGodown: true,
  },
  withPoNoIndent: {
    title: "Store Inwards with PO w/o Indent",
    blurb: "frmStoreInwardsMultiPOwithoutIndent. Each line has its own godown. Roll Material opens one box per fabric item.",
    documentLabel: "PO number",
    needsDocument: true,
    lineGodown: true,
  },
  withIndent: {
    title: "Store Inwards with Indent",
    blurb: "frmStoreInwardsMultiIndent. Each line has its own godown. Roll Material opens one box per fabric item.",
    documentLabel: "Indent number",
    needsDocument: true,
    lineGodown: true,
  },
  purchaseInvoice: {
    title: "Store Inwards with Purchase Invoice",
    blurb: "frmStoreInwardsMultiPIwithoutIndent. Each line has its own godown. Roll Material opens one box per fabric item.",
    documentLabel: "Purchase invoice number",
    needsDocument: true,
    lineGodown: true,
  },
  withoutPo: {
    title: "Store Inwards without PO",
    blurb: "frmStoreInwardsWithoutPO. Each line has its own godown. Roll Material opens one box per fabric item.",
    documentLabel: "Jobwork order (optional)",
    needsDocument: false,
    lineGodown: true,
  },
  jobwork: {
    title: "Store Inwards Against Jobwork",
    blurb: "frmStoreInwardsAgainstJobwork2. This form has no line godown and no roll boxes.",
    documentLabel: "Jobwork order number",
    needsDocument: true,
    lineGodown: false,
  },
  jro: {
    title: "Store Inwards Against Job Receipt Order",
    blurb: "frmStoreInwardsAgstJRO. This form has no line godown and no roll boxes.",
    documentLabel: "Job receipt order number",
    needsDocument: true,
    lineGodown: false,
  },
  salesReturn: {
    title: "Store Inwards for Sales Return",
    blurb: "FrmStoreInwardsofSalesReturn. This form has no line godown and no roll boxes.",
    documentLabel: "Sales invoice number",
    needsDocument: true,
    lineGodown: false,
  },
};

type LineKey =
  | "check" | "itemDesc" | "itemCode" | "godown" | "indentUnit" | "orderQty" | "pendingQty"
  | "challanQty" | "recdQty" | "qty" | "purpose" | "lineRemarks" | "poUnit" | "rate"
  | "indentSubCode" | "poNo" | "indentNo" | "advanceLicense" | "qtyPcs" | "cgstPer" | "cgstAmount"
  | "sgstPer" | "sgstAmount" | "igstPer" | "igstAmount" | "netWt" | "hsn" | "purchaseTransId"
  | "jobworkCode" | "jobSubCode" | "amount" | "commodity" | "returnQty";

type Line = Record<LineKey, string> & { check: string };

const WALK_ITEM: Record<string, string> = {
  RAW06298: "PP JINNENG HP550J",
  RAW06013: "Filler Soltex PTUFF23",
  RAW06393: "LLDPE KUNLUN DFDA7042",
  RAW05270: "LDPE Sumitomo L705",
  RAW06198: "UV PIL NFG 20LD",
  WIP00023: "PP UL Fabric With UV",
  WIP00003: "FIBC Bags With UV With Liner",
};

function walkLine(itemCode: string, qty: string, rate: string, godown: string, jobworkCode = "", jobSubCode = ""): Line {
  const amount = String(Math.round(Number(qty) * Number(rate) * 100) / 100);
  return {
    ...blankLine(), itemCode, itemDesc: WALK_ITEM[itemCode] ?? "", indentUnit: "Kgs",
    qty, challanQty: qty, recdQty: qty, netWt: qty, rate, amount, godown, jobworkCode, jobSubCode,
  };
}

function purchaseRoll(rollNo: string): EntryRow {
  return {
    material: "PP", partyRollNo: rollNo, rollNo, size: "160", type: "TUBE",
    quality: "PP UL Fabric With UV", metre: "50", gross: "250", tare: "0", net: "250", remarks: "",
  };
}

function blankLine(): Line {
  return {
    check: "", itemDesc: "", itemCode: "", godown: "", indentUnit: "", orderQty: "", pendingQty: "",
    challanQty: "", recdQty: "", qty: "", purpose: "", lineRemarks: "", poUnit: "", rate: "0",
    indentSubCode: "", poNo: "", indentNo: "", advanceLicense: "", qtyPcs: "", cgstPer: "", cgstAmount: "",
    sgstPer: "", sgstAmount: "", igstPer: "", igstAmount: "", netWt: "", hsn: "", purchaseTransId: "",
    jobworkCode: "", jobSubCode: "", amount: "", commodity: "", returnQty: "",
  };
}

const GST_COLS: { key: LineKey; label: string }[] = [
  { key: "cgstPer", label: "CGSTper" }, { key: "cgstAmount", label: "CGSTAmount" },
  { key: "sgstPer", label: "SGSTper" }, { key: "sgstAmount", label: "SGSTAmount" },
  { key: "igstPer", label: "IGSTper" }, { key: "igstAmount", label: "IGSTAmount" },
];

const PO_COLS: { key: LineKey; label: string; locked?: boolean }[] = [
  { key: "check", label: "Check" },
  { key: "itemDesc", label: "ItemDesc" },
  { key: "itemCode", label: "ItemCode" },
  { key: "godown", label: "Godown" },
  { key: "indentUnit", label: "IndentUnit" },
  { key: "orderQty", label: "OrderQty" },
  { key: "pendingQty", label: "PendingQty" },
  { key: "challanQty", label: "ChallanQty" },
  { key: "recdQty", label: "RecdQty" },
  { key: "qty", label: "AcceptedQty" },
  { key: "purpose", label: "Purpose" },
  { key: "lineRemarks", label: "Remarks" },
  { key: "poUnit", label: "POUnit" },
  { key: "rate", label: "Rate" },
  { key: "indentSubCode", label: "IndentSubCode" },
  { key: "poNo", label: "PONo" },
  { key: "advanceLicense", label: "Advancelicense" },
  { key: "qtyPcs", label: "Qtypcs" },
  ...GST_COLS,
  { key: "netWt", label: "NetWt" },
  { key: "hsn", label: "HSNCODE" },
];

const LINE_COLUMNS: Record<MrnFormKind, { key: LineKey; label: string; locked?: boolean }[]> = {
  withPo: PO_COLS,
  purchaseInvoice: PO_COLS,
  withPoNoIndent: [
    ...PO_COLS.slice(0, 16),
    { key: "purchaseTransId", label: "PurchaseTransId" },
    ...PO_COLS.slice(16),
  ],
  withIndent: PO_COLS.map((col) => (col.key === "poNo" ? { key: "indentNo" as const, label: "IndentNo" } : col)),
  withoutPo: [
    { key: "jobworkCode", label: "Jobworkcode" },
    { key: "jobSubCode", label: "JobSubCode" },
    { key: "itemCode", label: "ItemCode" },
    { key: "itemDesc", label: "ItemDesc" },
    { key: "indentUnit", label: "Unit" },
    { key: "challanQty", label: "ChallanQty" },
    { key: "recdQty", label: "RecdQty" },
    { key: "qty", label: "AcceptedQty" },
    { key: "rate", label: "Rate" },
    { key: "amount", label: "Amount" },
    { key: "purpose", label: "Purpose" },
    { key: "lineRemarks", label: "Remarks" },
    { key: "qtyPcs", label: "Qtypcs" },
    ...GST_COLS,
    { key: "netWt", label: "NetWT" },
    { key: "hsn", label: "HSNCODE" },
    { key: "godown", label: "Godown" },
  ],
  jobwork: [
    { key: "check", label: "Check" },
    { key: "itemCode", label: "ItemCode" },
    { key: "itemDesc", label: "ItemDesc" },
    { key: "indentUnit", label: "IndentUnit" },
    { key: "orderQty", label: "OrderQty" },
    { key: "pendingQty", label: "PendingQty" },
    { key: "challanQty", label: "ChallanQty" },
    { key: "recdQty", label: "RecdQty" },
    { key: "qty", label: "AcceptedQty" },
    { key: "purpose", label: "Purpose" },
    { key: "lineRemarks", label: "Remarks" },
    { key: "poUnit", label: "POUnit" },
    { key: "rate", label: "Rate" },
    { key: "indentSubCode", label: "IndentSubCode" },
    { key: "poNo", label: "PONo" },
    { key: "purchaseTransId", label: "PurchaseTransId" },
  ],
  jro: [
    { key: "check", label: "Check" },
    { key: "itemCode", label: "ItemCode" },
    { key: "itemDesc", label: "ItemDesc" },
    { key: "indentUnit", label: "IndentUnit" },
    { key: "orderQty", label: "OrderQty" },
    { key: "pendingQty", label: "PendingQty" },
    { key: "challanQty", label: "ChallanQty" },
    { key: "recdQty", label: "RecdQty" },
    { key: "qty", label: "AcceptedQty" },
    { key: "purpose", label: "Purpose" },
    { key: "lineRemarks", label: "Remarks" },
    { key: "poUnit", label: "POUnit" },
    { key: "rate", label: "Rate" },
    { key: "indentSubCode", label: "IndentSubCode" },
    { key: "poNo", label: "Job Order No" },
    { key: "purchaseTransId", label: "PurchaseTransId" },
  ],
  salesReturn: [
    { key: "check", label: "Click to Select" },
    { key: "commodity", label: "CommodityName" },
    { key: "itemCode", label: "ItemCode" },
    { key: "itemDesc", label: "Item Description" },
    { key: "qty", label: "Qty" },
    { key: "indentUnit", label: "Qty Unit" },
    { key: "returnQty", label: "Return Qty" },
  ],
};
type EntryRow = {
  material: string;
  partyRollNo: string;
  rollNo: string;
  size: string;
  type: string;
  quality: string;
  metre: string;
  gross: string;
  tare: string;
  net: string;
  remarks: string;
};
type Tick = { rollNo: string; netWt: number; ticked: boolean };
type Box = { id: number; itemCode: string; open: boolean; rows: EntryRow[]; ticks: Tick[]; copied: number };

let boxSeq = 1;
function blankRow(): EntryRow {
  return { material: "", partyRollNo: "", rollNo: "", size: "", type: "", quality: "", metre: "", gross: "", tare: "", net: "", remarks: "" };
}
function blankBox(itemCode = ""): Box {
  return { id: boxSeq++, itemCode, open: true, rows: [blankRow()], ticks: [], copied: -1 };
}

function netOf(row: EntryRow): string {
  const gross = Number(row.gross);
  const tare = Number(row.tare);
  if (!row.gross && !row.tare) return row.net;
  if (!Number.isFinite(gross) || !Number.isFinite(tare)) return row.net;
  return String(Math.round((gross - tare) * 1000) / 1000);
}

function parseCsv(text: string): string[][] {
  return text
    .split(/\r?\n/)
    .map((line) => line.split(",").map((cell) => cell.trim().replace(/^"|"$/g, "")))
    .filter((cells) => cells.some((cell) => cell.length > 0));
}

export const MrnEntryForm = withResetOnSave<{ kind: MrnFormKind }>(MrnEntryFormBody);

function MrnEntryFormBody({ kind, onSaved, lastSaved }: { kind: MrnFormKind } & SavedProps) {
  const copy = FORMS[kind];
  const [company, setCompany] = useState("");
  const [party, setParty] = useState("");
  const [documentNo, setDocumentNo] = useState("");
  const [billNo, setBillNo] = useState("");
  const [challanNo, setChallanNo] = useState("");
  const [billDate, setBillDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [challanDate, setChallanDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [vehicleNo, setVehicleNo] = useState("");
  const [transportName, setTransportName] = useState("");
  const [lrNoDate, setLrNoDate] = useState("");
  const [paymentTerms, setPaymentTerms] = useState("");
  const [ewayNo, setEwayNo] = useState("");
  const [ewayDate, setEwayDate] = useState("");
  const [gateInwardNo, setGateInwardNo] = useState("");
  const [gateInwardDate, setGateInwardDate] = useState("");
  const [remarks, setRemarks] = useState("");
  const [deptt, setDeptt] = useState("");
  const [category, setCategory] = useState("");
  const [subCategory, setSubCategory] = useState("");
  const [reportType, setReportType] = useState("");
  const [supplierName, setSupplierName] = useState("");
  const [purchaseType, setPurchaseType] = useState("");
  const [entryDate, setEntryDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [year, setYear] = useState("");
  const [agentName, setAgentName] = useState("");
  const [purchaseReportType, setPurchaseReportType] = useState("");
  const [itemName, setItemName] = useState("");
  const [exciseGatePass, setExciseGatePass] = useState("");
  const [dorBillBy, setDorBillBy] = useState("");
  const [exportRate, setExportRate] = useState(false);
  const [blDate, setBlDate] = useState("");
  const [attachmentName, setAttachmentName] = useState("");
  const [taxPct, setTaxPct] = useState({
    exDuty: "0", eduCess: "0", hiEdu: "0", vatCst: "4", addVat: "1", other: "0", tds: "0",
    vatAmt: "0", addVatAmt: "0", eduAmt: "0", hiEduAmt: "0", exDutyAmt: "0",
  });
  const [rowCount, setRowCount] = useState("10");
  const [charges, setCharges] = useState({
    freight: "", pkgFwd: "", otherChg: "", billAmount: "", discAmt: "", discAmt1: "", insuranceAmt: "",
    spDutyName: "", spDutyAmt: "", additionalDuty: "", serviceTax: "", roundOff: "", note: "", batchNo: "",
    taxInvoice: "yes", formToIssue: "", typeOfForm: "", formNo: "", formDate: "", billOfLading: "",
    billOfEntry: "", fobValue: "", cifValue: "", expenseHead: "",
  });
  const [godown, setGodown] = useState("");
  const [lines, setLines] = useState<Line[]>([blankLine()]);
  const [boxes, setBoxes] = useState<Box[]>([]);
  const [busy, setBusy] = useState(false);
  const fileRef = useRef<HTMLInputElement>(null);
  const importBox = useRef(0);
  const filledSupplier = useRef("");

  useEffect(() => {
    setSupplierName((current) => (current === "" || current === filledSupplier.current ? party : current));
    filledSupplier.current = party;
  }, [party]);

  const loadPurchase = useCallback(() => {
    setCompany(WALK_COMPANY);
    setParty("ZZ Test Supplier");
    setBillNo("P1");
    setChallanNo("P1");
    setBillDate(walkLoadDate());
    setChallanDate(walkLoadDate());
    setEntryDate(walkLoadDate());
    setCategory("");
    setSubCategory("");
    setLines([
      walkLine("RAW06298", "10000", "100", "Raw Material Godown"),
      walkLine("RAW06013", "5000", "30", "Raw Material Godown"),
      walkLine("RAW06393", "10000", "110", "Raw Material Godown"),
      walkLine("RAW05270", "10000", "150", "Raw Material Godown"),
      walkLine("RAW06198", "10000", "200", "Raw Material Godown"),
      walkLine("WIP00023", "1000", "130", "Roll Material Godown"),
    ]);
    setBoxes([{
      ...blankBox("WIP00023"),
      rows: ["P1-1", "P1-2", "P1-3", "P1-4"].map(purchaseRoll),
    }]);
  }, []);
  const loadJobIn = useCallback(() => {
    setCompany(WALK_COMPANY);
    setParty("ZZ Test Supplier");
    setBillNo("J1");
    setChallanNo("J1");
    setBillDate(walkLoadDate());
    setChallanDate(walkLoadDate());
    setEntryDate(walkLoadDate());
    setCategory("Job In");
    setSubCategory("Other");
    setLines([
      walkLine("RAW06298", "2000", "0", "Raw Material Godown"),
      walkLine("RAW05270", "200", "0", "Raw Material Godown"),
    ]);
    setBoxes([]);
  }, []);
  const loadJobSelf = useCallback(() => {
    setCompany(WALK_COMPANY);
    setParty("ZZ Test Supplier");
    setBillNo("ZZT-JIN-1");
    setChallanNo("ZZT-JW-1");
    setBillDate(walkLoadDate());
    setChallanDate(walkLoadDate());
    setEntryDate(walkLoadDate());
    setCategory("Job In");
    setSubCategory("Self");
    setLines([
      walkLine("WIP00003", "450", "0", "FIBC Bag Godown", "ZZT-JW-1", "1"),
      walkLine("WIP00003", "50", "0", "FIBC Bag Godown", "ZZT-JW-1", "2"),
    ]);
    setBoxes([]);
  }, []);
  useWalkApply([1, 102], loadPurchase);
  useWalkApply([3, 105], loadJobIn);
  useWalkApply([40, 136], loadJobSelf);
  const companiesQuery = useQuery({ queryKey: ["mrn-companies"], queryFn: getMrnCompanies, staleTime: 30 * 60_000 });
  const yearsQuery = useQuery({ queryKey: ["mrn-years"], queryFn: getMrnYears, staleTime: 30 * 60_000 });
  const lookupsQuery = useQuery({
    queryKey: ["mrn-lookups", company],
    queryFn: () => getMrnLookups(company),
    enabled: company.length > 0,
  });

  const vendor = lookupsQuery.data?.vendors.find((v) => v.firmName === party);
  const items = lookupsQuery.data?.items ?? [];
  const godowns = lookupsQuery.data?.godowns ?? [];
  const outside = !!vendor && !vendor.isInternal;

  function loomOf(code: string) {
    return items.find((item) => item.itemCode === code)?.loomType ?? "";
  }

  function isRollLine(line: Line) {
    return copy.lineGodown && line.godown.toLowerCase().includes("roll material") && loomOf(line.itemCode).length > 0;
  }

  function syncBoxes(nextLines: Line[]) {
    if (!copy.lineGodown) return;
    setBoxes((prev) => {
      const needed = nextLines.filter((line) => line.godown.toLowerCase().includes("roll material") && loomOf(line.itemCode).length > 0);
      const kept = prev.filter((box) => needed.some((line) => line.itemCode === box.itemCode) || box.itemCode === "");
      for (const line of needed) {
        if (!kept.some((box) => box.itemCode === line.itemCode)) kept.push(blankBox(line.itemCode));
      }
      return kept;
    });
  }

  function itemPatch(line: Line, code: string): Partial<Line> {
    const picked = items.find((item) => item.itemCode === code);
    if (!picked) return { itemCode: code };
    const noRate = !line.rate || Number(line.rate) === 0;
    return {
      itemCode: code,
      itemDesc: picked.itemName || line.itemDesc,
      indentUnit: picked.unit || line.indentUnit,
      poUnit: picked.unit || line.poUnit,
      hsn: picked.hsn || line.hsn,
      rate: noRate && picked.rate > 0 ? String(picked.rate) : line.rate,
    };
  }

  function setLine(index: number, patch: Partial<Line>) {
    setLines((rows) => {
      const next = rows.map((row, i) => (i === index ? { ...row, ...patch } : row));
      syncBoxes(next);
      return next;
    });
  }

  function patchBox(id: number, patch: (box: Box) => Box) {
    setBoxes((rows) => rows.map((box) => (box.id === id ? patch(box) : box)));
  }

  function setRow(boxId: number, index: number, patch: Partial<EntryRow>) {
    patchBox(boxId, (box) => ({
      ...box,
      rows: box.rows.map((row, i) => {
        if (i !== index) return row;
        const next = { ...row, ...patch };
        if ("gross" in patch || "tare" in patch) next.net = netOf(next);
        return next;
      }),
    }));
  }

  function downloadTemplate() {
    const blob = new Blob([CSV_HEADERS.join(",") + "\n"], { type: "text/csv" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = "roll-template.csv";
    link.click();
    URL.revokeObjectURL(url);
  }

  function onImportFile(file: File) {
    const reader = new FileReader();
    reader.onload = () => {
      const grid = parseCsv(String(reader.result ?? ""));
      if (grid.length < 2) {
        toast.error("The file has no rows.");
        return;
      }
      const header = grid[0].map((cell) => cell.toLowerCase());
      const col = (name: string) => header.indexOf(name.toLowerCase());
      const rows: EntryRow[] = grid.slice(1).map((cells) => {
        const row = blankRow();
        const take = (name: string) => {
          const i = col(name);
          return i >= 0 ? cells[i] ?? "" : "";
        };
        row.material = take("Material");
        row.partyRollNo = take("Party Roll No");
        row.rollNo = take("ROLL No");
        row.size = take("Size(cm)");
        row.type = take("Type");
        row.quality = take("Quality");
        row.metre = take("Metre");
        row.gross = take("GrossWt");
        row.tare = take("TareWt");
        row.remarks = take("Remarks");
        row.net = netOf(row);
        return row;
      });
      const id = importBox.current;
      patchBox(id, (box) => ({ ...box, rows: rows.length > 0 ? rows : [blankRow()] }));
    };
    reader.readAsText(file);
  }

  async function showRolls(box: Box) {
    const loom = loomOf(box.itemCode);
    if (!loom) {
      toast.error("Select a loom or needle item first.");
      return;
    }
    if (!billNo.trim()) {
      toast.error("Enter the bill number first. Show rolls matches that bill.");
      return;
    }
    try {
      const rolls = await getMrnInternalRolls(company, billNo.trim(), box.itemCode, loom);
      patchBox(box.id, (current) => ({
        ...current,
        ticks: rolls.map((roll) => ({ rollNo: roll.rollNo, netWt: roll.netWt, ticked: false })),
      }));
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "No rolls found");
    }
  }

  function copyAbove(box: Box, index: number) {
    if (index <= 0) return;
    const from = box.rows[index - 1];
    setRow(box.id, index, {
      material: from.material,
      size: from.size,
      type: from.type,
      quality: from.quality,
      metre: from.metre,
      gross: from.gross,
    });
  }

  async function save() {
    setBusy(true);
    try {
      const posted = lines.filter((line) => line.itemCode && (Number(line.qty) > 0 || Number(line.returnQty) > 0));
      const rolls = boxes.flatMap((box) => {
        if (outside) {
          return box.rows
            .filter((row) => row.rollNo.trim() && Number(row.net) > 0)
            .map((row) => ({ itemCode: box.itemCode, rollNo: row.rollNo.trim(), netWt: Number(row.net) }));
        }
        return box.ticks
          .filter((tick) => tick.ticked)
          .map((tick) => ({ itemCode: box.itemCode, rollNo: tick.rollNo, netWt: tick.netWt }));
      });
      const result = await postMrn({
        form: kind,
        companyName: company,
        partyName: party,
        documentNo,
        billNo,
        challanNo,
        billDate,
        challanDate,
        vehicleNo,
        transportName,
        lrNoDate,
        paymentTerms,
        ewayNo,
        ewayDate: ewayDate || null,
        gateInwardNo,
        gateInwardDate: gateInwardDate || null,
        remarks,
        deptt,
        category,
        subCategory,
        reportType,
        supplierName,
        purchaseType,
        charges: {
          freight: Number(charges.freight) || 0,
          pkgFwd: Number(charges.pkgFwd) || 0,
          otherChg: Number(charges.otherChg) || 0,
          billAmount: Number(charges.billAmount) || 0,
          discAmt: Number(charges.discAmt) || 0,
          discAmt1: Number(charges.discAmt1) || 0,
          insuranceAmt: Number(charges.insuranceAmt) || 0,
          spDutyName: charges.spDutyName,
          spDutyAmt: Number(charges.spDutyAmt) || 0,
          additionalDuty: Number(charges.additionalDuty) || 0,
          serviceTax: Number(charges.serviceTax) || 0,
          roundOff: Number(charges.roundOff) || 0,
          note: charges.note,
          batchNo: charges.batchNo,
          taxInvoice: charges.taxInvoice,
          formToIssue: charges.formToIssue,
          typeOfForm: charges.typeOfForm,
          formNo: charges.formNo,
          formDate: charges.formDate || null,
          billOfLading: charges.billOfLading,
          billOfEntry: charges.billOfEntry,
          fobValue: charges.fobValue,
          cifValue: charges.cifValue,
          expenseHead: charges.expenseHead,
        },
        godownName: copy.lineGodown ? posted[0]?.godown ?? "" : godown,
        lines: posted.map((line) => ({
          itemCode: line.itemCode,
          qty: Number(line.qty) || Number(line.returnQty),
          challanQty: Number(line.challanQty) || Number(line.qty),
          recdQty: Number(line.recdQty) || Number(line.qty),
          netWt: Number(line.netWt) || Number(line.qty),
          rate: Number(line.rate) || 0,
          godownName: copy.lineGodown ? line.godown : godown,
          indentSubCode: line.indentSubCode || line.jobSubCode,
          jobworkCode: line.jobworkCode,
          purpose: line.purpose,
          lineRemarks: line.lineRemarks,
          hsnCode: line.hsn,
          qtyPcs: Number(line.qtyPcs) || 0,
          cgstPer: Number(line.cgstPer) || 0,
          cgstAmount: Number(line.cgstAmount) || 0,
          sgstPer: Number(line.sgstPer) || 0,
          sgstAmount: Number(line.sgstAmount) || 0,
          igstPer: Number(line.igstPer) || 0,
          igstAmount: Number(line.igstAmount) || 0,
          purchaseTransId: Number(line.purchaseTransId) || 0,
        })),
        rolls: copy.lineGodown ? rolls : [],
      });
      toast.success(result.message);
      onSaved(result.srNo);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : "Save failed");
    } finally {
      setBusy(false);
    }
  }

  const rollLines = lines.filter(isRollLine);
  const showHost = copy.lineGodown && vendor && rollLines.length > 0;
  const columns = LINE_COLUMNS[kind];
  const showDepartment = kind === "withPo" || kind === "withPoNoIndent" || kind === "withIndent" || kind === "purchaseInvoice" || kind === "withoutPo" || kind === "salesReturn";
  const showCategory = showDepartment;
  const showSubCategory = showCategory || kind === "jobwork" || kind === "jro";
  const showPoType = kind !== "withoutPo" && kind !== "salesReturn";
  const subs = (lookupsQuery.data?.subCategories ?? []).filter((row) => !category || row.category === category);

  return (
    <div className="mx-auto max-w-6xl space-y-5">
      <Link to="/stock/mrn" className="inline-flex items-center gap-1 text-sm text-muted-foreground hover:text-foreground">
        <ArrowLeft className="h-4 w-4" /> MRN hub
      </Link>
      <div>
        <h1 className="text-2xl font-semibold tracking-tight">{copy.title}</h1>
        <p className="phone-hide-help mt-1 text-sm text-muted-foreground">{copy.blurb}</p>
      </div>

      <div className="grid gap-4 sm:grid-cols-2">
        <div className="space-y-1.5">
          <Label>Company</Label>
          <select className={fieldClass} value={company} onChange={(e) => { setCompany(e.target.value); setParty(""); setGodown(""); }}>
            <option value="">Choose company</option>
            {(companiesQuery.data ?? []).map((name) => (
              <option key={name} value={name}>{name}</option>
            ))}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Date</Label>
          <Input type="date" value={entryDate} onChange={(e) => setEntryDate(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>Year</Label>
          <select className={fieldClass} value={year} onChange={(e) => setYear(e.target.value)}>
            <option value="">Choose year</option>
            {(yearsQuery.data ?? []).map((name) => <option key={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Store Inwards No</Label>
          <Input value={lastSaved ?? ""} readOnly placeholder="Assigned on save" />
        </div>
        <div className="space-y-1.5">
          <Label>{kind === "salesReturn" ? "M.R. No" : "M.R.N. No"}</Label>
          <Input value={lastSaved ?? ""} readOnly placeholder="Assigned on save" />
        </div>
        <div className="space-y-1.5">
          <Label>{kind === "salesReturn" ? "Buyer Name" : "Party"}</Label>
          <select className={fieldClass} value={party} onChange={(e) => setParty(e.target.value)}>
            <option value="">Choose party</option>
            {(lookupsQuery.data?.vendors ?? []).map((v) => (
              <option key={v.firmName} value={v.firmName}>
                {v.firmName}{v.isInternal ? " (internal)" : " (outside)"}
              </option>
            ))}
          </select>
          {vendor && <p className="text-sm text-muted-foreground">GSTIN: {vendor.gstin || "not on the vendor"}</p>}
        </div>
        <div className="space-y-1.5">
          <Label>{copy.documentLabel}</Label>
          <Input value={documentNo} onChange={(e) => setDocumentNo(e.target.value)} />
        </div>
        {!copy.lineGodown && (
          <div className="space-y-1.5">
            <Label>Godown</Label>
            <select className={fieldClass} value={godown} onChange={(e) => setGodown(e.target.value)}>
              <option value="">Choose godown</option>
              {godowns.map((name) => (
                <option key={name} value={name}>{name}</option>
              ))}
            </select>
          </div>
        )}
        </div>

      <div className="grid gap-3 rounded-lg border border-border p-4 sm:grid-cols-3">
        <h2 className="sm:col-span-3 text-sm font-medium">Department and category</h2>
        {showDepartment && (
          <div className="space-y-1.5">
            <Label>Department</Label>
            <select className={fieldClass} value={deptt} onChange={(e) => setDeptt(e.target.value)}>
              <option value="">Choose department</option>
              {(lookupsQuery.data?.departments ?? []).map((name) => <option key={name}>{name}</option>)}
            </select>
          </div>
        )}
        {showCategory && (
          <div className="space-y-1.5">
            <Label>Category</Label>
            <select className={fieldClass} value={category} onChange={(e) => { setCategory(e.target.value); setSubCategory(""); }}>
              <option value="">Choose category</option>
              {(lookupsQuery.data?.categories ?? []).map((name) => <option key={name}>{name}</option>)}
            </select>
          </div>
        )}
        {showSubCategory && (
          <div className="space-y-1.5">
            <Label>Sub-category</Label>
            <select className={fieldClass} value={subCategory} onChange={(e) => setSubCategory(e.target.value)}>
              <option value="">Choose sub-category</option>
              {subs.map((row) => <option key={row.subCategory}>{row.subCategory}</option>)}
            </select>
          </div>
        )}
        <div className="space-y-1.5">
          <Label>Report type</Label>
          <select className={fieldClass} value={reportType} onChange={(e) => setReportType(e.target.value)}>
            <option value="">Choose report type</option>
            {(lookupsQuery.data?.reportTypes ?? []).map((name) => <option key={name}>{name}</option>)}
          </select>
        </div>
        <div className="space-y-1.5">
          <Label>Supplier name</Label>
          <Input value={supplierName} onChange={(e) => setSupplierName(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>Agent Name</Label>
          <Input value={agentName} onChange={(e) => setAgentName(e.target.value)} />
        </div>
        <div className="space-y-1.5">
          <Label>GSTIN</Label>
          <Input value={vendor?.gstin ?? ""} readOnly />
        </div>
        {(kind === "withPo" || kind === "withPoNoIndent" || kind === "withIndent" || kind === "purchaseInvoice") && (
          <div className="space-y-1.5">
            <Label>Purchase Report Type</Label>
            <Input value={purchaseReportType} onChange={(e) => setPurchaseReportType(e.target.value)} />
          </div>
        )}
        {(kind === "withPo" || kind === "withPoNoIndent" || kind === "withIndent" || kind === "purchaseInvoice") && (
          <div className="space-y-1.5">
            <Label>Item Name</Label>
            <Input value={itemName} onChange={(e) => setItemName(e.target.value)} />
          </div>
        )}
        {kind === "salesReturn" && (
          <div className="space-y-1.5">
            <Label>Dor of Bill By</Label>
            <Input value={dorBillBy} onChange={(e) => setDorBillBy(e.target.value)} />
          </div>
        )}
        {showPoType && (
          <div className="space-y-1.5">
            <Label>Type of PO</Label>
            <Input value={purchaseType} onChange={(e) => setPurchaseType(e.target.value)} />
          </div>
        )}
        {kind === "withoutPo" && (
          <div className="space-y-1.5">
            <Label>No of rows</Label>
            <Input value={rowCount} onChange={(e) => setRowCount(e.target.value)} />
          </div>
        )}
        <div className="flex flex-wrap items-end gap-2 sm:col-span-3">
          {kind === "withIndent" && <Button type="button" variant="outline" size="sm" onClick={() => toast.message("load Indent needs an approved indent. The test company has none yet, so type the line.")}>load Indent</Button>}
          {(kind === "withPo" || kind === "withPoNoIndent" || kind === "purchaseInvoice") && <Button type="button" variant="outline" size="sm" onClick={() => toast.message("View Details loads the purchase order lines. The test company has no PO lines yet, so type the line.")}>View Details</Button>}
          {kind === "withoutPo" && <Button type="button" variant="outline" size="sm" onClick={() => toast.message("Load JW Order lists jobwork challans for this party. The test company has none yet.")}>Load JW Order</Button>}
          {kind === "withoutPo" && <Button type="button" variant="outline" size="sm" onClick={() => toast.message("View JW opens the jobwork challan. The test company has none yet.")}>View JW</Button>}
          {(kind === "jobwork" || kind === "jro") && <Button type="button" variant="outline" size="sm" onClick={() => toast.message("View PO opens the order behind this jobwork. The test company has none yet.")}>View PO</Button>}
          {kind === "withoutPo" && (
            <Button type="button" variant="outline" size="sm" onClick={() => {
              const n = Math.max(1, Number(rowCount) || 1);
              setLines(Array.from({ length: n }, () => blankLine()));
            }}>
              Fill rows
            </Button>
          )}
        </div>
      </div>

      <div className="space-y-3 rounded-lg border border-border p-4">
        <h2 className="text-sm font-medium">Bill, vehicle and gate</h2>
        <div className="grid gap-3 sm:grid-cols-3">
          <div className="space-y-1.5"><Label>Bill number</Label><Input value={billNo} onChange={(e) => setBillNo(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>Bill date</Label><Input type="date" value={billDate} onChange={(e) => setBillDate(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>Challan number</Label><Input value={challanNo} onChange={(e) => setChallanNo(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>Challan date</Label><Input type="date" value={challanDate} onChange={(e) => setChallanDate(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>Vehicle no</Label><Input value={vehicleNo} onChange={(e) => setVehicleNo(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>Transport name</Label><Input value={transportName} onChange={(e) => setTransportName(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>L.R. no and date</Label><Input value={lrNoDate} onChange={(e) => setLrNoDate(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>Payment terms</Label><select className={fieldClass} value={paymentTerms} onChange={(e) => setPaymentTerms(e.target.value)}><option value="">Choose payment terms</option>{(lookupsQuery.data?.paymentTerms ?? []).map((name) => <option key={name}>{name}</option>)}</select></div>
          <div className="space-y-1.5"><Label>Excise Gate Pass</Label><Input value={exciseGatePass} onChange={(e) => setExciseGatePass(e.target.value)} /></div>
          <label className="flex items-center gap-2 self-end text-sm"><input type="checkbox" checked={charges.taxInvoice === "yes"} onChange={(e) => setCharges((row) => ({ ...row, taxInvoice: e.target.checked ? "yes" : "no" }))} /> Tax Invoice</label>
          <label className="flex items-center gap-2 self-end text-sm"><input type="checkbox" checked={exportRate} onChange={(e) => setExportRate(e.target.checked)} /> Export Rate</label>
          <div className="space-y-1.5"><Label>E-way no</Label><Input value={ewayNo} onChange={(e) => setEwayNo(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>E-way date</Label><Input type="date" value={ewayDate} onChange={(e) => setEwayDate(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>Gate inward no</Label><Input value={gateInwardNo} onChange={(e) => setGateInwardNo(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>Gate inward date</Label><Input type="date" value={gateInwardDate} onChange={(e) => setGateInwardDate(e.target.value)} /></div>
          <div className="space-y-1.5 sm:col-span-3"><Label>Remarks</Label><Input value={remarks} onChange={(e) => setRemarks(e.target.value)} /></div>
        </div>
      </div>

      {vendor && copy.lineGodown && (
        <p className="phone-hide-help text-sm text-muted-foreground">
          {vendor.isInternal
            ? "Internal vendor. A Roll Material line opens Show rolls. Tick the despatch rolls. Ticked kg must equal that line."
            : "Outside vendor. A Roll Material line opens the entry grid. Type each roll, or import the sheet. Entered kg must equal that line."}
        </p>
      )}

      <div className="space-y-3 rounded-lg border border-border p-4">
        <h2 className="text-sm font-medium">Inward Tax Amount</h2>
        <div className="grid gap-3 sm:grid-cols-4">
          {(
            [
              ["freight", "Frieght"], ["pkgFwd", "Pkg Forwarding"], ["otherChg", "Other Charge"], ["billAmount", "Bill Amount"],
              ["discAmt", "Discount Amount"], ["discAmt1", "Discount Amount 1"], ["insuranceAmt", "Insurance Amount"],
              ["spDutyName", "Sp Duty Name"], ["spDutyAmt", "SpDuty Amount"], ["additionalDuty", "Additional Duty"],
              ["serviceTax", "Service tax"], ["roundOff", "Round Off"], ["batchNo", "Batch No"], ["note", "Note"],
            ] as const
          ).map(([key, label]) => (
            <div key={key} className="space-y-1.5">
              <Label>{label}</Label>
              <Input value={charges[key]} onChange={(e) => setCharges((row) => ({ ...row, [key]: e.target.value }))} />
            </div>
          ))}
          <div className="space-y-1.5"><Label>ExDuty Amount</Label><Input value={taxPct.exDutyAmt} onChange={(e) => setTaxPct((row) => ({ ...row, exDutyAmt: e.target.value }))} /></div>
          <div className="space-y-1.5"><Label>Edu Cess Amount</Label><Input value={taxPct.eduAmt} onChange={(e) => setTaxPct((row) => ({ ...row, eduAmt: e.target.value }))} /></div>
          <div className="space-y-1.5"><Label>Hi Edu Amount</Label><Input value={taxPct.hiEduAmt} onChange={(e) => setTaxPct((row) => ({ ...row, hiEduAmt: e.target.value }))} /></div>
          <div className="space-y-1.5"><Label>Vat/CST Amount</Label><Input value={taxPct.vatAmt} onChange={(e) => setTaxPct((row) => ({ ...row, vatAmt: e.target.value }))} /></div>
          <div className="space-y-1.5"><Label>Add Vat Amount</Label><Input value={taxPct.addVatAmt} onChange={(e) => setTaxPct((row) => ({ ...row, addVatAmt: e.target.value }))} /></div>
          <div className="space-y-1.5"><Label>TDS</Label><Input value={taxPct.tds} onChange={(e) => setTaxPct((row) => ({ ...row, tds: e.target.value }))} /></div>
          {kind === "salesReturn" && <div className="space-y-1.5"><Label>Total Amount</Label><Input value={charges.billAmount} onChange={(e) => setCharges((row) => ({ ...row, billAmount: e.target.value }))} /></div>}
        </div>
      </div>

      <div className="space-y-3 rounded-lg border border-border p-4">
        <h2 className="text-sm font-medium">PO Tax Details / Tax Percentage</h2>
        <div className="grid gap-3 sm:grid-cols-4">
          <div className="space-y-1.5"><Label>ExDuty%</Label><Input value={taxPct.exDuty} onChange={(e) => setTaxPct((row) => ({ ...row, exDuty: e.target.value }))} /></div>
          <div className="space-y-1.5"><Label>Edu Cess%</Label><Input value={taxPct.eduCess} onChange={(e) => setTaxPct((row) => ({ ...row, eduCess: e.target.value }))} /></div>
          <div className="space-y-1.5"><Label>Hi Edu Cess%</Label><Input value={taxPct.hiEdu} onChange={(e) => setTaxPct((row) => ({ ...row, hiEdu: e.target.value }))} /></div>
          <div className="space-y-1.5"><Label>Vat/CST%</Label><Input value={taxPct.vatCst} onChange={(e) => setTaxPct((row) => ({ ...row, vatCst: e.target.value }))} /></div>
          <div className="space-y-1.5"><Label>Add Vat%</Label><Input value={taxPct.addVat} onChange={(e) => setTaxPct((row) => ({ ...row, addVat: e.target.value }))} /></div>
          <div className="space-y-1.5"><Label>Other</Label><Input value={taxPct.other} onChange={(e) => setTaxPct((row) => ({ ...row, other: e.target.value }))} /></div>
          <div className="space-y-1.5"><Label>Type</Label><Input value={purchaseType} onChange={(e) => setPurchaseType(e.target.value)} /></div>
        </div>
      </div>

      <div className="space-y-3 rounded-lg border border-border p-4">
        <h2 className="text-sm font-medium">Accounting</h2>
        <div className="grid gap-3 sm:grid-cols-4">
          <label className="flex items-center gap-2 self-end text-sm"><input type="checkbox" checked={charges.formToIssue === "yes"} onChange={(e) => setCharges((row) => ({ ...row, formToIssue: e.target.checked ? "yes" : "" }))} /> Form to Issue</label>
          {(
            [
              ["typeOfForm", "Type of Form"], ["formNo", "Form No"], ["formDate", "Form Date"], ["billOfLading", "B/L Number"],
              ["billOfEntry", "Bill of Entry No."], ["fobValue", "FOB Value"], ["cifValue", "CIF Value"],
              ["expenseHead", "Expense Head"],
            ] as const
          ).map(([key, label]) => (
            <div key={key} className="space-y-1.5">
              <Label>{label}</Label>
              <Input
                type={key === "formDate" ? "date" : "text"}
                value={charges[key]}
                onChange={(e) => setCharges((row) => ({ ...row, [key]: e.target.value }))}
              />
            </div>
          ))}
          <div className="space-y-1.5"><Label>B/L Date</Label><Input type="date" value={blDate} onChange={(e) => setBlDate(e.target.value)} /></div>
          <div className="space-y-1.5"><Label>Advance License</Label><Input value={lines[0]?.advanceLicense ?? ""} onChange={(e) => setLines((rows) => rows.map((line, i) => i === 0 ? { ...line, advanceLicense: e.target.value } : line))} /></div>
          <div className="space-y-1.5 sm:col-span-2">
            <Label>Attachment File</Label>
            <Input type="file" onChange={(e) => setAttachmentName(e.target.files?.[0]?.name ?? "")} />
            {attachmentName && <p className="text-xs text-muted-foreground">{attachmentName}</p>}
          </div>
        </div>
      </div>

      <div className="space-y-2">
        <div className="flex items-center justify-between">
          <h2 className="text-sm font-medium">Lines</h2>
          <Button type="button" variant="outline" size="sm" onClick={() => setLines((rows) => [...rows, blankLine()])}>
            Add line
          </Button>
        </div>
        <PhoneOnly className="space-y-3">
          {lines.map((line, index) => (
            <PhoneStrip key={index} title={`Line ${index + 1}`}>
              {columns.map((col) => (
                <PhoneField key={col.key} label={col.label} wide={col.key === "itemDesc" || col.key === "itemCode"} check={col.key === "check"}>
                  {col.key === "check" ? (
                    <input type="checkbox" checked={line.check === "1"} onChange={(e) => setLine(index, { check: e.target.checked ? "1" : "" })} />
                  ) : col.key === "itemCode" ? (
                    <select className={fieldClass} value={line.itemCode} onChange={(e) => setLine(index, itemPatch(line, e.target.value))}>
                      <option value="">Item</option>
                      {items.map((item) => <option key={item.itemCode} value={item.itemCode}>{item.itemCode}</option>)}
                    </select>
                  ) : col.key === "itemDesc" && !col.locked ? (
                    <Input list="mrn-item-names" value={line.itemDesc} onChange={(e) => {
                      const match = items.find((item) => item.itemName.toLowerCase() === e.target.value.trim().toLowerCase());
                      setLine(index, match ? { ...itemPatch(line, match.itemCode), itemDesc: e.target.value } : { itemDesc: e.target.value });
                    }} />
                  ) : col.key === "godown" ? (
                    <select className={fieldClass} value={line.godown} onChange={(e) => setLine(index, { godown: e.target.value })}>
                      <option value="">Godown</option>
                      {godowns.map((name) => <option key={name}>{name}</option>)}
                    </select>
                  ) : (
                    <Input value={line[col.key]} readOnly={col.locked} onChange={(e) => setLine(index, { [col.key]: e.target.value })} />
                  )}
                </PhoneField>
              ))}
            </PhoneStrip>
          ))}
        </PhoneOnly>
        <DesktopOnly>
        <div className="overflow-x-auto rounded-lg border border-border">
          <table className="w-full border-collapse text-sm">
            <thead>
              <tr className="text-left text-xs text-muted-foreground">
                {columns.map((col) => <th key={col.key} className="whitespace-nowrap px-2 py-2">{col.label}</th>)}
              </tr>
            </thead>
            <tbody>
              {lines.map((line, index) => (
                <tr key={index}>
                  {columns.map((col) => (
                    <td key={col.key} className="min-w-[7rem] p-1">
                      {col.key === "check" ? (
                        <input type="checkbox" checked={line.check === "1"} onChange={(e) => setLine(index, { check: e.target.checked ? "1" : "" })} />
                      ) : col.key === "itemCode" ? (
                        <select className={fieldClass} value={line.itemCode} onChange={(e) => setLine(index, itemPatch(line, e.target.value))}>
                          <option value="">Item</option>
                          {items.map((item) => <option key={item.itemCode} value={item.itemCode}>{item.itemCode}</option>)}
                        </select>
                      ) : col.key === "itemDesc" && !col.locked ? (
                        <Input list="mrn-item-names" value={line.itemDesc} onChange={(e) => {
                          const match = items.find((item) => item.itemName.toLowerCase() === e.target.value.trim().toLowerCase());
                          setLine(index, match ? { ...itemPatch(line, match.itemCode), itemDesc: e.target.value } : { itemDesc: e.target.value });
                        }} />
                      ) : col.key === "godown" ? (
                        <select className={fieldClass} value={line.godown} onChange={(e) => setLine(index, { godown: e.target.value })}>
                          <option value="">Godown</option>
                          {godowns.map((name) => <option key={name}>{name}</option>)}
                        </select>
                      ) : (
                        <Input value={line[col.key]} readOnly={col.locked} onChange={(e) => setLine(index, { [col.key]: e.target.value })} />
                      )}
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
          <datalist id="mrn-item-names">
            {items.map((item) => <option key={item.itemCode} value={item.itemName} />)}
          </datalist>
        </div>
        </DesktopOnly>
      </div>

      {showHost && (
        <div className="space-y-3 rounded-lg border border-border p-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h2 className="text-sm font-medium">Roll material. One box per fabric item.</h2>
            <Button type="button" variant="outline" size="sm" onClick={() => setBoxes((rows) => [...rows, blankBox("")])}>
              Add item
            </Button>
          </div>
          {boxes.map((box) => {
            const entered = box.rows.reduce((sum, row) => sum + (Number(row.net) || 0), 0);
            const ticked = box.ticks.filter((tick) => tick.ticked).reduce((sum, tick) => sum + tick.netWt, 0);
            const lineKg = lines.filter((line) => line.itemCode === box.itemCode).reduce((sum, line) => sum + (Number(line.qty) || 0), 0);
            const loom = loomOf(box.itemCode);
            return (
              <div key={box.id} className="rounded-md border border-border">
                <div className="flex flex-wrap items-center gap-2 border-b border-border px-3 py-2">
                  <Button type="button" size="sm" variant="ghost" className="desktop-only" onClick={() => patchBox(box.id, (current) => ({ ...current, open: !current.open }))}>
                    {box.open ? "v" : ">"}
                  </Button>
                  <select
                    className={`${fieldClass} max-w-xs`}
                    value={box.itemCode}
                    onChange={(e) => patchBox(box.id, (current) => ({ ...current, itemCode: e.target.value, ticks: [] }))}
                  >
                    <option value="">Item</option>
                    {rollLines.map((line) => (
                      <option key={line.itemCode} value={line.itemCode}>{line.itemCode}</option>
                    ))}
                  </select>
                  <span className="text-sm text-muted-foreground">{loom === "NeedleLoom" ? "Needle loom" : loom === "Loom" ? "Loom" : "Type"}</span>
                  <span className="text-sm">MRN kg {lineKg || 0}</span>
                  <span className="text-sm">{outside ? `Entered ${Math.round(entered * 1000) / 1000}` : `Ticked ${Math.round(ticked * 1000) / 1000}`}</span>
                  <Button
                    type="button"
                    size="sm"
                    variant="ghost"
                    className="ml-auto"
                    onClick={() => setBoxes((rows) => (rows.length <= 1 ? rows : rows.filter((row) => row.id !== box.id)))}
                  >
                    x
                  </Button>
                </div>
                {outside && (
                  <PhoneOnly className="space-y-3 p-3">
                    <div className="flex flex-wrap gap-2">
                      <Button type="button" size="sm" variant="outline" onClick={() => { importBox.current = box.id; fileRef.current?.click(); }}>
                        Import Excel
                      </Button>
                      <Button type="button" size="sm" variant="outline" onClick={() => patchBox(box.id, (current) => ({ ...current, rows: [...current.rows, blankRow()] }))}>
                        Add roll
                      </Button>
                    </div>
                    {box.rows.map((row, index) => {
                      const qualities = uniqueLabels([
                        "PP UL Fabric With UV",
                        ...items.map((item) => item.itemName),
                        ...boxes.flatMap((entry) => entry.rows.map((roll) => roll.quality)),
                      ]);
                      return (
                        <PhoneStrip key={index} title={row.rollNo || `Roll ${index + 1}`}>
                          <PhoneField label="Material">
                            <select className={fieldClass} value={row.material} onChange={(e) => setRow(box.id, index, { material: e.target.value })}>
                              <option value="" />
                              {MATERIALS.map((name) => <option key={name}>{name}</option>)}
                            </select>
                          </PhoneField>
                          <PhoneField label="Party roll">
                            <Input value={row.partyRollNo} onChange={(e) => setRow(box.id, index, { partyRollNo: e.target.value })} />
                          </PhoneField>
                          <PhoneField label="Roll no">
                            <Input value={row.rollNo} onChange={(e) => setRow(box.id, index, { rollNo: e.target.value })} />
                          </PhoneField>
                          <PhoneField label="Size">
                            <Input value={row.size} onChange={(e) => setRow(box.id, index, { size: e.target.value })} />
                          </PhoneField>
                          <PhoneField label="Type">
                            <select className={fieldClass} value={row.type} onChange={(e) => setRow(box.id, index, { type: e.target.value })}>
                              <option value="" />
                              {FABRIC_TYPES.map((name) => <option key={name}>{name}</option>)}
                            </select>
                          </PhoneField>
                          <PhoneField label="Quality" wide>
                            <select className={fieldClass} value={row.quality} onChange={(e) => setRow(box.id, index, { quality: e.target.value })}>
                              <option value="">Quality</option>
                              {qualities.map((name) => <option key={name}>{name}</option>)}
                            </select>
                          </PhoneField>
                          <PhoneField label="Metre">
                            <Input value={row.metre} onChange={(e) => setRow(box.id, index, { metre: e.target.value })} />
                          </PhoneField>
                          <PhoneField label="Gross">
                            <Input value={row.gross} onChange={(e) => setRow(box.id, index, { gross: e.target.value })} />
                          </PhoneField>
                          <PhoneField label="Tare">
                            <Input value={row.tare} onChange={(e) => setRow(box.id, index, { tare: e.target.value })} />
                          </PhoneField>
                          <PhoneField label="Net">
                            <Input value={row.net} onChange={(e) => setRow(box.id, index, { net: e.target.value })} />
                          </PhoneField>
                        </PhoneStrip>
                      );
                    })}
                  </PhoneOnly>
                )}
                {box.open && outside && (
                  <div className="desktop-only space-y-2 p-3">
                    <div className="flex flex-wrap gap-2">
                      <Button type="button" size="sm" variant="outline" onClick={() => { importBox.current = box.id; fileRef.current?.click(); }}>
                        Import Excel
                      </Button>
                      <Button type="button" size="sm" variant="outline" onClick={downloadTemplate}>Template</Button>
                      <Button type="button" size="sm" variant="outline" onClick={() => patchBox(box.id, (current) => ({ ...current, rows: [blankRow()], copied: -1 }))}>
                        Clear
                      </Button>
                      <span className="phone-hide-help self-center text-xs text-muted-foreground">F6 copies the row above. F8 copies. F9 pastes a new row. Net = gross − tare.</span>
                    </div>
                    <div className="overflow-x-auto">
                      <table className="w-full min-w-[980px] border-collapse text-sm">
                        <thead>
                          <tr className="text-left text-xs text-muted-foreground">
                            {["Material", "Party roll", "Roll no", "Size", "Type", "Quality", "Metre", "Gross", "Tare", "Net", ""].map((head) => (
                              <th key={head} className="px-2 py-1">{head}</th>
                            ))}
                          </tr>
                        </thead>
                        <tbody>
                          {box.rows.map((row, index) => (
                            <tr key={index}>
                              <td className="p-1">
                                <select className={fieldClass} value={row.material} onChange={(e) => setRow(box.id, index, { material: e.target.value })}>
                                  <option value="" />
                                  {MATERIALS.map((name) => <option key={name}>{name}</option>)}
                                </select>
                              </td>
                              <td className="p-1"><Input value={row.partyRollNo} onChange={(e) => setRow(box.id, index, { partyRollNo: e.target.value })} /></td>
                              <td className="p-1"><Input value={row.rollNo} onChange={(e) => setRow(box.id, index, { rollNo: e.target.value })} /></td>
                              <td className="p-1"><Input value={row.size} onChange={(e) => setRow(box.id, index, { size: e.target.value })} /></td>
                              <td className="p-1">
                                <select className={fieldClass} value={row.type} onChange={(e) => setRow(box.id, index, { type: e.target.value })}>
                                  <option value="" />
                                  {FABRIC_TYPES.map((name) => <option key={name}>{name}</option>)}
                                </select>
                              </td>
                              <td className="p-1">
                                <select className={fieldClass} value={row.quality} onChange={(e) => setRow(box.id, index, { quality: e.target.value })}>
                                  <option value="">Quality</option>
                                  {uniqueLabels(["PP UL Fabric With UV", ...items.map((item) => item.itemName), ...boxes.flatMap((entry) => entry.rows.map((roll) => roll.quality))]).map((name) => <option key={name}>{name}</option>)}
                                </select>
                              </td>
                              <td className="p-1"><Input value={row.metre} onChange={(e) => setRow(box.id, index, { metre: e.target.value })} /></td>
                              <td className="p-1"><Input value={row.gross} onChange={(e) => setRow(box.id, index, { gross: e.target.value })} /></td>
                              <td className="p-1"><Input value={row.tare} onChange={(e) => setRow(box.id, index, { tare: e.target.value })} /></td>
                              <td className="p-1"><Input value={row.net} onChange={(e) => setRow(box.id, index, { net: e.target.value })} /></td>
                              <td className="p-1 whitespace-nowrap">
                                <Button type="button" size="sm" variant="ghost" onClick={() => copyAbove(box, index)}>F6</Button>
                                <Button type="button" size="sm" variant="ghost" onClick={() => patchBox(box.id, (current) => ({ ...current, copied: index }))}>F8</Button>
                                <Button
                                  type="button"
                                  size="sm"
                                  variant="ghost"
                                  onClick={() => {
                                    if (box.copied < 0) return;
                                    const source = box.rows[box.copied];
                                    if (!source) return;
                                    patchBox(box.id, (current) => ({ ...current, rows: [...current.rows, { ...source, rollNo: "", net: netOf({ ...source, rollNo: "" }) }] }));
                                  }}
                                >
                                  F9
                                </Button>
                              </td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                    <Button type="button" size="sm" variant="outline" onClick={() => patchBox(box.id, (current) => ({ ...current, rows: [...current.rows, blankRow()] }))}>
                      Add roll
                    </Button>
                  </div>
                )}
                {!outside && (
                  <PhoneOnly className="space-y-2 p-3">
                    <Button type="button" size="sm" variant="outline" onClick={() => void showRolls(box)}>Show rolls</Button>
                    {box.ticks.map((tick, index) => (
                      <label key={tick.rollNo} className="flex items-center justify-between gap-3 rounded-md border border-border px-3 py-2 text-sm">
                        <span className="flex items-center gap-2">
                          <input
                            type="checkbox"
                            checked={tick.ticked}
                            onChange={(e) => patchBox(box.id, (current) => ({
                              ...current,
                              ticks: current.ticks.map((row, i) => (i === index ? { ...row, ticked: e.target.checked } : row)),
                            }))}
                          />
                          {tick.rollNo}
                        </span>
                        <span className="tabular-nums">{tick.netWt}</span>
                      </label>
                    ))}
                  </PhoneOnly>
                )}
                {box.open && !outside && (
                  <div className="desktop-only space-y-2 p-3">
                    <Button type="button" size="sm" variant="outline" onClick={() => void showRolls(box)}>Show rolls</Button>
                    {box.ticks.length > 0 && (
                      <div className="overflow-x-auto">
                        <table className="w-full text-sm">
                          <thead>
                            <tr className="text-left text-xs text-muted-foreground">
                              <th className="px-2 py-1">Tick</th>
                              <th className="px-2 py-1">Roll</th>
                              <th className="px-2 py-1">Net kg</th>
                            </tr>
                          </thead>
                          <tbody>
                            {box.ticks.map((tick, index) => (
                              <tr key={tick.rollNo}>
                                <td className="px-2 py-1">
                                  <input
                                    type="checkbox"
                                    checked={tick.ticked}
                                    onChange={(e) => patchBox(box.id, (current) => ({
                                      ...current,
                                      ticks: current.ticks.map((row, i) => (i === index ? { ...row, ticked: e.target.checked } : row)),
                                    }))}
                                  />
                                </td>
                                <td className="px-2 py-1">{tick.rollNo}</td>
                                <td className="px-2 py-1">{tick.netWt}</td>
                              </tr>
                            ))}
                          </tbody>
                        </table>
                      </div>
                    )}
                  </div>
                )}
              </div>
            );
          })}
          <input
            ref={fileRef}
            type="file"
            accept=".csv,text/csv"
            className="hidden"
            onChange={(e) => {
              const file = e.target.files?.[0];
              e.target.value = "";
              if (file) onImportFile(file);
            }}
          />
        </div>
      )}

      <div className="hidden md:block">
        <Button type="button" onClick={() => void save()} disabled={busy || (copy.needsDocument && documentNo.trim().length === 0)}>
          {busy ? "Saving" : "Save inward"}
        </Button>
      </div>
      <div className="app-sticky-actions fixed inset-x-0 z-20 border-t border-border bg-surface/95 p-3 backdrop-blur md:hidden">
        <Button type="button" className="w-full" onClick={() => void save()} disabled={busy || (copy.needsDocument && documentNo.trim().length === 0)}>
          {busy ? "Saving" : "Save inward"}
        </Button>
      </div>
      <div className="pb-action md:hidden" aria-hidden />
      {lastSaved && <p className="text-sm">Saved inward {lastSaved}. Run Stock Analysis for this company to see the kilograms.</p>}
    </div>
  );
}
