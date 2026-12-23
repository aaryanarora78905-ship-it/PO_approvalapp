import { useEffect, useId, useMemo, useRef, useState, type ReactNode } from "react";
import { Check, ChevronsUpDown, Loader2, Lock, Plus, Save } from "lucide-react";
import { toast } from "sonner";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Checkbox } from "@/components/ui/checkbox";
import { Switch } from "@/components/ui/switch";
import { Textarea } from "@/components/ui/textarea";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from "@/components/ui/command";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import {
  createLedger,
  getCopyLedgerAddLookups,
  getLedgerDetail,
  updateLedger,
  type CopyLedgerAddLookups,
  type CreateLedgerFlagField,
  type CreateLedgerResult,
  type CreateLedgerTextField,
  type LedgerDetail,
  type UpdateLedgerResult,
} from "@/lib/copy-ledger-api";

const GSTIN_RE = /^[0-9]{2}[A-Z0-9]{13}$/;
const PAN_RE = /^[A-Z]{5}[0-9]{4}[A-Z]$/;
const IFSC_RE = /^[A-Z]{4}0[A-Z0-9]{6}$/;
const EMAIL_RE = /^[^@\s]+@[^@\s]+\.[^@\s]+$/;
const MAX_PICKER_ROWS = 200;

export type AddLedgerCopyTarget = {
  /** Shown in the "Also copy to …" checkbox. */
  label: string;
  companies: string[];
  all: boolean;
};

export type EditLedgerTarget = {
  /** 0 = Master Company (CommonLedgerMaster). */
  companyId: number;
  companyName: string;
  srno: number;
};

type RequiredKey = "ledgerName" | "groupName" | "category" | "mainCategory";
type TextKey =
  | RequiredKey
  | "gstin"
  | "repName"
  | "tdsRate"
  | "percentageOfCalculation"
  | "fromDate"
  | "toDate"
  | CreateLedgerTextField;

type ListKey = {
  [K in keyof CopyLedgerAddLookups]: CopyLedgerAddLookups[K] extends string[] ? K : never;
}[keyof CopyLedgerAddLookups];

type FormState = {
  text: Partial<Record<TextKey, string>>;
  flags: Partial<Record<CreateLedgerFlagField, boolean>>;
  alsoCopy: boolean;
};

type Errors = Partial<Record<TextKey, string>>;

type SectionId = "basic" | "address" | "tax" | "bank" | "tds" | "credit";

type FieldSpec = {
  key: TextKey;
  label: string;
  placeholder?: string;
  list?: ListKey;
  options?: { value: string; label: string }[];
  multiline?: boolean;
  upper?: boolean;
  mono?: boolean;
  full?: boolean;
  type?: "text" | "email" | "tel" | "url" | "date";
  inputMode?: "text" | "numeric" | "decimal" | "tel" | "email" | "url";
  hint?: string;
};

type FlagSpec = { key: CreateLedgerFlagField; label: string };

type SectionSpec = {
  id: SectionId;
  label: string;
  fields: FieldSpec[];
  flags?: FlagSpec[];
  flagsFirst?: boolean;
};

const REQUIRED: { key: RequiredKey; label: string }[] = [
  { key: "ledgerName", label: "Ledger Name" },
  { key: "groupName", label: "Group Name" },
  { key: "category", label: "Category" },
  { key: "mainCategory", label: "Main Category" },
];

