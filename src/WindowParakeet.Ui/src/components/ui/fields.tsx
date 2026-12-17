// Based on the input, select and switch from shadcn/ui (https://ui.shadcn.com), MIT License, Copyright (c) 2023 shadcn.
import { Check, ChevronDown, Search, X } from "lucide-react"
import { Select as RadixSelect, Switch as RadixSwitch } from "radix-ui"
import type { ComponentProps, ReactNode } from "react"
import { cn } from "@/lib/utils"

const field =
  "w-full rounded-control border border-line bg-shade text-text placeholder:text-soft/70 transition-colors hover:border-[#3c574d] focus:border-gold focus:outline-none select-text"

export const Input = ({ className, ...props }: ComponentProps<"input">) => (
  <input spellCheck={false} autoComplete="off" className={cn(field, "h-9 px-3", className)} {...props} />
)

export const TextArea = ({ className, ...props }: ComponentProps<"textarea">) => (
  <textarea className={cn(field, "resize-none px-3.5 py-3 leading-relaxed", className)} {...props} />
)

export function SearchBox({ value, onChange, label }: { value: string; onChange: (value: string) => void; label: string }) {
  return (
    <div className="relative flex-1">
      <Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-soft" />
      <Input value={value} onChange={(e) => onChange(e.target.value)} placeholder={label} aria-label={label} className="pr-9 pl-9" />
      {value && (
        <button type="button" aria-label="Clear search" onClick={() => onChange("")} className="absolute top-1/2 right-2 -translate-y-1/2 rounded-md p-1 text-soft hover:text-text">
          <X className="size-4" />
        </button>
      )}
    </div>
  )
}

export interface Option {
  value: string
  label: string
}

export function Select({ value, options, onChange, label, className }: { value: string; options: Option[]; onChange: (value: string) => void; label: string; className?: string }) {
  // Radix does not allow an empty value, but "" is how the app spells "default".
  const [toRadix, fromRadix] = [(v: string) => v || "\0", (v: string) => (v === "\0" ? "" : v)]
  return (
    <RadixSelect.Root value={toRadix(value)} onValueChange={(v) => onChange(fromRadix(v))}>
      <RadixSelect.Trigger aria-label={label} className={cn(field, "flex h-9 items-center justify-between gap-2 px-3 text-left [&>span]:truncate", className)}>
        <RadixSelect.Value />
        <ChevronDown className="size-4 shrink-0 text-soft" />
      </RadixSelect.Trigger>
      <RadixSelect.Portal>
        <RadixSelect.Content position="popper" sideOffset={6} className="animate-appear z-50 max-h-(--radix-select-content-available-height) min-w-(--radix-select-trigger-width) rounded-xl border border-line bg-raised p-1 shadow-[0_12px_32px_rgb(0_0_0/0.45)]">
          <RadixSelect.Viewport>
            {options.map((o) => (
              <RadixSelect.Item key={o.value} value={toRadix(o.value)} className="relative flex items-center rounded-lg py-1.5 pr-9 pl-2.5 text-[14.5px] outline-none data-highlighted:bg-lift">
                <RadixSelect.ItemText>{o.label}</RadixSelect.ItemText>
                <RadixSelect.ItemIndicator className="absolute right-2.5">
                  <Check className="size-4 text-gold" />
                </RadixSelect.ItemIndicator>
              </RadixSelect.Item>
            ))}
          </RadixSelect.Viewport>
        </RadixSelect.Content>
      </RadixSelect.Portal>
    </RadixSelect.Root>
  )
}

const counts: Option[] = [{ value: "", label: "Automatic" }, ...Array.from({ length: 10 }, (_, i) => ({ value: `${i + 1}`, label: `${i + 1}` }))]

export const PeopleSelect = ({ people, onChange, label, className }: { people: number | null; onChange: (people: number | null) => void; label: string; className?: string }) => (
  <Select value={people ? `${people}` : ""} options={counts} onChange={(v) => onChange(v ? Number(v) : null)} label={label} className={cn("w-34", className)} />
)

export function Switch({ checked, onChange, label, disabled }: { checked: boolean; onChange: (on: boolean) => void; label: string; disabled?: boolean }) {
  return (
    <RadixSwitch.Root
      checked={checked} onCheckedChange={onChange} disabled={disabled} aria-label={label}
      className="relative h-6 w-10.5 shrink-0 rounded-full border border-line bg-shade transition-colors duration-200 disabled:opacity-40 data-[state=checked]:border-gold data-[state=checked]:bg-gold"
    >
      <RadixSwitch.Thumb className="block size-4 translate-x-[3px] rounded-full bg-soft transition-[translate,background-color,width] duration-200 ease-[cubic-bezier(.3,1.4,.6,1)] active:w-5 data-[state=checked]:translate-x-[21px] data-[state=checked]:bg-ink" />
    </RadixSwitch.Root>
  )
}

export function Row({ label, hint, children }: { label: ReactNode; hint?: ReactNode; children: ReactNode }) {
  return (
    <div className="flex min-h-9 items-center justify-between gap-6 py-1.5">
      <div>
        <div>{label}</div>
        {hint && <div className="text-[13.5px] text-soft">{hint}</div>}
      </div>
      {children}
    </div>
  )
}
