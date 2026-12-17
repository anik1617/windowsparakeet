// From Cult UI (https://www.cult-ui.com), MIT License, Copyright (c) 2023 Jordan-Gilliam. Recoloured, with a pressed state.
import { cva, type VariantProps } from "class-variance-authority"
import type { ButtonHTMLAttributes, Ref } from "react"
import { cn } from "@/lib/utils"

const outer = cva(
  "group/button inline-flex shrink-0 border p-px transition-transform duration-100 active:translate-y-px disabled:pointer-events-none disabled:opacity-45",
  {
    variants: {
      variant: {
        primary: "border-shade bg-linear-to-b from-[#ffe08a] to-[#c99d1f]",
        record: "border-shade bg-linear-to-b from-[#ffab92] to-[#c2492a]",
        secondary: "border-shade bg-line",
        quiet: "border-transparent",
      },
      size: { default: "rounded-[10px]", sm: "rounded-lg", icon: "size-9 rounded-[10px]" },
    },
    defaultVariants: { variant: "secondary", size: "default" },
  }
)

const inner = cva("flex h-full w-full items-center justify-center gap-2 whitespace-nowrap font-medium transition-colors duration-150 [&_svg]:size-4 [&_svg]:shrink-0", {
  variants: {
    variant: {
      primary: "bg-gold text-ink group-hover/button:bg-[#f8d566]",
      record: "bg-coral text-[#230a03] group-hover/button:bg-[#f58a6c]",
      secondary: "bg-raised text-text group-hover/button:bg-lift",
      quiet: "text-soft group-hover/button:bg-raised group-hover/button:text-text group-data-[state=open]/button:bg-raised group-data-[state=open]/button:text-text",
    },
    size: { default: "rounded-control px-4 py-1.5 text-[14.5px]", sm: "rounded-[7px] px-2.5 py-1 text-[13.5px]", icon: "rounded-control" },
  },
  defaultVariants: { variant: "secondary", size: "default" },
})

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement>, VariantProps<typeof outer> {
  ref?: Ref<HTMLButtonElement>
}

export function Button({ variant, size, className, children, ...props }: ButtonProps) {
  return (
    <button type="button" className={cn(outer({ variant, size }), className)} {...props}>
      <span className={inner({ variant, size })}>{children}</span>
    </button>
  )
}