const SECTIONS: SectionSpec[] = [
  { id: "basic", label: "Basic", fields: [] },
  {
    id: "address",
    label: "Address & Contact",
    fields: [
      { key: "title", label: "Title / Print Name", list: "titles" },
      { key: "contactName", label: "Contact Person" },
      { key: "houseNo", label: "House / Building No." },
      { key: "landmark1", label: "Landmark 1" },
      { key: "landmark2", label: "Landmark 2" },
      { key: "address", label: "Address", multiline: true, full: true },
      { key: "city", label: "City", list: "cities" },
      { key: "state", label: "State", list: "states" },
      { key: "country", label: "Country", list: "countries" },
      { key: "pinCode", label: "PIN Code", inputMode: "numeric", mono: true },
      { key: "contactNo", label: "Contact No.", type: "tel", inputMode: "tel" },
      { key: "telNo2", label: "Tel No. 2", type: "tel", inputMode: "tel" },
      { key: "faxNo", label: "Fax No.", type: "tel", inputMode: "tel" },
      { key: "website", label: "Website", type: "url", inputMode: "url", placeholder: "www.example.com" },
      {
        key: "email",
        label: "Email",
        type: "email",
        inputMode: "email",
        full: true,
        hint: "Separate several addresses with commas.",
      },
      { key: "emailCc", label: "Email CC", type: "email", inputMode: "email", full: true },
    ],
  },
  {
    id: "tax",
    label: "Tax & Statutory",
    fields: [
      { key: "panNo", label: "PAN No.", upper: true, mono: true, placeholder: "ABCDE1234F", hint: "Auto-filled from GSTIN." },
      { key: "msmeNumber", label: "MSME / Udyam No.", upper: true, mono: true, placeholder: "UDYAM-GJ-00-0000000" },
      { key: "vatClass", label: "MSME Class", list: "msmeClasses" },
      { key: "taxType", label: "Tax Type", list: "taxTypes" },
      { key: "typeOfInvoice", label: "Type of Invoice", list: "invoiceTypes" },
      { key: "iecCode", label: "IEC Code", upper: true, mono: true },
      { key: "tinNo", label: "TIN No.", upper: true, mono: true },
      { key: "cstNo", label: "CST No.", upper: true, mono: true },
      { key: "eccNo", label: "ECC No.", upper: true, mono: true },
      { key: "exciseNo", label: "Excise No.", upper: true, mono: true },
      { key: "serviceTax", label: "Service Tax No.", upper: true, mono: true },
    ],
    flags: [
      { key: "vatIncluded", label: "VAT Included" },
      { key: "assessableValue", label: "Assessable Value" },
      { key: "isGovComp", label: "Government Company" },
    ],
  },
  {
    id: "bank",
    label: "Bank",
    fields: [
      { key: "bankName", label: "Bank Name", list: "bankNames", full: true },
      { key: "bankAccNo", label: "Account No.", mono: true, inputMode: "numeric" },
      { key: "accType", label: "Account Type", list: "accountTypes" },
      { key: "ifscCode", label: "IFSC Code", upper: true, mono: true, placeholder: "SBIN0001234" },
      { key: "micrCode", label: "MICR Code", mono: true, inputMode: "numeric" },
      { key: "branchName", label: "Branch Name" },
      { key: "branchCode", label: "Branch Code" },
      { key: "ibanCode", label: "IBAN Code", upper: true, mono: true },
      { key: "swiftCode", label: "SWIFT Code", upper: true, mono: true },
    ],
  },
  {
    id: "tds",
    label: "TDS / TCS",
    flagsFirst: true,
    flags: [
      { key: "isTds", label: "TDS Applicable" },
      { key: "isTcsApp", label: "TCS Applicable" },
    ],
    fields: [
      { key: "natureOfPayment", label: "Nature of Payment", list: "natureOfPayments", full: true },
      { key: "tdsDeductee", label: "Deductee Type", list: "tdsDeductees" },
      { key: "sectionCode", label: "Section Code", list: "tdsSections", placeholder: "194 C" },
      { key: "tdsRate", label: "TDS Rate (%)", inputMode: "decimal", placeholder: "0" },
      { key: "bsrCode", label: "BSR Code", mono: true },
      { key: "percentageOfCalculation", label: "Percentage of Calculation", inputMode: "decimal", placeholder: "0" },
      { key: "methodOfCalculation", label: "Method of Calculation", list: "methodsOfCalculation" },
    ],
  },
  {
    id: "credit",
    label: "Credit & Accounting",
    fields: [
      { key: "paymentTerms", label: "Payment Terms", list: "paymentTerms", full: true },
      {
        key: "ledgerType",
        label: "Type",
        options: [
          { value: "", label: "—" },
          { value: "DR", label: "Dr" },
          { value: "CR", label: "Cr" },
        ],
      },
      { key: "vendorCode", label: "Vendor Code" },
      { key: "companyCode", label: "Company Code" },
      { key: "blockName", label: "Block Name", list: "blockNames" },
      { key: "fromDate", label: "From Date", type: "date" },
      { key: "toDate", label: "To Date", type: "date" },
      { key: "underSchedule6", label: "Under Schedule VI", list: "schedule6Heads", full: true },
    ],
    flags: [
      { key: "isBillWise", label: "Bill-wise Details" },
      { key: "isHold", label: "On Hold" },
      { key: "isInterCompany", label: "Inter Company" },
      { key: "isMrn", label: "MRN" },
      { key: "isInvoice", label: "Invoice" },
      { key: "isInventory", label: "Inventory Affected" },
      { key: "isCostCenter", label: "Cost Centre" },
      { key: "isCashFlowAllow", label: "Cash Flow Allowed" },
      { key: "isPnlAc", label: "P&L Account" },
      { key: "isAddDepreciation", label: "Add Depreciation" },
      { key: "isAccClose", label: "Account Closed" },
    ],
  },
];

const SECTION_OF: Partial<Record<TextKey, SectionId>> = Object.fromEntries(
  SECTIONS.flatMap((s) => s.fields.map((f) => [f.key, s.id] as const)),
);

const NON_TEXT_KEYS = new Set<TextKey>([
  "tdsRate",
  "percentageOfCalculation",
  "fromDate",
  "toDate",
]);

const UPPER_KEYS = new Set<TextKey>(
  SECTIONS.flatMap((s) => s.fields.filter((f) => f.upper).map((f) => f.key)),
);

function financialYearStart(): string {
  const d = new Date();
  const year = d.getMonth() >= 3 ? d.getFullYear() : d.getFullYear() - 1;
  return `${year}-04-01`;
}

