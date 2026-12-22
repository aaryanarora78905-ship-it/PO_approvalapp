import { useEffect, useMemo, useState, type ReactNode } from "react";
import { Check, ChevronsUpDown, Loader2, Plus } from "lucide-react";
import { toast } from "sonner";
import { cn } from "@/lib/utils";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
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
  type CopyLedgerAddLookups,
  type CreateLedgerResult,
} from "@/lib/copy-ledger-api";

const GSTIN_RE = /^[0-9]{2}[A-Z0-9]{13}$/;
const MAX_PICKER_ROWS = 200;

export type AddLedgerCopyTarget = {
  /** Shown in the "Also copy to …" checkbox. */
  label: string;
  companies: string[];
  all: boolean;
};

type FormState = {
  ledgerName: string;
  groupName: string;
  category: string;
  mainCategory: string;
  gstin: string;
  repName: string;
  alsoCopy: boolean;
};

const EMPTY_FORM: FormState = {
  ledgerName: "",
  groupName: "",
  category: "",
  mainCategory: "",
  gstin: "",
  repName: "",
  alsoCopy: false,
};

type Errors = Partial<Record<keyof FormState, string>>;

export function AddLedgerDialog({
  open,
  onOpenChange,
  username,
  copyTarget,
  onCreated,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  username: string;
  copyTarget: AddLedgerCopyTarget | null;
  onCreated: (result: CreateLedgerResult) => void;
}) {
  const [lookups, setLookups] = useState<CopyLedgerAddLookups | null>(null);
  const [lookupError, setLookupError] = useState<string | null>(null);
  const [form, setForm] = useState<FormState>(EMPTY_FORM);
  const [errors, setErrors] = useState<Errors>({});
  const [submitted, setSubmitted] = useState(false);
  const [saving, setSaving] = useState(false);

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
    setForm(EMPTY_FORM);
    setErrors({});
    setSubmitted(false);
  }, [open]);

  const limits = lookups?.maxLengths;
  const groupOptions = useMemo(() => (lookups?.groups ?? []).map((g) => g.groupName), [lookups]);

  const validate = (f: FormState): Errors => {
    const e: Errors = {};
    const req = (key: keyof FormState, label: string, max?: number) => {
      const v = String(f[key]).trim();
      if (!v) e[key] = `${label} is required.`;
      else if (max && v.length > max) e[key] = `${label} can be at most ${max} characters.`;
    };
    req("ledgerName", "Ledger Name", limits?.ledgerName);
    req("groupName", "Group Name", limits?.groupName);
    req("category", "Category", limits?.category);
    req("mainCategory", "Main Category", limits?.mainCategory);
    const g = f.gstin.trim().toUpperCase();
    if (g && g !== "N.A." && !GSTIN_RE.test(g))
      e.gstin = "GSTIN must be 15 characters, e.g. 27ABCDE1234F1Z5.";
    if (limits?.repName && f.repName.trim().length > limits.repName)
      e.repName = `Rep. Name can be at most ${limits.repName} characters.`;
    return e;
  };

  const apply = (next: FormState) => {
    setForm(next);
    if (submitted) setErrors(validate(next));
  };

  const update = <K extends keyof FormState>(key: K, value: FormState[K]) =>
    apply({ ...form, [key]: value });

  const pickGroup = (groupName: string) => {
    const match = lookups?.groups.find((g) => g.groupName === groupName);
    apply({
      ...form,
      groupName,
      category: match?.category || form.category,
      mainCategory: match?.mainCategory || form.mainCategory,
    });
  };

  const submit = async () => {
    setSubmitted(true);
    const e = validate(form);
    setErrors(e);
    if (Object.keys(e).length > 0) return;

    const copy = form.alsoCopy && copyTarget ? copyTarget : null;
    setSaving(true);
    try {
      const res = await createLedger({
        username,
        ledgerName: form.ledgerName.trim(),
        groupName: form.groupName.trim(),
        category: form.category.trim(),
        mainCategory: form.mainCategory.trim(),
        gstin: form.gstin.trim().toUpperCase() || undefined,
        repName: form.repName.trim() || undefined,
        copyToCompanies: copy && !copy.all ? copy.companies : [],
        copyToAll: Boolean(copy?.all),
      });
      toast.success(res.message);
      onCreated(res);
      onOpenChange(false);
    } catch (err) {
      toast.error(err instanceof Error ? err.message : "Could not create ledger.");
    } finally {
      setSaving(false);
    }
  };

  const loadingLookups = open && !lookups && !lookupError;

  return (
    <Dialog open={open} onOpenChange={(o) => !saving && onOpenChange(o)}>
      <DialogContent className="max-h-[min(92dvh,44rem)] gap-0 p-0 sm:max-w-xl">
        <DialogHeader className="border-b border-border px-4 pb-3 pt-4 text-left sm:px-6 sm:pt-5">
          <DialogTitle>Add Ledger</DialogTitle>
          <DialogDescription>
            Creates a new ledger in Master Company (Common Ledger Master).
          </DialogDescription>
        </DialogHeader>

        <form
          className="space-y-4 px-4 py-4 sm:px-6"
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            void submit();
          }}
        >
          {lookupError && (
            <p className="rounded-lg border border-destructive/40 bg-destructive/5 p-2.5 text-xs text-destructive">
              {lookupError}
            </p>
          )}

          <Field label="Ledger Name" required htmlFor="add-ledger-name" error={errors.ledgerName}>
            <Input
              id="add-ledger-name"
              value={form.ledgerName}
              onChange={(e) => update("ledgerName", e.target.value)}
              maxLength={limits?.ledgerName}
              placeholder="e.g. ABC Traders Pvt Ltd"
              autoComplete="off"
              autoFocus
              className="h-11 md:h-10"
              aria-invalid={Boolean(errors.ledgerName)}
            />
          </Field>

          <Field label="Group Name" required error={errors.groupName}>
            <SearchPicker
              value={form.groupName}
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
                value={form.category}
                options={lookups?.categories ?? []}
                onChange={(v) => update("category", v)}
                placeholder="Select category"
                disabled={loadingLookups}
                invalid={Boolean(errors.category)}
              />
            </Field>
            <Field label="Main Category" required error={errors.mainCategory}>
              <SearchPicker
                value={form.mainCategory}
                options={lookups?.mainCategories ?? []}
                onChange={(v) => update("mainCategory", v)}
                placeholder="Select main category"
                disabled={loadingLookups}
                invalid={Boolean(errors.mainCategory)}
              />
            </Field>
          </div>

          <div className="grid gap-4 sm:grid-cols-2">
            <Field
              label="GSTIN"
              htmlFor="add-ledger-gstin"
              hint="Leave blank for N.A."
              error={errors.gstin}
            >
              <Input
                id="add-ledger-gstin"
                value={form.gstin}
                onChange={(e) => update("gstin", e.target.value.toUpperCase().replace(/\s/g, ""))}
                maxLength={limits?.gstin ?? 15}
                placeholder="N.A."
                autoComplete="off"
                autoCapitalize="characters"
                className="h-11 font-mono md:h-10"
                aria-invalid={Boolean(errors.gstin)}
              />
            </Field>
            <Field label="Rep. Name" error={errors.repName}>
              <SearchPicker
                value={form.repName}
                options={lookups?.repNames ?? []}
                onChange={(v) => update("repName", v)}
                placeholder="Optional"
                disabled={loadingLookups}
                allowCustom
                clearable
                invalid={Boolean(errors.repName)}
              />
            </Field>
          </div>

          {copyTarget && (
            <label className="flex cursor-pointer items-start gap-3 rounded-lg border border-border bg-muted/40 p-3 text-sm">
              <Checkbox
                className="mt-0.5 h-5 w-5"
                checked={form.alsoCopy}
                onCheckedChange={(v) => update("alsoCopy", v === true)}
              />
              <span className="min-w-0">
                Also copy to <b className="break-words">{copyTarget.label}</b>
                <span className="mt-0.5 block text-xs text-muted-foreground">
                  Skipped where a ledger with the same name already exists.
                </span>
              </span>
            </label>
          )}

          <DialogFooter className="sticky bottom-0 -mx-4 gap-2 border-t border-border bg-background px-4 pt-3 sm:-mx-6 sm:px-6">
            <Button
              type="button"
              variant="outline"
              className="h-11 md:h-10"
              disabled={saving}
              onClick={() => onOpenChange(false)}
            >
              Cancel
            </Button>
            <Button type="submit" className="h-11 md:h-10" disabled={saving || loadingLookups}>
              {saving ? (
                <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
              ) : (
                <Plus className="mr-1.5 h-4 w-4" />
              )}
              {saving ? "Creating…" : "Create Ledger"}
            </Button>
          </DialogFooter>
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
