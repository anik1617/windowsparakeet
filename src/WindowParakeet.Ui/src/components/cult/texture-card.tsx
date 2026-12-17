// From Cult UI (https://www.cult-ui.com), MIT License, Copyright (c) 2023 Jordan-Gilliam. Recoloured, and drawn with fewer elements.
import type { HTMLAttributes } from "react"
import { cn } from "@/lib/utils"

/** A matte panel whose edge is built from thin nested borders, like stacked card. */
export function TextureCard({ className, children, ...props }: HTMLAttributes<HTMLDivElement>) {
  return (
    <div className="rounded-panel border border-shade bg-shade p-px" {...props}>
      <div className="h-full rounded-[15px] border border-line bg-linear-to-b from-raised/80 to-panel">
        <div className={cn("grain h-full rounded-[14px] p-5", className)}>{children}</div>
      </div>
    </div>
  )
}