function emptyForm(): FormState {
  return {
    text: { country: "India", fromDate: financialYearStart() },
    flags: { isBillWise: true },
    alsoCopy: false,
  };
}

function parsePercent(v: string | undefined): number | null {
  const s = (v ?? "").trim();
  return s ? Number(s) : null;
}

function todayIso(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

function detailToForm(d: LedgerDetail): FormState {
  const text: FormState["text"] = {
    ledgerName: d.ledgerName,
    groupName: d.groupName,
    category: d.category,
    mainCategory: d.mainCategory,
    gstin: d.gstin ?? "",
    repName: d.repName ?? "",
    tdsRate: d.tdsRate ? String(d.tdsRate) : "",
    percentageOfCalculation: d.percentageOfCalculation ? String(d.percentageOfCalculation) : "",
    fromDate: d.fromDate ? d.fromDate.slice(0, 10) : "",
    toDate: d.toDate ? d.toDate.slice(0, 10) : "",
  };
  const flags: FormState["flags"] = {};
  for (const s of SECTIONS) {
    for (const f of s.fields) {
      if (NON_TEXT_KEYS.has(f.key)) continue;
      const v = d[f.key as CreateLedgerTextField];
      if (typeof v === "string") text[f.key] = v;
    }
    for (const fl of s.flags ?? []) flags[fl.key] = Boolean(d[fl.key]);
  }
  text.aliasCompanyName = d.aliasCompanyName ?? "";
  return { text, flags, alsoCopy: false };
}

export function AddLedgerDialog({
  open,
  onOpenChange,
  username,
  mode = "create",
  editTarget,
  canRename = true,
  copyTarget = null,
  onCreated,
  onUpdated,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  username: string;
  mode?: "create" | "edit";
  /** Ledger to load and save when `mode` is "edit"; its company cannot be changed. */
  editTarget?: EditLedgerTarget | null;
  /** UpLedgerName right; without it the Ledger Name is read-only in edit mode. */
  canRename?: boolean;
  copyTarget?: AddLedgerCopyTarget | null;
  onCreated?: (result: CreateLedgerResult) => void;
  onUpdated?: (result: UpdateLedgerResult) => void;
}) {
  const isEdit = mode === "edit";
  const idPrefix = useId();
  const [lookups, setLookups] = useState<CopyLedgerAddLookups | null>(null);
  const [lookupError, setLookupError] = useState<string | null>(null);
  const [form, setForm] = useState<FormState>(emptyForm);
  const [errors, setErrors] = useState<Errors>({});
  const [submitted, setSubmitted] = useState(false);
  const [saving, setSaving] = useState(false);
  const [section, setSection] = useState<SectionId>("basic");
  const [detailLoading, setDetailLoading] = useState(false);
  const [detailError, setDetailError] = useState<string | null>(null);
  const bodyRef = useRef<HTMLDivElement>(null);
  const tabRefs = useRef<Partial<Record<SectionId, HTMLButtonElement | null>>>({});
  const nameLocked = isEdit && !canRename;
  const editKey = isEdit && editTarget ? `${editTarget.companyId}:${editTarget.srno}` : "";

  useEffect(() => {
    if (!open || lookups || !username) return;
    const ctrl = new AbortController();
    setLookupError(null);
    getCopyLedgerAddLookups(username, ctrl.signal)
      .then(setLookups)
      .catch((e: unknown) => {
        if (!ctrl.signal.aborted)
          setLookupError(e instanceof Error ? e.message : "Could not load ledger groups.");
      });
    return () => ctrl.abort();
  }, [open, lookups, username]);

  useEffect(() => {
    if (!open) return;
    setForm(emptyForm());
    setErrors({});
    setSubmitted(false);
    setSection("basic");
    setDetailError(null);
    if (!isEdit || !editTarget || !username) {
      setDetailLoading(false);
      return;
    }
    const ctrl = new AbortController();
    setDetailLoading(true);
    getLedgerDetail(username, editTarget.companyId, editTarget.srno, ctrl.signal)
      .then((d) => setForm(detailToForm(d)))
      .catch((e: unknown) => {
        if (!ctrl.signal.aborted)
          setDetailError(e instanceof Error ? e.message : "Could not load ledger.");
      })
      .finally(() => {
        if (!ctrl.signal.aborted) setDetailLoading(false);
      });
    return () => ctrl.abort();
    // eslint-disable-next-line react-hooks/exhaustive-deps -- reload only when the dialog opens or the target ledger changes
  }, [open, editKey, username]);

  const goTo = (id: SectionId) => {
    setSection(id);
    bodyRef.current?.scrollTo({ top: 0 });
    tabRefs.current[id]?.scrollIntoView({ block: "nearest", inline: "nearest", behavior: "smooth" });
  };

  const limits = lookups?.maxLengths;
  const groupOptions = useMemo(() => (lookups?.groups ?? []).map((g) => g.groupName), [lookups]);
  const t = (key: TextKey) => form.text[key] ?? "";

  const maxFor = (key: TextKey): number | undefined => {
    if (!limits) return undefined;
    switch (key) {
      case "ledgerName":
        return limits.ledgerName;
      case "groupName":
        return limits.groupName;
      case "category":
        return limits.category;
      case "mainCategory":
        return limits.mainCategory;
      case "gstin":
        return limits.gstin;
      case "repName":
        return limits.repName;
      case "tdsRate":
      case "percentageOfCalculation":
      case "fromDate":
      case "toDate":
        return undefined;
      default:
        return limits.fields[key];
    }
  };

  const validate = (f: FormState): Errors => {
    const e: Errors = {};
    const v = (key: TextKey) => (f.text[key] ?? "").trim();
    for (const r of REQUIRED) if (!v(r.key)) e[r.key] = `${r.label} is required.`;
    for (const [key, value] of Object.entries(f.text) as [TextKey, string][]) {
      const max = maxFor(key);
      if (!e[key] && max && value.trim().length > max)
        e[key] = `Can be at most ${max} characters.`;
    }
    const g = v("gstin").toUpperCase();
    if (g && g !== "N.A." && !GSTIN_RE.test(g))
      e.gstin = "GSTIN must be 15 characters, e.g. 27ABCDE1234F1Z5.";
    const pan = v("panNo").toUpperCase();
    if (pan && pan !== "N.A." && !PAN_RE.test(pan)) e.panNo = "PAN must look like ABCDE1234F.";
    const ifsc = v("ifscCode").toUpperCase();
    if (ifsc && !IFSC_RE.test(ifsc)) e.ifscCode = "IFSC must be 11 characters, e.g. SBIN0001234.";
    for (const key of ["email", "emailCc"] as const) {
      const bad = v(key)
        .split(/[,;]/)
        .map((s) => s.trim())
        .filter(Boolean)
        .some((s) => !EMAIL_RE.test(s));
      if (bad) e[key] = "Enter valid email address(es), separated by commas.";
    }
    for (const key of ["tdsRate", "percentageOfCalculation"] as const) {
      const n = parsePercent(f.text[key]);
      if (n !== null && (!Number.isFinite(n) || n < 0 || n > 100)) e[key] = "Enter a value from 0 to 100.";
    }
    if (v("fromDate") && v("toDate") && v("toDate") < v("fromDate"))
      e.toDate = "To Date cannot be before From Date.";
    return e;
  };

  const apply = (next: FormState) => {
    setForm(next);
    if (submitted) setErrors(validate(next));
  };

  const setText = (key: TextKey, value: string) => {
    const text = { ...form.text, [key]: value };
    if (key === "gstin" && GSTIN_RE.test(value) && !(form.text.panNo ?? "").trim())
      text.panNo = value.slice(2, 12);
    apply({ ...form, text });
  };

  const setFlag = (key: CreateLedgerFlagField, value: boolean) => {
    const text = { ...form.text };
    if (key === "isAccClose") {
      if (value && !(text.toDate ?? "").trim()) text.toDate = todayIso();
      if (!value) text.toDate = "";
    }
    apply({ ...form, text, flags: { ...form.flags, [key]: value } });
  };

  const pickGroup = (groupName: string) => {
    const match = lookups?.groups.find((g) => g.groupName === groupName);
    apply({
      ...form,
      text: {
        ...form.text,
        groupName,
        category: match?.category || form.text.category,
        mainCategory: match?.mainCategory || form.text.mainCategory,
      },
    });
  };

  const sectionHasError = (id: SectionId) =>
    (Object.keys(errors) as TextKey[]).some((k) => (SECTION_OF[k] ?? "basic") === id);

  const filledCount = (s: SectionSpec) =>
    s.fields.filter((f) => t(f.key).trim() && f.key !== "country" && f.key !== "fromDate").length;

  const missingRequired = REQUIRED.filter((r) => !t(r.key).trim());

  const submit = async () => {
    setSubmitted(true);
    const e = validate(form);
    setErrors(e);
    const firstBad = (Object.keys(e) as TextKey[])[0];
    if (firstBad) {
      const target = SECTION_OF[firstBad] ?? "basic";
      if (target !== section) goTo(target);
      return;
    }

    const copy = form.alsoCopy && copyTarget && !isEdit ? copyTarget : null;
    const text = Object.fromEntries(
      SECTIONS.flatMap((s) => s.fields)
        .filter((f) => !NON_TEXT_KEYS.has(f.key))
        .map((f) => {
          const value = t(f.key).trim();
          return [f.key, UPPER_KEYS.has(f.key) ? value.toUpperCase() : value];
        }),
    ) as Partial<Record<CreateLedgerTextField, string>>;

    const payload = {
      ...text,
      ...form.flags,
      username,
      ledgerName: t("ledgerName").trim(),
      groupName: t("groupName").trim(),
      category: t("category").trim(),
      mainCategory: t("mainCategory").trim(),
      gstin: t("gstin").trim().toUpperCase() || undefined,
      repName: t("repName").trim() || undefined,
      aliasCompanyName: t("aliasCompanyName").trim(),
      tdsRate: parsePercent(form.text.tdsRate),
      percentageOfCalculation: parsePercent(form.text.percentageOfCalculation),
      fromDate: t("fromDate") || null,
      toDate: t("toDate") || null,
    };

    setSaving(true);
    try {
      if (isEdit) {
        if (!editTarget) return;
        const res = await updateLedger({
          ...payload,
          srno: editTarget.srno,
          companyId: editTarget.companyId,
        });
        toast.success(res.message);
        onUpdated?.(res);
      } else {
        const res = await createLedger({
          ...payload,
          copyToCompanies: copy && !copy.all ? copy.companies : [],
          copyToAll: Boolean(copy?.all),
        });
        toast.success(res.message);
        onCreated?.(res);
      }
      onOpenChange(false);
    } catch (err) {
      toast.error(
        err instanceof Error
          ? err.message
          : isEdit
            ? "Could not save ledger."
            : "Could not create ledger.",
      );
    } finally {
      setSaving(false);
    }
  };

  const loadingLookups = open && !lookups && !lookupError;
  const formBlocked = isEdit && (detailLoading || Boolean(detailError));
  const active = SECTIONS.find((s) => s.id === section) ?? SECTIONS[0];
  const listId = (list: ListKey) => `${idPrefix}-${list}`;
  const usedLists = Array.from(
    new Set(SECTIONS.flatMap((s) => s.fields.map((f) => f.list).filter((l): l is ListKey => !!l))),
  );

  const renderField = (f: FieldSpec) => {
    const id = `${idPrefix}-${f.key}`;
    const value = t(f.key);
    const invalid = Boolean(errors[f.key]);
    const common = {
      id,
      value,
      maxLength: maxFor(f.key),
      placeholder: f.placeholder,
      autoComplete: "off",
      "aria-invalid": invalid,
    };
    let control: ReactNode;
    if (f.options) {
      control = (
        <select
          id={id}
          value={value}
          onChange={(e) => setText(f.key, e.target.value)}
          aria-invalid={invalid}
          className="flex h-11 w-full rounded-md border border-input bg-background px-3 text-sm ring-offset-background focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring md:h-10"
        >
          {f.options.map((o) => (
            <option key={o.value} value={o.value}>
              {o.label}
            </option>
          ))}
        </select>
      );
    } else if (f.multiline) {
      control = (
        <Textarea
          {...common}
          rows={3}
          onChange={(e) => setText(f.key, e.target.value)}
          className="min-h-[5.5rem] resize-y"
        />
      );
    } else {
      control = (
        <Input
          {...common}
          type={f.type ?? "text"}
          inputMode={f.inputMode}
          list={f.list ? listId(f.list) : undefined}
          autoCapitalize={f.upper ? "characters" : undefined}
          onChange={(e) =>
            setText(f.key, f.upper ? e.target.value.toUpperCase() : e.target.value)
          }
          className={cn("h-11 md:h-10", f.mono && "font-mono", invalid && "border-destructive")}
        />
      );
    }
    return (
      <div key={f.key} className={cn(f.full && "sm:col-span-2")}>
        <Field label={f.label} htmlFor={id} hint={f.hint} error={errors[f.key]}>
          {control}
        </Field>
      </div>
    );
  };

  const renderFlags = (flags: FlagSpec[]) => (
    <div className="grid gap-2 sm:grid-cols-2">
      {flags.map((fl) => {
        const id = `${idPrefix}-${fl.key}`;
        return (
          <label
            key={fl.key}
            htmlFor={id}
            className="flex min-h-11 cursor-pointer items-center justify-between gap-3 rounded-lg border border-border bg-muted/30 px-3 py-2 text-sm"
          >
            <span className="min-w-0">{fl.label}</span>
            <Switch
              id={id}
              checked={Boolean(form.flags[fl.key])}
              onCheckedChange={(v) => setFlag(fl.key, v)}
            />
          </label>
        );
      })}
    </div>
  );

  return (
    <Dialog open={open} onOpenChange={(o) => !saving && onOpenChange(o)}>
      <DialogContent className="flex h-[100dvh] max-h-[100dvh] w-full max-w-none flex-col gap-0 overflow-hidden rounded-none p-0 sm:h-[min(92dvh,48rem)] sm:max-h-[min(92dvh,48rem)] sm:max-w-3xl sm:rounded-lg sm:p-0">
        <DialogHeader className="shrink-0 space-y-1 border-b border-border px-4 pb-3 pr-12 pt-4 text-left sm:px-6 sm:pt-5">
          <DialogTitle>{isEdit ? "Edit Ledger" : "Add Ledger"}</DialogTitle>
          <DialogDescription>
            {isEdit ? (
              <>
                Company:{" "}
                <b className="font-medium text-foreground">{editTarget?.companyName ?? "—"}</b>
                {editTarget ? (
                  <span className="ml-1.5 tabular-nums">· Sr No {editTarget.srno}</span>
                ) : null}
              </>
            ) : (
              "Creates a new ledger in Master Company (Common Ledger Master)."
            )}
          </DialogDescription>
        </DialogHeader>

        <nav
          aria-label="Ledger sections"
          className="shrink-0 border-b border-border bg-background"
        >
          <div className="flex snap-x gap-1 overflow-x-auto px-3 py-2 [scrollbar-width:none] sm:px-5 [&::-webkit-scrollbar]:hidden">
            {SECTIONS.map((s) => {
              const isActive = s.id === section;
              const count = s.id === "basic" ? REQUIRED.length - missingRequired.length : filledCount(s);
              return (
                <button
                  key={s.id}
                  ref={(el) => {
                    tabRefs.current[s.id] = el;
                  }}
                  type="button"
                  onClick={() => goTo(s.id)}
                  aria-current={isActive ? "page" : undefined}
                  className={cn(
                    "relative flex h-10 shrink-0 snap-start items-center gap-1.5 whitespace-nowrap rounded-full border px-3.5 text-sm transition-colors",
                    isActive
                      ? "border-primary bg-primary text-primary-foreground"
                      : "border-border bg-background text-muted-foreground hover:bg-muted",
                  )}
                >
                  {s.label}
                  {s.id === "basic" ? (
                    <span
                      className={cn(
                        "rounded-full px-1.5 text-[11px] tabular-nums",
                        isActive ? "bg-primary-foreground/20" : "bg-muted",
                      )}
                    >
                      {count}/{REQUIRED.length}
                    </span>
                  ) : (
                    count > 0 && (
                      <span
                        className={cn(
                          "rounded-full px-1.5 text-[11px] tabular-nums",
                          isActive ? "bg-primary-foreground/20" : "bg-muted",
                        )}
                      >
                        {count}
                      </span>
                    )
                  )}
                  {sectionHasError(s.id) && (
                    <span
                      aria-label="has errors"
                      className="absolute -right-0.5 -top-0.5 h-2.5 w-2.5 rounded-full bg-destructive ring-2 ring-background"
                    />
                  )}
                </button>
              );
            })}
          </div>
        </nav>

        <form
          id={`${idPrefix}-form`}
          className="flex min-h-0 flex-1 flex-col"
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            void submit();
          }}
        >
          <div ref={bodyRef} className="min-h-0 flex-1 overflow-y-auto overscroll-contain px-4 py-4 sm:px-6">
            {lookupError && (
              <p className="mb-4 rounded-lg border border-destructive/40 bg-destructive/5 p-2.5 text-xs text-destructive">
                {lookupError}
              </p>
            )}

            {isEdit && detailLoading ? (
              <div className="flex h-full min-h-48 flex-col items-center justify-center gap-2 text-sm text-muted-foreground">
                <Loader2 className="h-6 w-6 animate-spin" />
                Loading ledger…
              </div>
            ) : isEdit && detailError ? (
              <p className="rounded-lg border border-destructive/40 bg-destructive/5 p-3 text-sm text-destructive">
                {detailError}
              </p>
            ) : section === "basic" ? (
              <div className="space-y-4">
                <Field
                  label="Ledger Name"
                  required
                  htmlFor={`${idPrefix}-ledgerName`}
                  error={errors.ledgerName}
                  hint={
                    nameLocked
                      ? "Rename requires UpLedgerName right"
                      : isEdit && editTarget?.companyId
                        ? "Renaming also updates this ledger's vouchers and bills in this company."
                        : undefined
                  }
                >
                  <div className="relative">
                    <Input
                      id={`${idPrefix}-ledgerName`}
                      value={t("ledgerName")}
                      onChange={(e) => setText("ledgerName", e.target.value)}
                      maxLength={limits?.ledgerName}
                      placeholder="e.g. ABC Traders Pvt Ltd"
                      autoComplete="off"
                      autoFocus={!isEdit}
                      disabled={nameLocked}
                      className={cn(
                        "h-11 md:h-10",
                        nameLocked && "pr-9",
                        errors.ledgerName && "border-destructive",
                      )}
                      aria-invalid={Boolean(errors.ledgerName)}
                    />
                    {nameLocked && (
                      <Lock
                        aria-hidden
                        className="pointer-events-none absolute right-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
                      />
                    )}
                  </div>
                </Field>

                <Field label="Group Name" required error={errors.groupName}>
                  <SearchPicker
                    value={t("groupName")}
                    options={groupOptions}
                    onChange={pickGroup}
                    placeholder={loadingLookups ? "Loading groups…" : "Search group…"}
                    disabled={loadingLookups}
                    invalid={Boolean(errors.groupName)}
                    renderMeta={(opt) => {
                      const g = lookups?.groups.find((x) => x.groupName === opt);
                      return g && (g.category || g.mainCategory)
                        ? [g.category, g.mainCategory].filter(Boolean).join(" · ")
                        : null;
                    }}
                  />
                </Field>

                <div className="grid gap-4 sm:grid-cols-2">
                  <Field label="Category" required error={errors.category}>
                    <SearchPicker
                      value={t("category")}
                      options={lookups?.categories ?? []}
                      onChange={(v) => setText("category", v)}
                      placeholder="Select category"
                      disabled={loadingLookups}
                      invalid={Boolean(errors.category)}
                    />
                  </Field>
                  <Field label="Main Category" required error={errors.mainCategory}>
                    <SearchPicker
                      value={t("mainCategory")}
                      options={lookups?.mainCategories ?? []}
                      onChange={(v) => setText("mainCategory", v)}
                      placeholder="Select main category"
                      disabled={loadingLookups}
                      invalid={Boolean(errors.mainCategory)}
                    />
                  </Field>
                </div>

                <div className="grid gap-4 border-t border-dashed border-border pt-4 sm:grid-cols-2">
                  <Field
                    label="GSTIN"
                    htmlFor={`${idPrefix}-gstin`}
                    hint="Leave blank for N.A."
                    error={errors.gstin}
                  >
                    <Input
                      id={`${idPrefix}-gstin`}
                      value={t("gstin")}
                      onChange={(e) =>
                        setText("gstin", e.target.value.toUpperCase().replace(/\s/g, ""))
                      }
                      maxLength={limits?.gstin ?? 15}
                      placeholder="N.A."
                      autoComplete="off"
                      autoCapitalize="characters"
                      className={cn("h-11 font-mono md:h-10", errors.gstin && "border-destructive")}
                      aria-invalid={Boolean(errors.gstin)}
                    />
                  </Field>
                  <Field label="Rep. Name" error={errors.repName}>
                    <SearchPicker
                      value={t("repName")}
                      options={lookups?.repNames ?? []}
                      onChange={(v) => setText("repName", v)}
                      placeholder="Optional"
                      disabled={loadingLookups}
                      allowCustom
                      clearable
                      invalid={Boolean(errors.repName)}
                    />
                  </Field>
                  <div className="sm:col-span-2">
                    <Field
                      label="Alias Company Name"
                      htmlFor={`${idPrefix}-aliasCompanyName`}
                      error={errors.aliasCompanyName}
                    >
                      <Input
                        id={`${idPrefix}-aliasCompanyName`}
                        value={t("aliasCompanyName")}
                        onChange={(e) => setText("aliasCompanyName", e.target.value)}
                        maxLength={maxFor("aliasCompanyName")}
                        placeholder="Optional"
                        autoComplete="off"
                        className="h-11 md:h-10"
                      />
                    </Field>
                  </div>
                </div>

                {copyTarget && !isEdit && (
                  <label className="flex cursor-pointer items-start gap-3 rounded-lg border border-border bg-muted/40 p-3 text-sm">
                    <Checkbox
                      className="mt-0.5 h-5 w-5"
                      checked={form.alsoCopy}
                      onCheckedChange={(v) => apply({ ...form, alsoCopy: v === true })}
                    />
                    <span className="min-w-0">
                      Also copy to <b className="break-words">{copyTarget.label}</b>
                      <span className="mt-0.5 block text-xs text-muted-foreground">
                        Skipped where a ledger with the same name already exists.
                      </span>
                    </span>
                  </label>
                )}

                <p className="text-xs text-muted-foreground">
                  Address, tax, bank, TDS and accounting details are optional — use the tabs above.
                </p>
              </div>
            ) : (
              <div className="space-y-5">
                {active.flagsFirst && active.flags && renderFlags(active.flags)}
                <div className="grid gap-4 sm:grid-cols-2">{active.fields.map(renderField)}</div>
                {!active.flagsFirst && active.flags && (
                  <div className="space-y-2">
                    <p className="text-xs font-medium text-muted-foreground">Options</p>
                    {renderFlags(active.flags)}
                  </div>
                )}
              </div>
            )}

            {usedLists.map((list) => (
              <datalist key={list} id={listId(list)}>
                {(lookups?.[list] ?? []).map((v) => (
                  <option key={v} value={v} />
                ))}
              </datalist>
            ))}
          </div>

          <div className="flex shrink-0 flex-col gap-2 border-t border-border bg-background px-4 py-3 pb-[max(0.75rem,env(safe-area-inset-bottom))] sm:flex-row sm:items-center sm:px-6">
            <p
              className={cn(
                "min-w-0 flex-1 truncate text-xs",
                submitted && Object.keys(errors).length > 0 ? "text-destructive" : "text-muted-foreground",
              )}
            >
              {formBlocked
                ? detailLoading
                  ? "Loading ledger…"
                  : "Ledger could not be loaded."
                : missingRequired.length > 0
                  ? `Required: ${missingRequired.map((r) => r.label).join(", ")}`
                  : submitted && Object.keys(errors).length > 0
                    ? "Fix the highlighted fields."
                    : "All required fields filled."}
            </p>
            <div className="grid grid-cols-2 gap-2 sm:flex">
              <Button
                type="button"
                variant="outline"
                className="h-11 md:h-10"
                disabled={saving}
                onClick={() => onOpenChange(false)}
              >
                Cancel
              </Button>
              <Button
                type="submit"
                className="h-11 md:h-10"
                disabled={saving || loadingLookups || formBlocked}
              >
                {saving ? (
                  <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
                ) : isEdit ? (
                  <Save className="mr-1.5 h-4 w-4" />
                ) : (
                  <Plus className="mr-1.5 h-4 w-4" />
                )}
                {isEdit
                  ? saving
                    ? "Saving…"
                    : "Save Changes"
                  : saving
                    ? "Creating…"
                    : "Create Ledger"}
              </Button>
            </div>
          </div>
        </form>
      </DialogContent>
    </Dialog>
  );
}

