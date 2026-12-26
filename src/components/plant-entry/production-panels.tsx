import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { Check, ChevronDown } from "lucide-react";
import { toast } from "sonner";
import { SearchableSelect } from "@/components/SearchableSelect";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { cn } from "@/lib/utils";
import { useWalkApply } from "@/lib/test-walk-bus";
import { walkLoadDate } from "@/lib/test-walk";
import { isTestApiBase } from "@/lib/api-config";
import { PhoneField, PhoneStrip, uniqueLabels } from "@/components/phone-entry";
import { EMPTY_LAM_USAGE, LaminationUsage, lamTotalsStats, lamUsageBody, lamUsageTotals, type LamUsage } from "@/components/plant-entry/lamination-usage";
import { WastageOnlyToggle } from "@/components/plant-entry/wastage-only-toggle";
import {
  deleteLoom,
  deleteNeedle,
  getLaminationRecent,
  getLaminationRolls,
  getLoomEntry,
  getLoomRecent,
  getLoomSetup,
  getNeedleRecent,
  getNeedleSetup,
  saveLamination,
  saveLoom,
  saveNeedle,
  type LoomFgItem,
  type LoomSetupAllocation,
} from "@/lib/plant-production-api";

type LoomRoll = {
  key: string;
  loom: string;
  rollNo: string;
  quality: string;
  mesh: string;
  gsm: string;
  sector: string;
  party: string;
  order: string;
  warp: string;
  weft: string;
  warpCode: string;
  weftCode: string;
  warpQty: string;
  weftQty: string;
  fg: string;
  metre: string;
  gross: string;
  tare: string;
  cover: string;
  net: string;
  gpm: string;
  actualGsm: string;
  remarks: string;
};

type BobbinSummary = { item: string; stock: number; qty: number };

type LoomMaster = {
  loom: string;
  quality: string;
  mesh: string;
  gsm: string;
  sector: string;
  party: string;
  order: string;
  warp: string;
  weft: string;
  warpCode: string;
  weftCode: string;
  /** FG item code saved to MISLOOMProductionEntryNew.FGItemCode */
  fg: string;
  /** Display name for header / FG combo */
  fgName: string;
  size: number;
  warpMesh: number;
  weftMesh: number;
  warpDnr: number;
  weftDnr: number;
  rfWidth: number;
  rfNo: number;
  shrinkage: number;
  tube: boolean;
};

type NeedleRow = {
  key: string;
  loom: string;
  rollNo: string;
  size: string;
  gpm: string;
  colour: string;
  marking: string;
  quality: string;
  net: string;
  party: string;
  order: string;
  remarks: string;
  fg: string;
};

type LamRoll = {
  key: string;
  category: "IN" | "OUT";
  rollNo: string;
  metre: string;
  gross: string;
  tare: string;
  net: string;
  quality: string;
  party: string;
  order: string;
  ulCode: string;
  lamCode: string;
  colour: string;
  lamSize: string;
  lamGsm: string;
  lamQuality: string;
  outsideRoll: string;
  lamMetre: string;
  lamGross: string;
  lamTare: string;
  lamNet: string;
  actualGpm: string;
  actualGsm: string;
  gsm: string;
  remarks: string;
  sector: string;
  internalRoll: string;
  originalNet: string;
  checked: boolean;
};

const ALLOCATIONS: LoomMaster[] = [
  { loom: "12", quality: "Circular 160 UL", mesh: "10", gsm: "78", sector: "Food", party: "RP Production", order: "Self", warp: "PP Tape 1100 DTEX", weft: "PP Tape 900 DTEX", warpCode: "", weftCode: "", fg: "UL160", fgName: "UL Fabric 160 GSM", size: 160, warpMesh: 10, weftMesh: 10, warpDnr: 1100, weftDnr: 900, rfWidth: 0, rfNo: 0, shrinkage: 0.02, tube: false },
  { loom: "18", quality: "Circular 180 UL", mesh: "12", gsm: "90", sector: "Chemical", party: "ABC Polymers", order: "PO-4418", warp: "PP Tape 1200 DTEX", weft: "PP Tape 1000 DTEX", warpCode: "", weftCode: "", fg: "UL180", fgName: "UL Fabric 180 GSM", size: 180, warpMesh: 12, weftMesh: 12, warpDnr: 1200, weftDnr: 1000, rfWidth: 0, rfNo: 0, shrinkage: 0.02, tube: false },
  { loom: "24", quality: "Circular 140 UL", mesh: "8", gsm: "65", sector: "Agro", party: "Self Production", order: "Self", warp: "PP Tape 900 DTEX", weft: "PP Tape 800 DTEX", warpCode: "", weftCode: "", fg: "UL140", fgName: "UL Fabric 140 GSM", size: 140, warpMesh: 8, weftMesh: 8, warpDnr: 900, weftDnr: 800, rfWidth: 0, rfNo: 0, shrinkage: 0.02, tube: false },
];

function toLoomMaster(row: LoomSetupAllocation): LoomMaster {
  return {
    loom: row.loom,
    quality: row.quality,
    mesh: row.mesh,
    gsm: row.gsm,
    sector: row.sector,
    party: row.party,
    order: row.order,
    warp: row.warp,
    weft: row.weft,
    warpCode: row.warpCode,
    weftCode: row.weftCode,
    fg: row.fg,
    fgName: row.fgName?.trim() || row.fg,
    size: row.size,
    warpMesh: row.warpMesh,
    weftMesh: row.weftMesh,
    warpDnr: row.warpDnr,
    weftDnr: row.weftDnr,
    rfWidth: row.rfWidth,
    rfNo: row.rfNo,
    shrinkage: row.shrinkage,
    tube: row.tube,
  };
}

const BOBBIN_STOCK = [
  { item: "PP Tape 1100 DTEX", stock: 842.5 },
  { item: "PP Tape 900 DTEX", stock: 610 },
  { item: "PP Tape 1200 DTEX", stock: 455.25 },
  { item: "PP Tape 1000 DTEX", stock: 388 },
  { item: "PP Tape 800 DTEX", stock: 274.8 },
];

const COLOURS = ["Natural", "White", "Blue", "Black", "Green"];
const NEEDLE_PARTIES = ["RP Production", "ABC Polymers", "Self Production"];
const NEEDLE_ORDERS: Record<string, string[]> = {
  "RP Production": ["Self"],
  "ABC Polymers": ["PO-4418", "PO-4422"],
  "Self Production": ["Self"],
};

const LAM_SEED: LamRoll[] = [
  seedLam("IN", "KP-L-I26J-01421", "1480", "186.40", "2.10", "184.30", "Circular 160 UL", "RP Production", "Self", "WIP00023", "WIP00025", "Natural"),
  seedLam("IN", "KP-L-I26J-01428", "1320", "162.00", "2.00", "48.50", "Circular 180 UL", "ABC Polymers", "PO-4418", "WIP00005", "WIP00007", "White"),
  seedLam("OUT", "OUT-26J-00914", "980", "121.75", "1.80", "119.95", "Circular 140 UL", "Self Production", "Self", "WIP00006", "WIP00008", "Blue"),
  seedLam("IN", "KP-L-I26J-01302LCUT", "640", "70.00", "0", "70.00", "Laminated cut 160", "RP Production", "Self", "", "", "Natural"),
];

function seedLam(
  category: "IN" | "OUT",
  rollNo: string,
  metre: string,
  gross: string,
  tare: string,
  net: string,
  quality: string,
  party: string,
  order: string,
  ulCode: string,
  lamCode: string,
  colour: string,
): LamRoll {
  return {
    key: rollNo,
    category,
    rollNo,
    metre,
    gross,
    tare,
    net,
    quality,
    party,
    order,
    ulCode,
    lamCode,
    colour,
    lamSize: "",
    lamGsm: "",
    lamQuality: quality,
    outsideRoll: "",
    lamMetre: metre,
    lamGross: "",
    lamTare: tare,
    lamNet: "",
    actualGpm: "",
    actualGsm: "",
    gsm: "",
    remarks: "",
    sector: category === "IN" ? "Food" : "Export",
    internalRoll: "",
    originalNet: net,
    checked: false,
  };
}

function num(value: string) {
  const n = Number(value);
  return Number.isFinite(n) ? n : 0;
}

