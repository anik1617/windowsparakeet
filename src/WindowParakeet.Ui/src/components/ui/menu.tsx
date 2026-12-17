// Based on the dropdown menu from shadcn/ui (https://ui.shadcn.com), MIT License, Copyright (c) 2023 shadcn.
import { Check, ChevronRight } from "lucide-react"
import { DropdownMenu as Radix } from "radix-ui"
import type { ComponentProps, ReactNode } from "react"
import { cn } from "@/lib/utils"

const surface =
  "z-50 min-w-44 origin-(--radix-dropdown-menu-content-transform-origin) rounded-xl border border-line bg-raised p-1 shadow-[0_12px_32px_rgb(0_0_0/0.45)] animate-appear max-h-(--radix-dropdown-menu-content-available-height) overflow-y-auto"
const item =
  "flex items-center gap-2.5 rounded-lg px-2.5 py-1.5 text-[14.5px] outline-none data-disabled:opacity-40 data-highlighted:bg-lift [&_svg]:size-4 [&_svg]:text-soft"

export function Menu({ trigger, children, align = "end" }: { trigger: ReactNode; children: ReactNode; align?: "start" | "end" }) {
  return (
    <Radix.Root>
      <Radix.Trigger asChild>{trigger}</Radix.Trigger>
      <Radix.Portal>
        <Radix.Content align={align} sideOffset={6} className={surface}>
          {children}
        </Radix.Content>
      </Radix.Portal>
    </Radix.Root>
  )
}

export function MenuItem({ danger, className, ...props }: ComponentProps<typeof Radix.Item> & { danger?: boolean }) {
  return <Radix.Item className={cn(item, danger && "text-coral [&_svg]:text-coral", className)} {...props} />
}

export const MenuSeparator = () => <Radix.Separator className="my-1 h-px bg-line" />

export function SubMenu({ label, disabled, children }: { label: ReactNode; disabled?: boolean; children: ReactNode }) {
  return (
    <Radix.Sub>
      <Radix.SubTrigger disabled={disabled} className={cn(item, "data-[state=open]:bg-lift")}>
        {label}
        <ChevronRight className="ml-auto" />
      </Radix.SubTrigger>
      <Radix.Portal>
        <Radix.SubContent className={surface} sideOffset={6}>
          {children}
        </Radix.SubContent>
      </Radix.Portal>
    </Radix.Sub>
  )
}

export function MenuChoice({ checked, onSelect, children }: { checked: boolean; onSelect: () => void; children: ReactNode }) {
  return (
    <Radix.CheckboxItem checked={checked} onSelect={onSelect} className={cn(item, "relative pr-9")}>
      {children}
      <Radix.ItemIndicator className="absolute right-2.5">
        <Check className="text-gold!" />
      </Radix.ItemIndicator>
    </Radix.CheckboxItem>
  )
}