function Field({
  label,
  required,
  htmlFor,
  hint,
  error,
  children,
}: {
  label: string;
  required?: boolean;
  htmlFor?: string;
  hint?: string;
  error?: string;
  children: ReactNode;
}) {
  return (
    <div className="space-y-1.5">
      <Label htmlFor={htmlFor} className="text-xs">
        {label}
        {required && <span className="ml-0.5 text-destructive">*</span>}
      </Label>
      {children}
      {error ? (
        <p className="text-xs text-destructive">{error}</p>
      ) : (
        hint && <p className="text-[11px] text-muted-foreground">{hint}</p>
      )}
    </div>
  );
}

function SearchPicker({
  value,
  options,
  onChange,
  placeholder,
  disabled,
  invalid,
  allowCustom,
  clearable,
  renderMeta,
}: {
  value: string;
  options: string[];
  onChange: (value: string) => void;
  placeholder: string;
  disabled?: boolean;
  invalid?: boolean;
  allowCustom?: boolean;
  clearable?: boolean;
  renderMeta?: (option: string) => string | null | undefined;
}) {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const typed = query.trim();
  const showCustom =
    allowCustom &&
    typed.length > 0 &&
    !options.some((o) => o.toLowerCase() === typed.toLowerCase());
  const visible = useMemo(() => {
    const q = typed.toLowerCase();
    return (q ? options.filter((o) => o.toLowerCase().includes(q)) : options).slice(
      0,
      MAX_PICKER_ROWS,
    );
  }, [options, typed]);

  const choose = (v: string) => {
    onChange(v);
    setOpen(false);
    setQuery("");
  };

  return (
    <Popover modal open={open} onOpenChange={setOpen}>
      <PopoverTrigger asChild>
        <Button
          type="button"
          variant="outline"
          role="combobox"
          aria-expanded={open}
          aria-invalid={invalid}
          disabled={disabled}
          className={cn(
            "h-11 w-full justify-between px-3 font-normal md:h-10",
            !value && "text-muted-foreground",
            invalid && "border-destructive",
          )}
        >
          <span className="truncate">{value || placeholder}</span>
          <ChevronsUpDown className="ml-2 h-4 w-4 shrink-0 opacity-50" />
        </Button>
      </PopoverTrigger>
      <PopoverContent
        align="start"
        className="w-[var(--radix-popover-trigger-width)] min-w-[16rem] max-w-[calc(100vw-2rem)] p-0"
      >
        <Command shouldFilter={false}>
          <CommandInput placeholder="Search…" value={query} onValueChange={setQuery} />
          <CommandList className="max-h-64">
            <CommandEmpty>{allowCustom ? "Type a name to use it." : "No match."}</CommandEmpty>
            {showCustom && (
              <CommandGroup>
                <CommandItem value={`__custom__${typed}`} onSelect={() => choose(typed)}>
                  <Plus className="mr-2 h-4 w-4" />
                  Use “{typed}”
                </CommandItem>
              </CommandGroup>
            )}
            {clearable && value && (
              <CommandGroup>
                <CommandItem
                  value="__clear__"
                  onSelect={() => choose("")}
                  className="text-muted-foreground"
                >
                  Clear
                </CommandItem>
              </CommandGroup>
            )}
            <CommandGroup>
              {visible.map((opt) => {
                const meta = renderMeta?.(opt);
                return (
                  <CommandItem key={opt} value={opt} onSelect={() => choose(opt)}>
                    <Check
                      className={cn(
                        "mr-2 h-4 w-4 shrink-0",
                        value === opt ? "opacity-100" : "opacity-0",
                      )}
                    />
                    <span className="min-w-0 flex-1">
                      <span className="block truncate">{opt}</span>
                      {meta && (
                        <span className="block truncate text-[11px] text-muted-foreground">
                          {meta}
                        </span>
                      )}
                    </span>
                  </CommandItem>
                );
              })}
            </CommandGroup>
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
  );
}