function money(n: number) {
  return n.toLocaleString("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
}

function uid() {
  return crypto.randomUUID();
}

function emptyMaster(loom = ""): LoomMaster {
  return {
    loom,
    quality: "",
    mesh: "",
    gsm: "",
    sector: "",
    party: "",
    order: "",
    warp: "",
    weft: "",
    warpCode: "",
    weftCode: "",
    fg: "",
    fgName: "",
    size: 0,
    warpMesh: 0,
    weftMesh: 0,
    warpDnr: 0,
    weftDnr: 0,
    rfWidth: 0,
    rfNo: 0,
    shrinkage: 0,
    tube: false,
  };
}

function allocation(loom: string, masters: LoomMaster[]) {
  if (masters.length === 0) return emptyMaster(loom);
  return masters.find((row) => row.loom === loom) ?? masters[0];
}

function round2(value: number) {
  return Math.round(value * 100) / 100;
}

function stockOf(item: string, stock: { item: string; stock: number; itemCode?: string }[]) {
  const byName = stock.find((row) => row.item === item);
  if (byName) return byName.stock;
  return stock.find((row) => row.itemCode === item)?.stock ?? 0;
}

function calculateLoom(
  rolls: LoomRoll[],
  masters: LoomMaster[],
  stock: { item: string; stock: number; itemCode?: string }[],
  wastage = 0,
  loomWip = isTestApiBase(),
) {
  const next = rolls.map((row) => ({ ...row }));
  const consumed = new Map<string, number>();
  for (const row of next) {
    const metre = num(row.metre);
    const net = num(row.net);
    if (metre <= 0 || net <= 0) continue;
    const master = allocation(row.loom, masters);
    if (!row.warp) row.warp = master.warp;
    if (!row.weft) row.weft = master.weft;
    if (!row.warpCode) row.warpCode = master.warpCode;
    if (!row.weftCode) row.weftCode = master.weftCode;
    const shrinkage = master.shrinkage === 0 ? 1 : master.shrinkage;
    const mul = master.tube ? 2 : 1;
    const warpCon =
      ((master.warpDnr / 9000) * (master.size / 2.54) * ((mul * metre * master.warpMesh * (1 + shrinkage)) / 1000)) +
      ((master.warpDnr / 9000) * ((master.rfWidth * master.rfNo) / 2.54) * ((master.warpMesh * metre * (1 + shrinkage)) / 1000));
    const weftCon = ((master.weftMesh / 2.54) * master.size * mul * (master.weftDnr / 9000) * (metre / 1000)) * (1 + shrinkage);
    const total = warpCon + weftCon;
    const warpQty = total > 0 ? round2((net / total) * warpCon) : 0;
    const weftQty = round2(net - warpQty);
    row.warpQty = warpQty.toFixed(2);
    row.weftQty = weftQty.toFixed(2);
    const filled = fillLoomActuals(row, masters);
    row.gpm = filled.gpm;
    row.actualGsm = filled.actualGsm;
    if (loomWip) consumed.set("Loom WIP", round2((consumed.get("Loom WIP") ?? 0) + net));
    else {
      consumed.set(row.warp, round2((consumed.get(row.warp) ?? 0) + warpQty));
      consumed.set(row.weft, round2((consumed.get(row.weft) ?? 0) + weftQty));
    }
  }
  if (loomWip && wastage > 0) consumed.set("Loom WIP", round2((consumed.get("Loom WIP") ?? 0) + wastage));
  const summary: BobbinSummary[] = [...consumed.entries()].map(([item, qty]) => ({ item, stock: stockOf(item, stock), qty }));
  const over = summary.find((line) => line.qty > line.stock);
  return { rolls: next, summary, stockError: over ? `Consumption is above Loom Godown stock for ${over.item}.` : null };
}

function rollStem(rollNo: string) {
  const cut = rollNo.lastIndexOf("-");
  return cut < 0 ? "" : rollNo.slice(0, cut);
}

function rollIndexOf(rollNo: string) {
  const n = Number(rollNo.slice(rollNo.lastIndexOf("-") + 1));
  return Number.isFinite(n) ? n : 0;
}

function formatRollNo(stem: string, index: number) {
  return `${stem}-${String(index).padStart(5, "0")}`;
}

/** Same numbering the API applies on save: unsaved rolls continue after the next ERP index and any kept roll. */
function previewRollNos(rolls: LoomRoll[], next: string) {
  const map = new Map<string, string>();
  const stem = rollStem(next);
  if (!stem) return map;
  let index = rolls
    .filter((row) => row.rollNo && rollStem(row.rollNo) === stem)
    .reduce((max, row) => Math.max(max, rollIndexOf(row.rollNo) + 1), rollIndexOf(next));
  for (const row of rolls) {
    if (row.rollNo) continue;
    map.set(row.key, formatRollNo(stem, index));
    index++;
  }
  return map;
}

function fillLoomActuals(row: LoomRoll, masters: LoomMaster[]): LoomRoll {
  const metre = num(row.metre);
  const net = num(row.net);
  if (metre <= 0 || net <= 0) return { ...row, gpm: "", actualGsm: "" };
  const master = allocation(row.loom, masters);
  const mul = master.tube ? 2 : 1;
  const gpm = round2((net / metre) * 1000);
  const gsmBase = (master.size * mul) / 100;
  return {
    ...row,
    gpm: gpm.toFixed(2),
    actualGsm: (gsmBase > 0 ? round2(gpm / gsmBase) : 0).toFixed(2),
  };
}

function loomLogic(actualGsm: string, reqGsm: string) {
  const req = num(reqGsm);
  const ratio = req > 0 ? num(actualGsm) / req : 0;
  return ratio < 1.05 && ratio > 0.95 ? 0 : 1;
}

function walkLoomRolls(masters: LoomMaster[]): LoomRoll[] {
  return Array.from({ length: 20 }, () => {
    const row = loomRoll("1", masters);
    row.loom = "1";
    row.net = "250";
    row.gross = "255";
    row.tare = "5";
    row.metre = "1000";
    row.cover = "0";
    return fillLoomActuals(row, masters);
  });
}

function loomRoll(loom = "", masters: LoomMaster[] = []): LoomRoll {
  const row = allocation(loom || (masters[0]?.loom ?? ""), masters);
  return {
    key: uid(),
    ...row,
    rollNo: "",
    warpQty: "",
    weftQty: "",
    metre: "",
    gross: "",
    tare: "2",
    cover: "0",
    net: "",
    gpm: "",
    actualGsm: "",
    remarks: "",
  };
}

function needleRow(): NeedleRow {
  return {
    key: uid(),
    loom: "4",
    rollNo: "",
    size: "",
    gpm: "",
    colour: "Natural",
    marking: "",
    quality: "Webbing",
    net: "",
    party: "Self Production",
    order: "Self",
    remarks: "",
    fg: "WIP00032",
  };
}

export function LoomPanel({
  date,
  shift,
  company,
  userName,
  onSaved,
}: {
  date: string;
  shift: string;
  company: string;
  userName: string;
  onSaved: () => void;
}) {
  const [masters, setMasters] = useState<LoomMaster[]>(() => (company ? [] : ALLOCATIONS));
  const [fgItems, setFgItems] = useState<LoomFgItem[]>(() =>
    company ? [] : ALLOCATIONS.map((row) => ({ code: row.fg, name: row.fgName })),
  );
  const [stock, setStock] = useState<{ item: string; stock: number; itemCode?: string }[]>(() =>
    company ? [] : BOBBIN_STOCK,
  );
  const [loom, setLoom] = useState(() => (company ? "" : "12"));
  const [rolls, setRolls] = useState<LoomRoll[]>(() => [loomRoll(company ? "" : "12", company ? [] : ALLOCATIONS)]);
  const [wastage, setWastage] = useState("");
  const loomWip = isTestApiBase();
  const [wastageOnly, setWastageOnly] = useState(false);
  const walkFill = useRef(false);
  const loadLoomWalk = useCallback(() => {
    walkFill.current = true;
    setWastageOnly(false);
    setLoom("1");
    setWastage("100");
    setRolls(walkLoomRolls(masters));
  }, [masters]);
  useWalkApply([11, 114], loadLoomWalk);
  const [setupLoading, setSetupLoading] = useState(Boolean(company));
  /** Mobile roll cards stay collapsed until the user opens them deliberately. */
  const [expandedRollKeys, setExpandedRollKeys] = useState<Set<string>>(() => new Set());
  const [summary, setSummary] = useState<BobbinSummary[] | null>(null);
  const [savedId, setSavedId] = useState<string | null>(null);
  const [recent, setRecent] = useState<LoomSaved[]>(company ? [] : seedLoomRecent(date, shift));
  const [nextRollNo, setNextRollNo] = useState("");
  const [saving, setSaving] = useState(false);

  function toggleRollExpanded(key: string) {
    setExpandedRollKeys((prev) => {
      const next = new Set(prev);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      return next;
    });
  }

  useEffect(() => {
    if (!company) {
      setSetupLoading(false);
      return;
    }
    let cancel = false;
    setSetupLoading(true);
    setMasters([]);
    setStock([]);
    setFgItems([]);
    setNextRollNo("");
    getLoomSetup(company, date, userName)
      .then((data) => {
        if (cancel) return;
        setNextRollNo(data.nextRollNo ?? "");
        if (data.allocations.length === 0) {
          setMasters([]);
          setRolls([loomRoll("", [])]);
          setLoom("");
          toast.error("No active loom allocation for this unit / date in ERP.");
          return;
        }
        const mapped = data.allocations.map(toLoomMaster);
        setMasters(mapped);
        const fromApi = (data.fgItems ?? []).filter((row) => row.code);
        if (fromApi.length > 0) {
          setFgItems(fromApi);
        } else {
          setFgItems(
            mapped
              .filter((row) => row.fg)
              .map((row) => ({ code: row.fg, name: row.fgName || row.fg })),
          );
        }
        setStock(data.bobbins.map((row) => ({ item: row.item, stock: row.stock, itemCode: row.itemCode })));
        const nextLoom = mapped[0].loom;
        if (walkFill.current) {
          setLoom("1");
          setWastage("100");
          setRolls(walkLoomRolls(mapped));
        } else {
          setLoom(nextLoom);
          setRolls([loomRoll(nextLoom, mapped)]);
        }
        setSavedId(null);
        setSummary(null);
      })
      .catch((err) => {
        if (cancel) return;
        setMasters([]);
        setRolls([loomRoll("", [])]);
        toast.error(err instanceof Error ? err.message : "Could not load loom allocation from ERP");
      })
      .finally(() => {
        if (!cancel) setSetupLoading(false);
      });
    getLoomRecent(company, date, userName)
      .then((rows) => {
        if (cancel) return;
        setRecent(rows.map((row) => ({ id: String(row.id), date, shift: row.shift, loom: row.loom, rolls: row.rolls, net: row.net, bobbin: row.net, snapshot: [] })));
      })
      .catch(() => undefined);
    return () => {
      cancel = true;
    };
  }, [company, date, userName]);

  const fgOptions = (() => {
    const list = fgItems.map((row) => ({ value: row.code, label: row.name || row.code }));
    const seen = new Set(list.map((row) => row.value));
    for (const row of rolls) {
      if (row.fg && !seen.has(row.fg)) {
        const master = masters.find((item) => item.fg === row.fg);
        list.unshift({ value: row.fg, label: master?.fgName || row.fg });
        seen.add(row.fg);
      }
    }
    for (const row of masters) {
      if (row.fg && !seen.has(row.fg)) {
        list.push({ value: row.fg, label: row.fgName || row.fg });
        seen.add(row.fg);
      }
    }
    return list;
  })();
  const qualityOptions = uniqueLabels([
    ...masters.map((row) => row.quality),
    ...fgItems.map((row) => row.name),
    ...rolls.map((row) => row.quality),
  ]);
  const rollNet = rolls.reduce((sum, row) => sum + num(row.net), 0);
  const bobbinQty = rolls.reduce((sum, row) => {
    const split = num(row.warpQty) + num(row.weftQty);
    return sum + (split > 0 ? split : num(row.net));
  }, 0);
  const previews = previewRollNos(rolls, nextRollNo);

  function bobbinName(code: string, fallbackCode: string, fallbackName: string) {
    if (!code) return fallbackName;
    return stock.find((row) => row.itemCode === code)?.item || (code === fallbackCode ? fallbackName : code);
  }

  function patchRoll(key: string, patch: Partial<LoomRoll>) {
    setRolls((rows) =>
      rows.map((row) => {
        if (row.key !== key) return row;
        const next = { ...row, ...patch };
        if (patch.loom) {
          // ERP CurrentCellChanged: fill THAT loom's Prod_LoomAlocationMaster row
          const filled = allocation(patch.loom, masters);
          next.quality = filled.quality;
          next.mesh = filled.mesh;
          next.gsm = filled.gsm;
          next.sector = filled.sector;
          next.party = filled.party;
          next.order = filled.order;
          next.warp = filled.warp;
          next.weft = filled.weft;
          next.warpCode = filled.warpCode;
          next.weftCode = filled.weftCode;
          next.fg = filled.fg;
        }
        if ("gross" in patch || "tare" in patch || "cover" in patch) {
          const net = Math.max(0, num(next.gross) - num(next.tare) - num(next.cover));
          next.net = net ? net.toFixed(2) : "";
        }
        if (patch.loom || "metre" in patch || "gross" in patch || "tare" in patch || "cover" in patch || "net" in patch) {
          return fillLoomActuals(next, masters);
        }
        return next;
      }),
    );
  }

  function runCalculate(show: boolean) {
    if (company && masters.length === 0 && !wastageOnly) {
      toast.error("Wait for ERP loom allocation to load, then try again.");
      return null;
    }
    if (loomWip && wastageOnly) {
      if (num(wastage) <= 0) {
        toast.error("Enter the wastage produced.");
        return null;
      }
      const result = calculateLoom([], masters, stock, num(wastage), true);
      if (show) setSummary(result.summary);
      if (result.stockError) toast.error(result.stockError);
      return result;
    }
    const weighed = rolls.filter((row) => num(row.net) > 0);
    if (weighed.length === 0) {
      toast.error("Enter at least one roll with a net weight.");
      return null;
    }
    if (weighed.some((row) => num(row.metre) <= 0)) {
      toast.error("Enter metre for every roll with a net weight.");
      return null;
    }
    if (weighed.some((row) => row.fg.trim().length === 0)) {
      toast.error("Select an FG code.");
      return null;
    }
    if (num(wastage) < 0) {
      toast.error("Wastage cannot be negative.");
      return null;
    }
    const result = calculateLoom(rolls, masters, stock, loomWip ? num(wastage) : 0, loomWip);
    setRolls(result.rolls);
    if (show) setSummary(result.summary);
    if (result.stockError) toast.error(result.stockError);
    const net = result.rolls.reduce((sum, row) => sum + num(row.net), 0) + num(wastage);
    const consumed = result.summary.reduce((sum, row) => sum + row.qty, 0);
    if (Math.round(net * 1000) !== Math.round(consumed * 1000)) {
      toast.error("Consumption does not match production.");
      return null;
    }
    return result;
  }

  async function save() {
    if (saving) return;
    setSaving(true);
    try {
      await saveRolls();
    } finally {
      setSaving(false);
    }
  }

  async function saveRolls() {
    const result = runCalculate(true);
    if (!result) return;
    if (result.stockError) return;
    const net = result.rolls.reduce((sum, row) => sum + num(row.net), 0);
    const consumed = result.summary.reduce((sum, row) => sum + row.qty, 0);
    const weighed = result.rolls.filter((row) => num(row.net) > 0);
    if (!loomWip && company && weighed.some((row) => !row.warpCode.trim() || !row.weftCode.trim())) {
      toast.error("Warp/weft bobbin codes missing from allocation — pick a loom from ERP list.");
      return;
    }
    if (!company) {
      const id = savedId ?? `L-${recent.length + 1}`;
      const entry: LoomSaved = { id, date, shift, loom, rolls: weighed.length, net, bobbin: consumed, snapshot: result.rolls };
      setRecent((rows) => [entry, ...rows.filter((row) => row.id !== id)]);
      setSavedId(id);
      setSummary(result.summary);
      toast.success(`Loom ${loom} kept on this screen.`);
      onSaved();
      return;
    }
    try {
      const saved = await saveLoom({
        company,
        userName,
        entryDate: date,
        shift,
        recordLogId: savedId && /^\d+$/.test(savedId) ? Number(savedId) : null,
        rolls: (loomWip && wastageOnly ? [] : weighed).map((row) => ({
          loomNo: Number(row.loom) || 0,
          rollNo: row.rollNo,
          quality: row.quality,
          mesh: row.mesh,
          gsm: num(row.gsm),
          sector: row.sector,
          metre: num(row.metre),
          gross: num(row.gross),
          tare: num(row.tare),
          cover: num(row.cover),
          net: num(row.net),
          gpm: num(row.gpm),
          actualGsm: num(row.actualGsm),
          remarks: row.remarks,
          party: row.party,
          order: row.order,
          warpQty: loomWip ? num(row.net) : num(row.warpQty),
          weftQty: loomWip ? 0 : num(row.weftQty),
          warpCode: loomWip ? "" : row.warpCode,
          weftCode: loomWip ? "" : row.weftCode,
          warpName: loomWip ? "Loom WIP" : row.warp,
          weftName: loomWip ? "Loom WIP" : row.weft,
          fgCode: row.fg,
          logic: loomLogic(row.actualGsm, row.gsm),
        })),
        wastageKg: loomWip ? num(wastage) : 0,
        wastageBobbin: "",
      });
      walkFill.current = false;
      setSavedId(null);
      setWastage("");
      setWastageOnly(false);
      setRolls([loomRoll(loom, masters)]);
      setExpandedRollKeys(new Set());
      setNextRollNo((prev) => {
        const stem = rollStem(prev);
        const last = saved.rollNos
          .filter((rollNo) => rollStem(rollNo) === stem)
          .reduce((max, rollNo) => Math.max(max, rollIndexOf(rollNo)), 0);
        return stem && last >= rollIndexOf(prev) ? formatRollNo(stem, last + 1) : prev;
      });
      setSummary(result.summary);
      const listed = await getLoomRecent(company, date, userName);
      setRecent(listed.map((row) => ({ id: String(row.id), date, shift: row.shift, loom: row.loom, rolls: row.rolls, net: row.net, bobbin: row.net, snapshot: [] })));
      toast.success(`Loom entry saved. Record ${saved.recordLogId}.`);
      onSaved();
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Save failed");
    }
  }

  async function open(entry: LoomSaved) {
    setSavedId(entry.id);
    setLoom(entry.loom);
    setSummary(null);
    setExpandedRollKeys(new Set());
    if (entry.snapshot.length > 0) {
      setWastageOnly(entry.rolls === 0);
      setRolls(entry.snapshot);
      return;
    }
    if (!company || !/^\d+$/.test(entry.id)) return;
    try {
      const rows = await getLoomEntry(company, Number(entry.id), userName);
      if (rows.length === 0) {
        setWastageOnly(true);
        setWastage(String(entry.net));
        setRolls([loomRoll(entry.loom, masters)]);
        return;
      }
      setWastageOnly(false);
      setRolls(rows.map((row) => {
        const base = loomRoll(row.loom, masters);
        return {
          ...base,
          warp: bobbinName(row.warpCode, base.warpCode, base.warp),
          weft: bobbinName(row.weftCode, base.weftCode, base.weft),
          rollNo: row.rollNo,
          quality: row.quality,
          mesh: row.mesh,
          gsm: String(row.gsm),
          sector: row.sector,
          metre: String(row.metre),
          gross: String(row.gross),
          tare: String(row.tare),
          cover: String(row.cover),
          net: String(row.net),
          gpm: String(row.gpm),
          actualGsm: String(row.actualGsm),
          remarks: row.remarks,
          party: row.party,
          order: row.order,
          warpQty: String(row.warpQty),
          weftQty: String(row.weftQty),
          warpCode: row.warpCode,
          weftCode: row.weftCode,
          fg: row.fg,
        };
      }));
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Could not open the entry");
    }
  }

  function clear() {
    walkFill.current = false;
    setSavedId(null);
    setWastage("");
    setWastageOnly(false);
    const blank = loomRoll(loom, masters);
    setRolls([blank]);
    setExpandedRollKeys(new Set());
    setSummary(null);
  }

  return (
    <div className="space-y-5">
      {company && setupLoading ? (
        <p className="text-sm text-muted-foreground">Loading ERP loom allocation…</p>
      ) : null}
      {company && !setupLoading && masters.length === 0 ? (
        <p className="rounded-lg border border-destructive/30 bg-destructive/5 px-3 py-2 text-sm text-destructive">
          No ERP allocation loaded for this unit/date. Change unit/date or retry — demo looms are disabled when a company is selected.
        </p>
      ) : null}
      <section className="shadow-soft overflow-hidden rounded-2xl">
        <div className="border-b border-border/70 px-4 py-4 md:px-5">
          <p className="text-[11px] font-semibold uppercase tracking-[0.16em] text-primary">Loom</p>
          <h2 className="text-lg font-semibold tracking-tight">Rolls</h2>
        </div>
        <div className="border-b border-border/70 px-4 py-3 md:px-5">
          {loomWip ? <WastageOnlyToggle checked={wastageOnly} onChange={setWastageOnly} /> : null}
        </div>
        {/* Portrait phone: every roll field stays open in a left-right row */}
        {!(loomWip && wastageOnly) && (
        <div className="plant-portrait-cards space-y-3 px-3 py-3">
          {rolls.map((row, index) => {
            const gap = Math.abs(num(row.actualGsm) - num(row.gsm));
            const warn = num(row.actualGsm) > 0 && gap > 5;
            return (
              <PhoneStrip key={row.key} title={`Roll ${index + 1}${row.rollNo ? ` · ${row.rollNo}` : ""}`}>
                <PhoneField label="Loom no">
                  <Pick value={row.loom} options={masters.map((item) => item.loom)} placeholder="Loom" onChange={(loomNo) => patchRoll(row.key, { loom: loomNo })} />
                </PhoneField>
                <PhoneField label="FG code" wide>
                  <LabeledPick value={row.fg} options={fgOptions} placeholder="FG code" onChange={(fg) => patchRoll(row.key, { fg })} />
                </PhoneField>
                <PhoneField label="Quality" wide>
                  <Pick value={row.quality} options={qualityOptions} placeholder="Quality" onChange={(quality) => patchRoll(row.key, { quality })} />
                </PhoneField>
                <PhoneField label="Mesh">
                  <Input value={row.mesh} onChange={(e) => patchRoll(row.key, { mesh: e.target.value })} />
                </PhoneField>
                <PhoneField label="Req GSM">
                  <Num value={row.gsm} onChange={(gsm) => patchRoll(row.key, { gsm })} full />
                </PhoneField>
                <PhoneField label="Sector">
                  <Input value={row.sector} onChange={(e) => patchRoll(row.key, { sector: e.target.value })} />
                </PhoneField>
                <PhoneField label="Metre">
                  <Num value={row.metre} onChange={(metre) => patchRoll(row.key, { metre })} full />
                </PhoneField>
                <PhoneField label="Gross wt">
                  <Num value={row.gross} onChange={(gross) => patchRoll(row.key, { gross })} full />
                </PhoneField>
                <PhoneField label="Tare wt">
                  <Num value={row.tare} onChange={(tare) => patchRoll(row.key, { tare })} full />
                </PhoneField>
                <PhoneField label="Cover wt">
                  <Num value={row.cover} onChange={(cover) => patchRoll(row.key, { cover })} full />
                </PhoneField>
                <PhoneField label="Net wt">
                  <ReadNum value={row.net} full />
                </PhoneField>
                <PhoneField label="Actual GPM">
                  <ReadNum value={row.gpm} full />
                </PhoneField>
                <PhoneField label="Actual GSM">
                  <ReadNum value={row.actualGsm} warn={warn} full />
                </PhoneField>
                <PhoneField label="Party" wide>
                  <Input value={row.party} onChange={(e) => patchRoll(row.key, { party: e.target.value })} />
                </PhoneField>
                <PhoneField label="Marketing inv." wide>
                  <Input value={row.order} onChange={(e) => patchRoll(row.key, { order: e.target.value })} />
                </PhoneField>
                <PhoneField label="Remarks" wide>
                  <Input value={row.remarks} onChange={(e) => patchRoll(row.key, { remarks: e.target.value })} />
                </PhoneField>
                {loomWip ? (
                  <PhoneField label="Consumed item" wide>
                    <Input value="Loom WIP" readOnly />
                  </PhoneField>
                ) : (
                  <>
                    <PhoneField label="Warp bobbin" wide>
                      <Input value={row.warp} readOnly title={row.warpCode || undefined} />
                    </PhoneField>
                    <PhoneField label="Weft bobbin" wide>
                      <Input value={row.weft} readOnly title={row.weftCode || undefined} />
                    </PhoneField>
                    <PhoneField label="Warp qty">
                      <ReadNum value={row.warpQty} full />
                    </PhoneField>
                    <PhoneField label="Weft qty">
                      <ReadNum value={row.weftQty} full />
                    </PhoneField>
                  </>
                )}
              </PhoneStrip>
            );
          })}
        </div>
        )}

        {/* Desktop / landscape: dense table */}
        {!(loomWip && wastageOnly) && (
        <div className="plant-wide-layout">
          <GridFrame>
            <table className="w-max min-w-full border-separate border-spacing-0 text-sm">
              <thead>
                <tr>
                  <th className={groupTh()} colSpan={6}>Roll</th>
                  <th className={groupTh()} colSpan={5}>Weight</th>
                  <th className={groupTh()} colSpan={3}>Actual</th>
                  <th className={groupTh()} colSpan={2}>Order</th>
                  <th className={groupTh()} colSpan={loomWip ? 2 : 4}>Consumed item</th>
                  <th className={groupTh()} />
                </tr>
                <tr>
                  {(loomWip
                    ? ["Loom no", "Roll no", "Quality", "Mesh", "Req GSM", "Sector", "Metre", "Gross wt", "Tare wt", "Cover wt", "Net wt", "Actual GPM", "Actual GSM", "Remarks", "Party name", "Marketing inv. no.", "Consumed item", "FG code", ""]
                    : ["Loom no", "Roll no", "Quality", "Mesh", "Req GSM", "Sector", "Metre", "Gross wt", "Tare wt", "Cover wt", "Net wt", "Actual GPM", "Actual GSM", "Remarks", "Party name", "Marketing inv. no.", "Warp qty", "Weft qty", "Warp bobbin", "Weft bobbin", "FG code", ""]
                  ).map((label) => (
                    <th key={label || "x"} className={th(["Metre", "Gross wt", "Tare wt", "Cover wt", "Net wt", "Actual GPM", "Actual GSM", "Req GSM"].includes(label) ? "right" : "left")}>{label}</th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {rolls.map((row) => {
                  const gap = Math.abs(num(row.actualGsm) - num(row.gsm));
                  const warn = num(row.actualGsm) > 0 && gap > 5;
                  return (
                    <tr key={row.key} className="border-b border-border/60 last:border-b-0">
                      <td className="min-w-[5rem] px-2 py-2"><Pick value={row.loom} options={masters.map((item) => item.loom)} placeholder="Loom" onChange={(loomNo) => patchRoll(row.key, { loom: loomNo })} /></td>
                      <td className="px-2 py-2"><Input className="h-8 min-w-[11.5rem] font-mono text-xs" value={row.rollNo} placeholder={previews.get(row.key) ?? "On save"} title={row.rollNo || previews.get(row.key) || undefined} readOnly /></td>
                      <td className="min-w-[12rem] px-2 py-2"><Pick value={row.quality} options={qualityOptions} placeholder="Quality" onChange={(quality) => patchRoll(row.key, { quality })} /></td>
                      <td className="px-2 py-2"><Input className="h-8 w-24" value={row.mesh} onChange={(e) => patchRoll(row.key, { mesh: e.target.value })} /></td>
                      <td className="px-2 py-2"><Num value={row.gsm} onChange={(gsm) => patchRoll(row.key, { gsm })} /></td>
                      <td className="px-2 py-2"><Input className="h-8 min-w-[7rem]" value={row.sector} onChange={(e) => patchRoll(row.key, { sector: e.target.value })} /></td>
                      <td className="px-2 py-2"><Num value={row.metre} onChange={(metre) => patchRoll(row.key, { metre })} /></td>
                      <td className="px-2 py-2"><Num value={row.gross} onChange={(gross) => patchRoll(row.key, { gross })} /></td>
                      <td className="px-2 py-2"><Num value={row.tare} onChange={(tare) => patchRoll(row.key, { tare })} /></td>
                      <td className="px-2 py-2"><Num value={row.cover} onChange={(cover) => patchRoll(row.key, { cover })} /></td>
                      <td className="px-2 py-2"><ReadNum value={row.net} /></td>
                      <td className="px-2 py-2"><ReadNum value={row.gpm} /></td>
                      <td className="px-2 py-2"><ReadNum value={row.actualGsm} warn={warn} /></td>
                      <td className="px-2 py-2"><Input className="h-8 min-w-[8rem]" value={row.remarks} onChange={(e) => patchRoll(row.key, { remarks: e.target.value })} /></td>
                      {/* ERP: Party / Marketing Inv are free-text cells filled from THAT loom allocation — not party pickers across all looms */}
                      <td className="min-w-[10rem] px-2 py-2">
                        <Input className="h-8 min-w-[10rem]" value={row.party} onChange={(e) => patchRoll(row.key, { party: e.target.value })} />
                      </td>
                      <td className="min-w-[8rem] px-2 py-2">
                        <Input className="h-8 min-w-[8rem]" value={row.order} onChange={(e) => patchRoll(row.key, { order: e.target.value })} />
                      </td>
                      {loomWip ? (
                        <td className="min-w-[8rem] px-2 py-2">Loom WIP</td>
                      ) : (
                        <>
                          <td className="px-2 py-2"><ReadNum value={row.warpQty} /></td>
                          <td className="px-2 py-2"><ReadNum value={row.weftQty} /></td>
                          <td className="min-w-[8rem] px-2 py-2">{row.warp}</td>
                          <td className="min-w-[8rem] px-2 py-2">{row.weft}</td>
                        </>
                      )}
                      <td className="min-w-[12rem] px-2 py-2">
                        <LabeledPick
                          value={row.fg}
                          options={fgOptions}
                          placeholder="FG code"
                          onChange={(fg) => patchRoll(row.key, { fg })}
                        />
                      </td>
                      <td className="px-2 py-2 text-right">
                        <Button type="button" variant="ghost" size="sm" className="h-8 px-2 text-muted-foreground" disabled={rolls.length <= 1} onClick={() => setRolls((rows) => (rows.length <= 1 ? rows : rows.filter((item) => item.key !== row.key)))}>Remove</Button>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </GridFrame>
        </div>
        )}

        {!(loomWip && wastageOnly) && (
        <div className="hidden flex-wrap items-center justify-between gap-3 border-t border-border/70 px-4 py-3 md:flex md:px-5 landscape:flex">
          <p className="text-xs text-muted-foreground">{loomWip ? "Calculate checks GSM from the loom allocation. Consumption is Loom WIP, equal to roll net plus wastage." : "Calculate checks GSM from the loom allocation and splits net weight into warp and weft bobbin consumption."}</p>
          <div className="flex gap-2">
            <Button
              type="button"
              variant="outline"
              size="sm"
              onClick={() => {
                const next = loomRoll(loom, masters);
                setRolls((rows) => [...rows, next]);
                setExpandedRollKeys((prev) => new Set(prev).add(next.key));
              }}
            >
              Add roll
            </Button>
            <Button type="button" size="sm" onClick={() => runCalculate(true)}>Calculate</Button>
          </div>
        </div>
        )}

        {/* Portrait-phone sticky actions */}
        <div className="app-sticky-actions plant-portrait-only fixed inset-x-0 z-20 border-t border-border bg-surface/95 p-3 backdrop-blur">
          <div className="mx-auto flex max-w-7xl gap-2">
            {!(loomWip && wastageOnly) && (
            <Button
              type="button"
              variant="outline"
              className="flex-1"
              onClick={() => {
                const next = loomRoll(loom, masters);
                setRolls((rows) => [...rows, next]);
                setExpandedRollKeys((prev) => new Set(prev).add(next.key));
              }}
            >
              Add roll
            </Button>
            )}
            {!(loomWip && wastageOnly) && (
            <Button type="button" variant="secondary" className="flex-1" onClick={() => runCalculate(true)}>
              Calculate
            </Button>
            )}
            <Button type="button" className="flex-1" disabled={saving} onClick={() => void save()}>
              {saving ? "Saving…" : savedId ? "Update" : "Save"}
            </Button>
          </div>
        </div>
        <Dialog open={summary !== null} onOpenChange={(open) => !open && setSummary(null)}>
          <DialogContent className="sm:max-w-lg">
            <DialogHeader>
              <DialogTitle>{loomWip ? "Loom WIP consumption" : "Bobbin consumption summary"}</DialogTitle>
              <DialogDescription>{loomWip ? "Loom WIP in Loom Godown against the quantity this entry will consume." : "Bobbin stock in Loom Godown against the quantity this entry will consume."}</DialogDescription>
            </DialogHeader>
            <div className="overflow-hidden rounded-xl border border-border/70">
              <div className="grid grid-cols-[1fr_6.5rem_6.5rem] bg-muted/80 px-3 py-2 text-[11px] font-semibold uppercase tracking-[0.14em] text-muted-foreground">
                <span>Item</span>
                <span className="text-right">Stock</span>
                <span className="text-right">Consumed</span>
              </div>
              {(summary ?? []).map((line) => (
                <div key={line.item} className={cn("grid grid-cols-[1fr_6.5rem_6.5rem] border-t border-border/50 px-3 py-2.5 text-sm", line.qty > line.stock && "bg-destructive/10 text-destructive")}>
                  <span className="min-w-0 truncate">{line.item}</span>
                  <span className="text-right tabular-nums">{money(line.stock)}</span>
                  <span className="text-right font-medium tabular-nums">{money(line.qty)}</span>
                </div>
              ))}
            </div>
          </DialogContent>
        </Dialog>
        {loomWip ? (
        <div className="grid gap-3 border-t border-border/70 px-4 py-3 sm:grid-cols-3 md:px-5">
          <div className="space-y-1.5">
            <p className="text-xs font-medium text-muted-foreground">Wastage (kg)</p>
            <Num value={wastage} onChange={setWastage} full />
          </div>
          <p className="text-xs text-muted-foreground sm:col-span-2 sm:self-end">
            {wastageOnly
              ? "Only wastage is produced. Loom WIP consumed equals the wastage kilograms, and that wastage goes to Wastage Godown."
              : "Loom WIP consumed = roll net + wastage. Wastage goes to Wastage Godown. Rolls go straight to Roll Material Godown."}
          </p>
        </div>
        ) : null}
        <Totals
          stats={[
            ["Total consumption", money((loomWip && wastageOnly ? 0 : bobbinQty) + (loomWip ? num(wastage) : 0))],
            ["Production", money(loomWip && wastageOnly ? 0 : rollNet)],
            ["Wastage", money(loomWip ? num(wastage) : 0)],
            ["Rolls", String(loomWip && wastageOnly ? 0 : rolls.filter((row) => num(row.net) > 0).length)],
          ]}
          saved={savedId}
          saveDisabled={saving}
          onSave={save}
          onClear={clear}
          hideActionsOnMobile
          onDelete={
            savedId
              ? async () => {
                  try {
                    if (company && /^\d+$/.test(savedId)) await deleteLoom({ company, userName, entryDate: date, id: Number(savedId) });
                    setRecent((rows) => rows.filter((row) => row.id !== savedId));
                    clear();
                    toast.success("Deleted.");
                  } catch (err) {
                    toast.error(err instanceof Error ? err.message : "Delete failed");
                  }
                }
              : undefined
          }
        />
      </section>
      <Recent
        date={date}
        columns={["Date", "Shift", "Loom", "Rolls", "Net", "Bobbins"]}
        rows={recent.map((row) => ({
          id: row.id,
          active: row.id === savedId,
          cells: [row.date, row.shift, row.loom, String(row.rolls), money(row.net), money(row.bobbin)],
          onOpen: () => open(row),
        }))}
      />
      <div className="pb-action plant-portrait-only" aria-hidden />
    </div>
  );
}

type LoomSaved = {
  id: string;
  date: string;
  shift: string;
  loom: string;
  rolls: number;
  net: number;
  bobbin: number;
  snapshot: LoomRoll[];
};

function seedLoomRecent(date: string, shift: string): LoomSaved[] {
  const roll = loomRoll("18");
  roll.metre = "1500";
  roll.gross = "190";
  roll.tare = "2";
  roll.cover = "0.4";
  roll.net = "187.60";
  roll.warpQty = "109.60";
  roll.weftQty = "78.00";
  roll.gpm = "125.07";
  roll.actualGsm = "69.48";
  return [{ id: "L-earlier", date, shift, loom: "18", rolls: 1, net: 187.6, bobbin: 187.6, snapshot: [roll] }];
}

export function NeedlePanel({ date, shift, company, userName, onWalkDate }: { date: string; shift: string; company: string; userName: string; onWalkDate?: (date: string) => void }) {
  const [rows, setRows] = useState<NeedleRow[]>([needleRow()]);
  const [wastage, setWastage] = useState("");
  const loomWip = isTestApiBase();
  const [wastageOnly, setWastageOnly] = useState(false);
  const loadNeedleWalk = useCallback(() => {
    onWalkDate?.(walkLoadDate());
    setWastageOnly(false);
    setRows(["300", "200"].map((net) => ({ ...needleRow(), net, fg: "WIP00032" })));
    setWastage("20");
  }, [onWalkDate]);
  useWalkApply([21, 119], loadNeedleWalk);
  const [fgItems, setFgItems] = useState<LoomFgItem[]>([]);
  const [savedId, setSavedId] = useState<string | null>(null);
  const [recent, setRecent] = useState<NeedleSaved[]>(company ? [] : [
    { id: "N-earlier", date, shift, rolls: 2, net: 86.4, snapshot: [{ ...needleRow(), key: "n1", size: "40", gpm: "42", net: "44.2" }, { ...needleRow(), key: "n2", loom: "6", size: "25", fg: "PP Tie 25mm", quality: "PP Tie 25mm", net: "42.2" }] },
  ]);
  const net = rows.reduce((sum, row) => sum + num(row.net), 0);

  useEffect(() => {
    if (!company) return;
    let cancel = false;
    getNeedleSetup(company, date, userName)
      .then((data) => {
        if (cancel) return;
        const items = (data.fgItems ?? []).filter((row) => row.code);
        setFgItems(items);
        const preferred = items.find((row) => row.code === "WIP00032") ?? items[0];
        if (!preferred) return;
        setRows((current) => current.map((row) => (
          items.some((item) => item.code === row.fg)
            ? row
            : { ...row, fg: preferred.code, quality: preferred.name || row.quality }
        )));
      })
      .catch((err) => {
        if (!cancel) toast.error(err instanceof Error ? err.message : "Could not load webbing items");
      });
    getNeedleRecent(company, date, userName)
      .then((list) => {
        if (cancel) return;
        setRecent(list.map((row) => ({
          id: String(row.id),
          date,
          shift: row.shift,
          rolls: row.rollNo === "Wastage" ? 0 : 1,
          net: row.net,
          snapshot: [{ ...needleRow(), key: String(row.id), loom: row.loom, rollNo: row.rollNo, net: String(row.net) }],
        })));
      })
      .catch(() => undefined);
    return () => {
      cancel = true;
    };
  }, [company, date, userName]);

  function patch(key: string, next: Partial<NeedleRow>) {
    setRows((current) => current.map((row) => (row.key === key ? { ...row, ...next } : row)));
  }

  async function save() {
    if (loomWip && wastageOnly) {
      if (num(wastage) <= 0) {
        toast.error("Enter the wastage produced.");
        return;
      }
    } else if (net <= 0) {
      toast.error("Enter a net weight on at least one roll.");
      return;
    }
    const weighed = loomWip && wastageOnly ? [] : rows.filter((row) => num(row.net) > 0);
    if (!company) {
      const id = savedId ?? `N-${recent.length + 1}`;
      setRecent((list) => [{ id, date, shift, rolls: weighed.length, net: wastageOnly ? num(wastage) : net, snapshot: rows }, ...list.filter((row) => row.id !== id)]);
      setSavedId(id);
      toast.success("Needle loom rolls kept on this screen.");
      return;
    }
    try {
      const saved = await saveNeedle({
        company,
        userName,
        entryDate: date,
        shift,
        rolls: weighed.map((row) => ({
          transId: /^\d+$/.test(row.key) ? Number(row.key) : null,
          loomNo: Number(row.loom) || 0,
          rollNo: row.rollNo,
          size: num(row.size),
          reqGpm: num(row.gpm),
          colour: row.colour,
          marking: row.marking,
          quality: row.quality,
          net: num(row.net),
          party: row.party,
          order: row.order,
          remarks: row.remarks,
          fgCode: row.fg,
          rollType: "PP Webbing & Tie",
        })),
        wastageKg: loomWip ? num(wastage) : 0,
      });
      const preferred = fgItems.find((row) => row.code === "WIP00032") ?? fgItems[0];
      setRows([preferred ? { ...needleRow(), fg: preferred.code, quality: preferred.name || needleRow().quality } : needleRow()]);
      setSavedId(null);
      const listed = await getNeedleRecent(company, date, userName);
      setRecent(listed.map((row) => ({ id: String(row.id), date, shift: row.shift, rolls: row.rollNo === "Wastage" ? 0 : 1, net: row.net, snapshot: [{ ...needleRow(), key: String(row.id), loom: row.loom, rollNo: row.rollNo, net: String(row.net) }] })));
      toast.success(!loomWip
        ? "Needle loom rolls saved."
        : wastageOnly
        ? `Wastage saved. ${money(num(wastage))} kg of Loom WIP consumed and sent to Wastage Godown.`
        : `Needle loom rolls saved. ${money(net + num(wastage))} kg of Loom WIP consumed, ${money(num(wastage))} kg to Wastage Godown.`);
      setWastage("");
      setWastageOnly(false);
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Save failed");
    }
  }

  return (
    <div className="space-y-5">
      <section className="shadow-soft overflow-hidden rounded-2xl">
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border/70 px-4 py-4 md:px-5">
          <div>
            <p className="text-[11px] font-semibold uppercase tracking-[0.16em] text-primary">Needle loom</p>
            <h2 className="text-lg font-semibold tracking-tight">Webbing rolls</h2>
          </div>
          <span className="rounded-full bg-primary/10 px-3 py-1 text-xs font-medium text-primary">PP Webbing & Tie</span>
        </div>
        <div className="border-b border-border/70 px-4 py-3 md:px-5">
          {loomWip ? <WastageOnlyToggle checked={wastageOnly} onChange={setWastageOnly} /> : null}
        </div>
        {!(loomWip && wastageOnly) && (
        <>
        <div className="plant-portrait-cards space-y-3 px-3 py-3">
          {rows.map((row, index) => (
            <PhoneStrip key={row.key} title={`Roll ${index + 1}`}>
              <PhoneField label="Loom no">
                <Input value={row.loom} onChange={(e) => patch(row.key, { loom: e.target.value })} />
              </PhoneField>
              <PhoneField label="FG code" wide>
                <LabeledPick
                  value={row.fg}
                  options={fgItems.map((item) => ({ value: item.code, label: `${item.code} ${item.name}`.trim() }))}
                  placeholder="FG code"
                  onChange={(fg) => {
                    const item = fgItems.find((entry) => entry.code === fg);
                    patch(row.key, { fg, quality: item?.name || row.quality });
                  }}
                />
              </PhoneField>
              <PhoneField label="Quality" wide>
                <Pick value={row.quality} options={uniqueLabels([...fgItems.map((item) => item.name), row.quality])} placeholder="Quality" onChange={(quality) => patch(row.key, { quality })} />
              </PhoneField>
              <PhoneField label="Size (cm)">
                <Num value={row.size} onChange={(size) => patch(row.key, { size })} full />
              </PhoneField>
              <PhoneField label="Req GPM">
                <Num value={row.gpm} onChange={(gpm) => patch(row.key, { gpm })} full />
              </PhoneField>
              <PhoneField label="Colour">
                <Pick value={row.colour} options={COLOURS} placeholder="Colour" onChange={(colour) => patch(row.key, { colour })} />
              </PhoneField>
              <PhoneField label="Marking">
                <Input value={row.marking} onChange={(e) => patch(row.key, { marking: e.target.value })} />
              </PhoneField>
              <PhoneField label="Net wt">
                <Num value={row.net} onChange={(netWeight) => patch(row.key, { net: netWeight })} full />
              </PhoneField>
              <PhoneField label="Party" wide>
                <Pick value={row.party} options={NEEDLE_PARTIES} placeholder="Party" onChange={(party) => patch(row.key, { party, order: NEEDLE_ORDERS[party]?.[0] ?? "" })} />
              </PhoneField>
              <PhoneField label="Invoice" wide>
                <Pick value={row.order} options={NEEDLE_ORDERS[row.party] ?? []} placeholder="Invoice" onChange={(order) => patch(row.key, { order })} />
              </PhoneField>
              <PhoneField label="Remarks" wide>
                <Input value={row.remarks} onChange={(e) => patch(row.key, { remarks: e.target.value })} />
              </PhoneField>
            </PhoneStrip>
          ))}
        </div>
        <div className="plant-wide-layout">
        <GridFrame>
          <table className="w-max min-w-full border-separate border-spacing-0 text-sm">
            <thead>
              <tr>
                <th className={groupTh()} colSpan={7}>Roll</th>
                <th className={groupTh()} colSpan={1}>Weight</th>
                <th className={groupTh()} colSpan={4}>Order</th>
                <th className={groupTh()} />
              </tr>
              <tr>
                {["Loom no", "Roll no", "Size (cm)", "Req GPM", "Colour", "Marking", "Quality", "Net wt", "Party name", "Marketing inv. no.", "Remarks", "FG code", ""].map((label) => (
                  <th key={label || "x"} className={th(label === "Net wt" || label === "Size (cm)" || label === "Req GPM" ? "right" : "left")}>{label}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {rows.map((row) => (
                <tr key={row.key} className="border-b border-border/60 last:border-b-0">
                  <td className="px-2 py-2"><Input className="h-8 w-16 text-right tabular-nums" value={row.loom} onChange={(e) => patch(row.key, { loom: e.target.value })} /></td>
                  <td className="px-2 py-2"><Input className="h-8 min-w-[9rem] font-mono text-xs" value={row.rollNo} placeholder="On save" onChange={(e) => patch(row.key, { rollNo: e.target.value })} /></td>
                  <td className="px-2 py-2"><Num value={row.size} onChange={(size) => patch(row.key, { size })} /></td>
                  <td className="px-2 py-2"><Num value={row.gpm} onChange={(gpm) => patch(row.key, { gpm })} /></td>
                  <td className="min-w-[8rem] px-2 py-2"><Pick value={row.colour} options={COLOURS} placeholder="Colour" onChange={(colour) => patch(row.key, { colour })} /></td>
                  <td className="px-2 py-2"><Input className="h-8" value={row.marking} onChange={(e) => patch(row.key, { marking: e.target.value })} /></td>
                  <td className="min-w-[8rem] px-2 py-2"><Pick value={row.quality} options={uniqueLabels([...fgItems.map((item) => item.name), row.quality])} placeholder="Quality" onChange={(quality) => patch(row.key, { quality })} /></td>
                  <td className="px-2 py-2"><Num value={row.net} onChange={(netWeight) => patch(row.key, { net: netWeight })} /></td>
                  <td className="min-w-[10rem] px-2 py-2">
                    <Pick
                      value={row.party}
                      options={NEEDLE_PARTIES}
                      placeholder="Party"
                      onChange={(party) => patch(row.key, { party, order: NEEDLE_ORDERS[party]?.[0] ?? "" })}
                    />
                  </td>
                  <td className="min-w-[8rem] px-2 py-2">
                    <Pick value={row.order} options={NEEDLE_ORDERS[row.party] ?? []} placeholder="Invoice" onChange={(order) => patch(row.key, { order })} />
                  </td>
                  <td className="px-2 py-2"><Input className="h-8 min-w-[7rem]" value={row.remarks} onChange={(e) => patch(row.key, { remarks: e.target.value })} /></td>
                  <td className="min-w-[12rem] px-2 py-2">
                    <LabeledPick
                      value={row.fg}
                      options={fgItems.map((item) => ({ value: item.code, label: `${item.code} ${item.name}`.trim() }))}
                      placeholder="FG code"
                      onChange={(fg) => {
                        const item = fgItems.find((row) => row.code === fg);
                        patch(row.key, { fg, quality: item?.name || row.quality });
                      }}
                    />
                  </td>
                  <td className="px-2 py-2">
                    <Button type="button" variant="ghost" size="sm" className="h-8 px-2 text-muted-foreground" onClick={() => setRows((current) => current.filter((item) => item.key !== row.key))}>Remove</Button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </GridFrame>
        </div>
        </>
        )}
        {!(loomWip && wastageOnly) && (
        <div className="hidden px-4 py-2 md:block md:px-5 landscape:block">
          <Button type="button" variant="outline" size="sm" onClick={() => setRows((current) => [...current, needleRow()])}>Add roll</Button>
        </div>
        )}
        <div className="app-sticky-actions plant-portrait-only fixed inset-x-0 z-20 border-t border-border bg-surface/95 p-3 backdrop-blur">
          <div className="mx-auto flex max-w-7xl gap-2">
            {!(loomWip && wastageOnly) && <Button type="button" variant="outline" className="flex-1" onClick={() => setRows((current) => [...current, needleRow()])}>Add roll</Button>}
            <Button type="button" className="flex-1" onClick={() => void save()}>{savedId ? "Update" : "Save"}</Button>
          </div>
        </div>
        {loomWip ? (
        <div className="grid gap-3 border-t border-border/70 px-4 py-3 sm:grid-cols-3 md:px-5">
          <div className="space-y-1.5">
            <p className="text-xs font-medium text-muted-foreground">Wastage (kg)</p>
            <Num value={wastage} onChange={setWastage} full />
          </div>
          <p className="text-xs text-muted-foreground sm:col-span-2 sm:self-end">
            {wastageOnly
              ? "Only wastage is produced. Loom WIP consumed equals the wastage kilograms, and that wastage goes to Wastage Godown."
              : "Loom WIP consumed from Loom Godown = roll net + wastage. Wastage goes to Wastage Godown as wastage production. No separate consumption entry is needed."}
          </p>
        </div>
        ) : null}
        <Totals
          stats={[["Total consumption", money(loomWip ? (wastageOnly ? 0 : net) + num(wastage) : net)], ["Production", money(loomWip && wastageOnly ? 0 : net)], ["Wastage", money(loomWip ? num(wastage) : 0)], ["Rolls", String(loomWip && wastageOnly ? 0 : rows.filter((row) => num(row.net) > 0).length)]]}
          saved={savedId}
          onSave={save}
          hideActionsOnMobile
          onClear={() => {
            setSavedId(null);
            setRows([needleRow()]);
            setWastage("");
            setWastageOnly(false);
          }}
          onDelete={
            savedId
              ? async () => {
                  try {
                    if (company && /^\d+$/.test(savedId)) await deleteNeedle({ company, userName, entryDate: date, id: Number(savedId) });
                    setRecent((list) => list.filter((row) => row.id !== savedId));
                    setSavedId(null);
                    setRows([needleRow()]);
                    toast.success("Deleted.");
                  } catch (err) {
                    toast.error(err instanceof Error ? err.message : "Delete failed");
                  }
                }
              : undefined
          }
        />
      </section>
      <Recent
        date={date}
        columns={["Date", "Shift", "Rolls", "Net"]}
        rows={recent.map((row) => ({
          id: row.id,
          active: row.id === savedId,
          cells: [row.date, row.shift, String(row.rolls), money(row.net)],
          onOpen: () => {
            setSavedId(row.id);
            setWastageOnly(row.rolls === 0);
            if (row.rolls === 0) setWastage(String(row.net));
            setRows(row.snapshot);
          },
        }))}
      />
      <div className="pb-action plant-portrait-only" aria-hidden />
    </div>
  );
}

type NeedleSaved = { id: string; date: string; shift: string; rolls: number; net: number; snapshot: NeedleRow[] };

export function LaminationPanel({
  date,
  shift,
  company,
  userName,
}: {
  date: string;
  shift: string;
  company: string;
  userName: string;
}) {
  const [category, setCategory] = useState<"All" | "IN" | "OUT">("All");
  const [rows, setRows] = useState<LamRoll[]>(LAM_SEED);
  const loadLamWalk = useCallback(() => {
    const pick = ["ZZT-L-I26L-00005", "ZZT-L-I26L-00006"];
    setRows((current) => {
      const found = current.filter((row) => pick.includes(row.rollNo));
      if (found.length < 2) {
        return [
          seedLam("IN", pick[0], "1000", "255", "5", "250", "PP UL Fabric With UV", "ZZ Test Buyer", "ZZ-BO-1", "WIP00023", "WIP00025", "Natural"),
          seedLam("IN", pick[1], "1000", "255", "5", "250", "PP UL Fabric With UV", "ZZ Test Buyer", "ZZ-BO-1", "WIP00023", "WIP00025", "Natural"),
        ].map((row, index) => ({ ...row, key: `walk-lam-${index}`, checked: true, lamNet: index === 0 ? "313" : "312", lamGross: index === 0 ? "317" : "316", lamTare: "4" }));
      }
      return current.map((row) => {
        const index = pick.indexOf(row.rollNo);
        if (index < 0) return { ...row, checked: false };
        const gross = index === 0 ? "317" : "316";
        const net = index === 0 ? "313" : "312";
        return { ...row, checked: true, lamNet: net, lamGross: gross, lamTare: "4" };
      });
    });
  }, []);
  const [usage, setUsage] = useState<LamUsage>(EMPTY_LAM_USAGE);
  const [wastageOnly, setWastageOnly] = useState(false);
  const loadLamWalkAll = useCallback(() => {
    loadLamWalk();
    setWastageOnly(false);
    setUsage({ ...EMPTY_LAM_USAGE, materials: [{ itemCode: "RAW06298", qty: "100" }, { itemCode: "RAW05270", qty: "50" }], wastage: "25" });
  }, [loadLamWalk]);
  useWalkApply([17, 117], loadLamWalkAll);
  const [savedId, setSavedId] = useState<string | null>(null);
  const [recent, setRecent] = useState<{ id: string; date: string; shift: string; rolls: number; source: number; laminated: number; snapshot: LamRoll[] }[]>([]);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    if (!company) return;
    getLaminationRolls(company, date, userName)
      .then((list) => {
        if (list.length === 0) return;
        setRows(list.map((row) => {
          const seeded = seedLam(row.category === "OUT" ? "OUT" : "IN", row.rollNo, String(row.metre), String(row.gross), String(row.tare), String(row.net), row.quality, row.party, row.order, row.ulCode, row.lamCode, "");
          return { ...seeded, gsm: row.gsm, outsideRoll: row.outsideRoll, originalNet: String(row.originalNet), lamGsm: row.gsm };
        }));
      })
      .catch(() => undefined);
    getLaminationRecent(company, date, userName)
      .then((list) => setRecent(list.map((row) => ({ id: String(row.id), date, shift: row.shift, rolls: 1, source: row.source, laminated: row.laminated, snapshot: [] }))))
      .catch(() => undefined);
  }, [company, date, userName, reload]);

  const visible = rows.filter((row) => category === "All" || row.category === category);
  const chosen = rows.filter((row) => row.checked);
  const sourceNet = chosen.reduce((sum, row) => sum + num(row.net), 0);
  const lamNet = chosen.reduce((sum, row) => sum + num(row.lamNet), 0);
  const blocked = chosen.some((row) => !row.lamCode || num(row.lamNet) <= 0);
  const coating = wastageOnly ? 0 : chosen.reduce((sum, row) => sum + Math.max(0, num(row.lamGross) - num(row.lamTare) - num(row.net)), 0);
  const usageTotals = lamUsageTotals(usage, coating);

  function patch(key: string, next: Partial<LamRoll>) {
    setRows((current) =>
      current.map((row) => {
        if (row.key !== key) return row;
        const merged = { ...row, ...next };
        if ("lamGross" in next || "lamTare" in next) {
          const net = Math.max(0, num(merged.lamGross) - num(merged.lamTare));
          merged.lamNet = net ? net.toFixed(2) : "";
        }
        return merged;
      }),
    );
  }

  async function save() {
    if (wastageOnly) {
      if (usageTotals.waste <= 0) {
        toast.error("Enter the wastage produced.");
        return;
      }
    } else if (chosen.length === 0) {
      toast.error("Tick the rolls to laminate.");
      return;
    } else if (blocked) {
      toast.error("Each ticked roll needs a laminated item and a laminated net weight.");
      return;
    }
    if (!usageTotals.balanced) {
      toast.error(wastageOnly
        ? `Material entered is ${money(usageTotals.used)} kg. It must equal wastage ${money(usageTotals.waste)} kg.`
        : `Material entered is ${money(usageTotals.used)} kg. It must equal the coating ${money(coating)} kg plus wastage ${money(usageTotals.waste)} kg, which is ${money(usageTotals.required)} kg.`);
      return;
    }
    if (!company) {
      const id = savedId ?? `LAM-${recent.length + 1}`;
      setRecent((list) => [{ id, date, shift, rolls: wastageOnly ? 0 : chosen.length, source: wastageOnly ? 0 : sourceNet, laminated: wastageOnly ? 0 : lamNet, snapshot: rows }, ...list.filter((row) => row.id !== id)]);
      setSavedId(id);
      toast.success("Lamination rolls kept on this screen.");
      return;
    }
    try {
      const saved = await saveLamination({
        company,
        userName,
        entryDate: date,
        shift,
        rolls: (wastageOnly ? [] : chosen).map((row) => ({
          sourceRoll: row.rollNo,
          sourceMetre: num(row.metre),
          sourceGross: num(row.gross),
          sourceTare: num(row.tare),
          sourceNet: num(row.net),
          lamRoll: `${row.rollNo}L`,
          lamSize: num(row.lamSize),
          lamGsm: num(row.lamGsm),
          colour: row.colour,
          quality: row.lamQuality || row.quality,
          category: row.category,
          lamMetre: num(row.lamMetre),
          lamGross: num(row.lamGross),
          lamTare: num(row.lamTare),
          lamNet: num(row.lamNet),
          actualGpm: num(row.actualGpm),
          actualGsm: num(row.actualGsm),
          remarks: row.remarks,
          sector: row.sector,
          internalRoll: row.internalRoll,
          party: row.party,
          order: row.order,
          ulCode: row.ulCode,
          lamCode: row.lamCode,
        })),
        ...lamUsageBody(usage),
      });
      setSavedId(null);
      toast.success(`Lamination saved. ${money(saved.material)} kg material consumed, ${money(saved.wastage)} kg to Wastage Godown.`);
      setUsage(EMPTY_LAM_USAGE);
      setWastageOnly(false);
      setRows((current) => current.filter((row) => !row.checked));
      setReload((n) => n + 1);
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Save failed");
    }
  }

  return (
    <div className="space-y-5">
      <section className="shadow-soft overflow-hidden rounded-2xl">
        <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border/70 px-4 py-4 md:px-5">
          <div>
            <p className="text-[11px] font-semibold uppercase tracking-[0.16em] text-primary">Lamination rolls</p>
            <h2 className="text-lg font-semibold tracking-tight">Unlaminated to laminated</h2>
          </div>
          {!wastageOnly && (
          <div className="inline-flex rounded-full bg-muted p-1">
            {(["All", "IN", "OUT"] as const).map((item) => (
              <button
                key={item}
                type="button"
                onClick={() => setCategory(item)}
                className={cn(
                  "rounded-full px-3 py-1 text-xs font-medium transition-colors",
                  category === item ? "nav-3d-active" : "text-muted-foreground hover:text-foreground",
                )}
              >
                {item === "All" ? "All" : item}
              </button>
            ))}
          </div>
          )}
        </div>
        <div className="border-b border-border/70 px-4 py-3 md:px-5">
          <WastageOnlyToggle checked={wastageOnly} onChange={setWastageOnly} />
        </div>
        {!wastageOnly && (
        <>
        <GridFrame>
          <table className="w-max min-w-full border-separate border-spacing-0 text-sm">
            <thead>
              <tr>
                <th className={groupTh()} colSpan={6}>Unlaminated roll</th>
                <th className={groupTh()} colSpan={16}>Laminated roll</th>
                <th className={groupTh()} colSpan={5}>Order and item</th>
              </tr>
              <tr>
                <th className={th("left")}>#</th>
                {["Roll no", "Metre", "Gross wt", "Tare wt", "Net wt", "Lam roll no", "Lam size", "Lam GSM", "Colour", "Lam quality", "Outside roll no", "Category", "Lam metre", "Lam gross wt", "Lam tare wt", "Lam net wt", "Actual GPM", "Actual GSM", "Remarks", "Sector", "Internal roll no", "Party name", "Buyer order no", "FG UL code", "FG LAM code", "Ori. net wt"].map((label) => (
                  <th key={label} className={th(/wt|metre|GSM|GPM|size/i.test(label) ? "right" : "left")}>{label}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {visible.map((row) => (
                <tr key={row.key} className={cn("border-b border-border/60 last:border-b-0", row.checked && "bg-primary/5")}>
                  <td className="px-3 py-2">
                    <input type="checkbox" className="h-4 w-4 accent-[var(--primary)]" checked={row.checked} onChange={(e) => patch(row.key, { checked: e.target.checked })} />
                  </td>
                  <td className="bg-muted/40 px-2 py-2 font-medium">{row.rollNo}</td>
                  <td className="bg-muted/40 px-2 py-2 text-right tabular-nums">{row.metre}</td>
                  <td className="bg-muted/40 px-2 py-2 text-right tabular-nums">{row.gross}</td>
                  <td className="bg-muted/40 px-2 py-2 text-right tabular-nums">{row.tare}</td>
                  <td className="bg-muted/40 px-2 py-2 text-right tabular-nums">{row.net}</td>
                  <td className="px-2 py-2"><Input className="h-8 min-w-[9rem] font-mono text-xs" value={`${row.rollNo}L`} readOnly /></td>
                  <td className="px-2 py-2"><Input className="h-8 w-20" value={row.lamSize} onChange={(e) => patch(row.key, { lamSize: e.target.value })} /></td>
                  <td className="px-2 py-2"><Num value={row.lamGsm} onChange={(lamGsm) => patch(row.key, { lamGsm })} /></td>
                  <td className="min-w-[8rem] px-2 py-2"><Pick value={row.colour} options={COLOURS} placeholder="Colour" onChange={(colour) => patch(row.key, { colour })} /></td>
                  <td className="px-2 py-2"><Input className="h-8 min-w-[9rem]" value={row.lamQuality} onChange={(e) => patch(row.key, { lamQuality: e.target.value })} /></td>
                  <td className="px-2 py-2"><Input className="h-8 min-w-[8rem]" value={row.outsideRoll} onChange={(e) => patch(row.key, { outsideRoll: e.target.value })} /></td>
                  <td className="bg-muted/40 px-2 py-2">{row.category}</td>
                  <td className="px-2 py-2"><Num value={row.lamMetre} onChange={(lamMetre) => patch(row.key, { lamMetre })} /></td>
                  <td className="px-2 py-2"><Num value={row.lamGross} onChange={(lamGross) => patch(row.key, { lamGross })} /></td>
                  <td className="px-2 py-2"><Num value={row.lamTare} onChange={(lamTare) => patch(row.key, { lamTare })} /></td>
                  <td className="px-2 py-2"><ReadNum value={row.lamNet} /></td>
                  <td className="px-2 py-2"><Num value={row.actualGpm} onChange={(actualGpm) => patch(row.key, { actualGpm })} /></td>
                  <td className="px-2 py-2"><Num value={row.actualGsm} onChange={(actualGsm) => patch(row.key, { actualGsm })} /></td>
                  <td className="px-2 py-2"><Input className="h-8 min-w-[8rem]" value={row.remarks} onChange={(e) => patch(row.key, { remarks: e.target.value })} /></td>
                  <td className="px-2 py-2"><Input className="h-8 w-24" value={row.sector} onChange={(e) => patch(row.key, { sector: e.target.value })} /></td>
                  <td className="px-2 py-2"><Input className="h-8 min-w-[8rem]" value={row.internalRoll} onChange={(e) => patch(row.key, { internalRoll: e.target.value })} /></td>
                  <td className="bg-muted/40 px-2 py-2">{row.party}</td>
                  <td className="bg-muted/40 px-2 py-2">{row.order}</td>
                  <td className="bg-muted/40 px-2 py-2 text-muted-foreground">{row.ulCode || "—"}</td>
                  <td className="px-2 py-2">
                    <div className="flex items-center gap-2">
                      <span className="font-mono text-xs">{row.lamCode || "—"}</span>
                      {!row.lamCode && <span className="shrink-0 rounded-full bg-warning/15 px-2 py-0.5 text-[10px] font-semibold text-warning-foreground">No item</span>}
                    </div>
                  </td>
                  <td className="bg-muted/40 px-2 py-2 text-right tabular-nums">{row.originalNet}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </GridFrame>
        {visible.length === 0 && <p className="px-5 py-10 text-center text-sm text-muted-foreground">No rolls in this category.</p>}
        </>
        )}
        <LaminationUsage
          company={company}
          userName={userName}
          coating={coating}
          fabric={wastageOnly ? 0 : sourceNet}
          produced={wastageOnly ? 0 : lamNet}
          rolls={wastageOnly ? 0 : chosen.length}
          hideTotals
          wastageOnly={wastageOnly}
          value={usage}
          onChange={setUsage}
        />
        <Totals
          stats={lamTotalsStats(wastageOnly ? 0 : sourceNet, wastageOnly ? 0 : lamNet, wastageOnly ? 0 : chosen.length, usageTotals.used, usageTotals.waste)}
          saved={savedId}
          saveDisabled={!wastageOnly && blocked && chosen.length > 0}
          onSave={save}
          onClear={() => {
            setSavedId(null);
            setUsage(EMPTY_LAM_USAGE);
            setWastageOnly(false);
            setRows(LAM_SEED.map((row) => ({ ...row, checked: false, lamGross: "", lamNet: "", actualGsm: "", remarks: "" })));
          }}
        />
      </section>
      <Recent
        date={date}
        columns={["Date", "Shift", "Rolls", "Source", "Laminated"]}
        rows={recent.map((row) => ({
          id: row.id,
          active: row.id === savedId,
          cells: [row.date, row.shift, String(row.rolls), money(row.source), money(row.laminated)],
          onOpen: () => {
            setSavedId(row.id);
            setRows(row.snapshot);
          },
        }))}
      />
    </div>
  );
}

function Totals({
  stats,
  saved,
  saveDisabled,
  onSave,
  onClear,
  onDelete,
  hideActionsOnMobile,
}: {
  stats: [string, string][];
  saved: string | null;
  saveDisabled?: boolean;
  onSave: () => void;
  onClear: () => void;
  onDelete?: () => void;
  hideActionsOnMobile?: boolean;
}) {
  return (
    <div className="flex flex-col gap-4 border-t border-border/70 bg-muted/20 px-4 py-4 md:flex-row md:items-center md:justify-between md:px-5">
      <div className={cn("grid flex-1 gap-3", stats.length === 4 ? "grid-cols-2 md:grid-cols-4" : "grid-cols-3")}>
        {stats.map(([label, value]) => (
          <div key={label}>
            <p className="text-[11px] uppercase tracking-[0.14em] text-muted-foreground">{label}</p>
            <p className="text-lg font-semibold tracking-tight tabular-nums md:text-xl">{value}</p>
          </div>
        ))}
      </div>
      <div className={cn("flex flex-wrap items-center gap-2", hideActionsOnMobile && "hidden md:flex landscape:flex")}>
        {saved && <span className="text-xs text-muted-foreground">{saved}</span>}
        {onDelete && (
          <button type="button" className="px-2 text-sm text-destructive hover:underline" onClick={onDelete}>
            Delete
          </button>
        )}
        <Button type="button" variant="outline" onClick={onClear}>Clear</Button>
        <Button type="button" onClick={onSave} disabled={saveDisabled}>{saved ? "Update" : "Save"}</Button>
      </div>
      {hideActionsOnMobile ? (
        <div className="plant-portrait-only flex flex-wrap items-center gap-3">
          <Button type="button" variant="outline" size="sm" onClick={onClear}>
            Clear
          </Button>
          {onDelete ? (
            <button type="button" className="text-sm text-destructive hover:underline" onClick={onDelete}>
              Delete entry
            </button>
          ) : null}
        </div>
      ) : null}
    </div>
  );
}

const RECENT_RIGHT = new Set(["Rolls", "Net", "Bobbins", "Source", "Laminated"]);

function recentColWidth(column: string) {
  if (column === "Date") return "7.5rem";
  if (column === "Shift") return "4.75rem";
  if (column === "Loom") return "4.5rem";
  if (column === "Rolls") return "4.25rem";
  if (column === "Net" || column === "Bobbins") return "5.5rem";
  if (RECENT_RIGHT.has(column)) return "5.5rem";
  return "minmax(5.5rem,1fr)";
}

function recentTemplate(columns: string[]) {
  return columns.map(recentColWidth).join(" ");
}

function Recent({
  date,
  columns,
  rows,
}: {
  date: string;
  columns: string[];
  rows: { id: string; active: boolean; cells: string[]; onOpen: () => void }[];
}) {
  const template = recentTemplate(columns);
  /** Collapsed on mobile until the user opens it; open on desktop/tablet width. */
  const [open, setOpen] = useState(false);

  useEffect(() => {
    const mq = window.matchMedia("(min-width: 768px)");
    const sync = () => setOpen(mq.matches);
    sync();
    mq.addEventListener("change", sync);
    return () => mq.removeEventListener("change", sync);
  }, []);

  const metricCols = columns.filter((c) => RECENT_RIGHT.has(c));
  const identityCols = columns.filter((c) => !RECENT_RIGHT.has(c));

  return (
    <section className="shadow-soft overflow-hidden rounded-2xl border border-border/60">
      <button
        type="button"
        className="flex w-full items-center justify-between gap-3 px-4 py-3.5 text-left md:px-5"
        aria-expanded={open}
        onClick={() => setOpen((value) => !value)}
      >
        <div className="min-w-0">
          <h2 className="text-sm font-semibold tracking-tight">Recent entries</h2>
          <p className="text-xs text-muted-foreground">ERP history for {date} on this screen.</p>
        </div>
        <div className="flex shrink-0 items-center gap-2">
          <span className="rounded-full bg-muted px-2.5 py-1 text-[11px] font-medium tabular-nums text-muted-foreground">
            {rows.length === 1 ? "1 entry" : `${rows.length} entries`}
          </span>
          <ChevronDown className={cn("h-4 w-4 text-muted-foreground transition", open && "rotate-180")} />
        </div>
      </button>
      {open ? (
        rows.length === 0 ? (
          <p className="border-t border-border/70 px-5 py-10 text-center text-sm text-muted-foreground">No entries for this day.</p>
        ) : (
          <>
            <div className="plant-portrait-cards space-y-2 border-t border-border/70 p-3">
              {rows.map((row) => {
                const cellOf = (column: string) => row.cells[columns.indexOf(column)] ?? "";
                return (
                  <button
                    key={row.id}
                    type="button"
                    onClick={row.onOpen}
                    className={cn(
                      "w-full rounded-xl border border-border bg-card px-3 py-3 text-left transition active:bg-secondary/40",
                      row.active && "border-primary/40 bg-primary/10",
                    )}
                  >
                    <div className="flex items-center gap-2">
                      <span className="text-sm font-medium">{cellOf("Date") || identityCols.map((c) => cellOf(c)).find(Boolean) || "—"}</span>
                      {columns.includes("Shift") ? (
                        <span className="rounded-md bg-primary/10 px-2 py-0.5 text-xs font-semibold text-primary">
                          Shift {cellOf("Shift")}
                        </span>
                      ) : null}
                      {columns.includes("Loom") ? (
                        <span className="ml-auto text-xs text-muted-foreground">
                          Loom <span className="font-medium text-foreground tabular-nums">{cellOf("Loom")}</span>
                        </span>
                      ) : null}
                    </div>
                    {metricCols.length > 0 ? (
                      <div
                        className="mt-2.5 grid gap-2 border-t border-border/50 pt-2.5"
                        style={{ gridTemplateColumns: `repeat(${metricCols.length}, minmax(0, 1fr))` }}
                      >
                        {metricCols.map((column) => (
                          <div key={column} className="min-w-0 text-center">
                            <p className="text-[10px] font-semibold uppercase tracking-wide text-muted-foreground">{column}</p>
                            <p className="text-sm font-semibold tabular-nums">{cellOf(column)}</p>
                          </div>
                        ))}
                      </div>
                    ) : null}
                  </button>
                );
              })}
            </div>
            <div className="plant-wide-layout max-h-80 overflow-auto border-t border-border/70">
              <div className="min-w-[34rem]">
                <div
                  className="sticky top-0 z-10 grid border-b border-border/70 bg-muted/95 px-2 backdrop-blur-sm"
                  style={{ gridTemplateColumns: template }}
                >
                  {columns.map((column) => (
                    <div
                      key={column}
                      className={cn(
                        "px-2 py-2.5 text-[11px] font-semibold uppercase tracking-[0.14em] text-muted-foreground",
                        RECENT_RIGHT.has(column) ? "text-right" : "text-left",
                        column === "Shift" && "text-center",
                      )}
                    >
                      {column}
                    </div>
                  ))}
                </div>
                {rows.map((row) => (
                  <button
                    key={row.id}
                    type="button"
                    onClick={row.onOpen}
                    className={cn(
                      "grid w-full border-b border-border/40 px-2 text-left text-sm transition last:border-b-0 hover:bg-muted/40",
                      row.active && "bg-primary/10",
                    )}
                    style={{ gridTemplateColumns: template }}
                  >
                    {row.cells.map((cell, index) => {
                      const column = columns[index] ?? "";
                      const right = RECENT_RIGHT.has(column);
                      return (
                        <span
                          key={`${row.id}-${index}`}
                          className={cn(
                            "flex min-w-0 items-center px-2 py-3",
                            right ? "justify-end font-medium tabular-nums" : "justify-start",
                            column === "Shift" && "justify-center",
                          )}
                        >
                          {column === "Shift" ? (
                            <span className="rounded-md bg-primary/10 px-2 py-0.5 text-xs font-semibold text-primary">{cell}</span>
                          ) : (
                            <span className={cn("min-w-0", right ? "" : "truncate", column === "Date" && "font-medium")}>{cell}</span>
                          )}
                        </span>
                      );
                    })}
                  </button>
                ))}
              </div>
            </div>
          </>
        )
      ) : null}
    </section>
  );
}

function GridFrame({ children }: { children: ReactNode }) {
  return <div className="max-h-[32rem] overflow-auto">{children}</div>;
}

function groupTh() {
  return "sticky top-0 z-30 h-8 border-b border-border/50 bg-muted px-2 py-0 text-left text-[10px] font-semibold uppercase leading-8 tracking-[0.16em] text-muted-foreground";
}

function RollNoText({ rollNo, preview }: { rollNo: string; preview?: string }) {
  if (rollNo) return <p className="mt-1 break-all font-mono text-sm font-semibold">{rollNo}</p>;
  if (preview) {
    return (
      <p className="mt-1 flex flex-wrap items-center gap-x-2 gap-y-0.5">
        <span className="break-all font-mono text-sm text-muted-foreground">{preview}</span>
        <span className="rounded bg-muted px-1.5 py-0.5 text-[10px] font-semibold uppercase tracking-wide text-muted-foreground">Next no.</span>
      </p>
    );
  }
  return <p className="mt-1 text-xs text-muted-foreground">Roll no assigned on save</p>;
}

function MobileField({ label, children, className }: { label: string; children: ReactNode; className?: string }) {
  return (
    <label className={cn("block space-y-1", className)}>
      <span className="text-[11px] font-medium text-muted-foreground">{label}</span>
      {children}
    </label>
  );
}

function Pick({ value, onChange, options, placeholder }: { value: string; onChange: (value: string) => void; options: string[]; placeholder: string }) {
  return (
    <SearchableSelect
      value={value}
      onChange={onChange}
      placeholder={placeholder}
      options={options.filter(Boolean).map((option) => ({ value: option, label: option }))}
    />
  );
}

function LabeledPick({
  value,
  onChange,
  options,
  placeholder,
}: {
  value: string;
  onChange: (value: string) => void;
  options: { value: string; label: string }[];
  placeholder: string;
}) {
  return (
    <SearchableSelect
      value={value}
      onChange={onChange}
      placeholder={placeholder}
      options={options.filter((option) => option.value)}
    />
  );
}

function Num({ value, onChange, warn, full }: { value: string; onChange: (value: string) => void; warn?: boolean; full?: boolean }) {
  return (
    <Input
      inputMode="decimal"
      className={cn(
        "text-right tabular-nums",
        full ? "h-10 w-full" : "h-8 w-[5.5rem]",
        warn && "border-warning text-warning-foreground",
      )}
      value={value}
      onChange={(e) => onChange(e.target.value)}
    />
  );
}

function ReadNum({ value, warn, full }: { value: string; warn?: boolean; full?: boolean }) {
  return (
    <div
      className={cn(
        "flex items-center justify-end rounded-md border border-input bg-muted/50 px-3 text-sm font-medium tabular-nums",
        full ? "h-10 w-full" : "h-8 w-[5.5rem]",
        warn && "border-warning text-warning-foreground",
      )}
    >
      {value.trim() ? money(num(value)) : "—"}
    </div>
  );
}

function ReadText({ value, wide, narrow }: { value: string; wide?: boolean; narrow?: boolean }) {
  return (
    <div
      className={cn(
        "flex h-8 items-center rounded-md border border-input bg-muted/50 px-3 text-sm",
        wide ? "min-w-[10rem]" : narrow ? "w-24" : "min-w-[7rem]",
      )}
      title={value || undefined}
    >
      <span className="truncate">{value || "—"}</span>
    </div>
  );
}

function th(align: "left" | "right", sticky = true) {
  return cn(
    "whitespace-nowrap border-b border-border/70 bg-card px-2 py-2 text-[11px] font-medium uppercase tracking-[0.12em] text-muted-foreground",
    sticky && "sticky top-8 z-20",
    align === "right" ? "text-right" : "text-left",
  );
}
