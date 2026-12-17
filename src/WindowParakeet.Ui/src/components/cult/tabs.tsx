// Based on Direction Aware Tabs from Cult UI (https://www.cult-ui.com), MIT License, Copyright (c) 2023 Jordan-Gilliam.
// Rebuilt on Radix tabs, so that arrow keys and screen readers work.
import { motion } from "motion/react"
import { Tabs as Radix } from "radix-ui"
import { useId, useRef, type ReactNode } from "react"
import { cn } from "@/lib/utils"

export interface Tab {
  id: string
  label: ReactNode
  content: ReactNode
}

export function Tabs({ tabs, value, onChange, className, aside }: { tabs: Tab[]; value: string; onChange: (id: string) => void; className?: string; aside?: ReactNode }) {
  const bubble = useId()
  const index = tabs.findIndex((t) => t.id === value)
  const previous = useRef(index)
  const direction = Math.sign(index - previous.current)
  previous.current = index

  return (
    <Radix.Root value={value} onValueChange={onChange} className={cn("flex min-h-0 flex-col", className)}>
      <div className="flex items-center justify-between gap-3">
        <Radix.List className="flex gap-0.5 rounded-[11px] bg-shade p-[3px]">
          {tabs.map((tab) => (
            <Radix.Trigger key={tab.id} value={tab.id} className="relative rounded-lg px-3 py-1 text-[14px] font-medium text-soft transition-colors hover:text-text data-[state=active]:text-text">
              {tab.id === value && (
                <motion.span layoutId={bubble} className="absolute inset-0 rounded-lg bg-lift" transition={{ type: "spring", bounce: 0.19, duration: 0.4 }} />
              )}
              <span className="relative flex items-center gap-1.5">{tab.label}</span>
            </Radix.Trigger>
          ))}
        </Radix.List>
        {aside}
      </div>
      {tabs.map((tab) => (
        <Radix.Content key={tab.id} value={tab.id} asChild tabIndex={-1}>
          <motion.div
            className="mt-4 flex min-h-0 flex-1 flex-col outline-none"
            initial={direction === 0 ? false : { x: 28 * direction, opacity: 0 }}
            animate={{ x: 0, opacity: 1 }}
            transition={{ type: "spring", bounce: 0.1, duration: 0.35 }}
          >
            {tab.content}
          </motion.div>
        </Radix.Content>
      ))}
    </Radix.Root>
  )
}
