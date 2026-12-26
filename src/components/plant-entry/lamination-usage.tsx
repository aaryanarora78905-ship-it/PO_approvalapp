import { useEffect, useState } from "react";
import { Plus, Trash2 } from "lucide-react";
import { SearchableSelect } from "@/components/SearchableSelect";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { cn } from "@/lib/utils";
import { getLaminationMaterials } from "@/lib/plant-production-api";

export type LamUsage = {
  materials: { itemCode: string; qty: string }[];
  wastage: string;
  fabricTrim: string;
  fabricWaste: string;
  lumpsWastage: string;
};

export const EMPTY_LAM_USAGE: LamUsage = {
  materials: [{ itemCode: "", qty: "" }],
  wastage: "",
  fabricTrim: "",
  fabricWaste: "",
  lumpsWastage: "",
};

const WASTES = [
  ["wastage", "Wastage"],
  ["fabricTrim", "Fabric trim"],
  ["fabricWaste", "Fabric waste"],
  ["lumpsWastage", "Lumps wastage"],
] as const;

function n(value: string) {
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : 0;
}

function kg(value: number) {
  return value.toLocaleString("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 3 });
}

export function lamUsageTotals(usage: LamUsage, coating: number) {
  const waste = WASTES.reduce((sum, [key]) => sum + n(usage[key]), 0);
  const used = usage.materials.reduce((sum, row) => sum + (row.itemCode ? n(row.qty) : 0), 0);
  const required = coating + waste;
  return { waste, used, required, balanced: used > 0 && Math.abs(used - required) < 0.005 };
}

/** Same four figures as the loom screens: fabric plus material in, laminated net plus wastage out. */
export function lamTotalsStats(fabric: number, produced: number, rolls: number, material: number, waste: number): [string, string][] {
  return [
    ["Total consumption", kg(fabric + material)],
    ["Production", kg(produced)],
    ["Wastage", kg(waste)],
    ["Rolls", String(rolls)],
  ];
}

export function lamUsageBody(usage: LamUsage) {
  return {
    materials: usage.materials.filter((row) => row.itemCode && n(row.qty) > 0).map((row) => ({ itemCode: row.itemCode, qty: n(row.qty) })),
    wastage: n(usage.wastage),
    fabricTrim: n(usage.fabricTrim),
    fabricWaste: n(usage.fabricWaste),
    lumpsWastage: n(usage.lumpsWastage),
  };
}

export function LaminationUsage({
  company,
  userName,
  coating,
  fabric,
  produced,
  rolls,
  hideTotals,
  wastageOnly,
  value,
  onChange,
}: {
  company: string;
  userName?: string;
  coating: number;
  fabric: number;
  produced: number;
  rolls: number;
  hideTotals?: boolean;
  wastageOnly?: boolean;
  value: LamUsage;
  onChange: (next: LamUsage) => void;
}) {
  const [godown, setGodown] = useState("Raw Material Godown");
  const [stock, setStock] = useState<{ itemCode: string; item: string; stock: number }[]>([]);

  useEffect(() => {
    if (!company) return;
    getLaminationMaterials(company, userName)
      .then((data) => {
        setGodown(data.godown);
        setStock(data.items);
      })
      .catch(() => setStock([]));
  }, [company, userName]);

  const totals = lamUsageTotals(value, wastageOnly ? 0 : coating);
  const options = stock.map((row) => ({ value: row.itemCode, label: row.item, detail: `${kg(row.stock)} kg` }));

  function setMaterial(index: number, next: Partial<LamUsage["materials"][number]>) {
    onChange({ ...value, materials: value.materials.map((row, i) => (i === index ? { ...row, ...next } : row)) });
  }

  return (
    <div className="space-y-4 border-t border-border/70 px-4 py-4 md:px-5">
      <div className="flex flex-wrap items-end justify-between gap-2">
        <div>
          <p className="text-[11px] font-semibold uppercase tracking-[0.16em] text-primary">Consumption and wastage</p>
          <p className="text-sm text-muted-foreground">
            {wastageOnly
              ? `Material comes off ${godown}. Only wastage is produced, so material used must equal wastage.`
              : `Material comes off ${godown}. Material used must equal the coating (laminated net minus fabric net) plus wastage.`}
          </p>
        </div>
        <Button type="button" variant="outline" size="sm" onClick={() => onChange({ ...value, materials: [...value.materials, { itemCode: "", qty: "" }] })}>
          <Plus className="mr-1 h-4 w-4" />
          Add material
        </Button>
      </div>
      <div className="space-y-2">
        <div className="grid grid-cols-[1fr_8rem_auto] items-end gap-2 px-0.5">
          <span className="text-[11px] font-semibold uppercase tracking-[0.14em] text-muted-foreground">Material</span>
          <span className="text-right text-[11px] font-semibold uppercase tracking-[0.14em] text-muted-foreground">kgs</span>
          <span className="w-8" />
        </div>
        {value.materials.map((row, index) => {
          const onHand = stock.find((item) => item.itemCode === row.itemCode)?.stock;
          const short = onHand !== undefined && n(row.qty) > onHand;
          return (
            <div key={index} className="grid grid-cols-[1fr_8rem_auto] items-center gap-2">
              <SearchableSelect value={row.itemCode} options={options} placeholder="Material" onChange={(itemCode) => setMaterial(index, { itemCode })} />
              <Input
                inputMode="decimal"
                placeholder="Kg"
                className={cn("h-10 text-right tabular-nums", short && "border-warning text-warning-foreground")}
                value={row.qty}
                onChange={(e) => setMaterial(index, { qty: e.target.value })}
              />
              <button
                type="button"
                aria-label="Remove material"
                className="p-2 text-muted-foreground hover:text-destructive disabled:opacity-40"
                disabled={value.materials.length === 1}
                onClick={() => onChange({ ...value, materials: value.materials.filter((_, i) => i !== index) })}
              >
                <Trash2 className="h-4 w-4" />
              </button>
            </div>
          );
        })}
      </div>
      <div className="grid gap-3 sm:grid-cols-4">
        {WASTES.map(([key, label]) => (
          <label key={key} className="space-y-1.5">
            <span className="text-xs font-medium text-muted-foreground">{label} (kg)</span>
            <Input inputMode="decimal" className="h-10 text-right tabular-nums" value={value[key]} onChange={(e) => onChange({ ...value, [key]: e.target.value })} />
          </label>
        ))}
      </div>
      {!totals.balanced && (rolls > 0 || wastageOnly) && (
        <p className="text-xs text-warning-foreground">
          {wastageOnly
            ? `Material entered ${kg(totals.used)} kg. It must equal wastage ${kg(totals.waste)} kg.`
            : `Material entered ${kg(totals.used)} kg. It must be ${kg(totals.required)} kg: coating ${kg(coating)} + wastage ${kg(totals.waste)}.`}
        </p>
      )}
      {!hideTotals && (
        <div className="grid grid-cols-2 gap-3 rounded-xl bg-muted/30 p-3 sm:grid-cols-4">
          {lamTotalsStats(wastageOnly ? 0 : fabric, wastageOnly ? 0 : produced, wastageOnly ? 0 : rolls, totals.used, totals.waste).map(([label, text]) => (
            <div key={label}>
              <p className="text-[11px] uppercase tracking-[0.14em] text-muted-foreground">{label}</p>
              <p className="text-lg font-semibold tabular-nums">{text}</p>
            </div>
          ))}
        </div>
      )}
      <p className="text-xs text-muted-foreground">Wastage goes to Wastage Godown as wastage production. No separate Lamination consumption entry is needed.</p>
    </div>
  );
}
