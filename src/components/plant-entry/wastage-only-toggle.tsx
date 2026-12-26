import { Switch } from "@/components/ui/switch";

export function WastageOnlyToggle({
  checked,
  onChange,
}: {
  checked: boolean;
  onChange: (next: boolean) => void;
}) {
  return (
    <label className="flex items-center justify-between gap-3 rounded-xl border border-border/70 bg-muted/20 px-3 py-2.5">
      <span className="min-w-0">
        <span className="block text-sm font-medium">Only wastage produced</span>
        <span className="block text-xs text-muted-foreground">
          Record wastage as the produced material. Roll and product fields stay hidden.
        </span>
      </span>
      <Switch checked={checked} onCheckedChange={onChange} />
    </label>
  );
}
