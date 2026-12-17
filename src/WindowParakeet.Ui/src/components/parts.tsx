import { Dithering } from "@paper-design/shaders-react"
import { motion, useReducedMotion } from "motion/react"
import { memo, type ReactNode } from "react"
import { cn } from "@/lib/utils"

const Picture = memo(Dithering)

/** A page that scrolls as a whole, or fills the window when its parts scroll by themselves. */
export function Page({ title, aside, children, fill }: { title: string; aside?: ReactNode; children: ReactNode; fill?: boolean }) {
  return (
    <div className={cn("h-full", fill ? "flex flex-col px-9 pt-7" : "overflow-y-auto px-9 py-7")}>
      <div className="mb-5 flex min-h-10 items-center justify-between gap-4">
        <h1 className="text-[27px] leading-tight font-bold tracking-tight">{title}</h1>
        {aside}
      </div>
      {children}
    </div>
  )
}

/** An empty page says what will appear there and how to make it happen. */
export function Empty({ title, children }: { title: string; children?: ReactNode }) {
  const still = useReducedMotion()
  return (
    <div className="animate-appear grid place-items-center py-20 text-center">
      <div className="max-w-sm">
        <div className="mx-auto mb-6 size-36 overflow-hidden rounded-full" aria-hidden>
          <Picture colorBack="#0f1b18" colorFront="#7fae3f" shape="sphere" type="8x8" size={3} scale={0.9} speed={still ? 0 : 0.6} style={{ width: "100%", height: "100%" }} />
        </div>
        <h2 className="text-lg font-semibold">{title}</h2>
        {children && <div className="mt-1.5 text-soft">{children}</div>}
      </div>
    </div>
  )
}

/** A dithered progress bar. Without a fraction, its dots drift to show that work is going on. */
export function Progress({ fraction, label, className }: { fraction: number | null; label: string; className?: string }) {
  return (
    <div role="progressbar" aria-label={label} aria-valuenow={fraction === null ? undefined : Math.round(fraction * 100)} className={cn("relative h-2 overflow-hidden rounded-[3px] bg-shade", className)}>
      {fraction === null ? (
        <motion.div className="dots absolute inset-y-0 -left-4 w-[calc(100%+16px)] text-leaf" animate={{ x: [0, 16] }} transition={{ repeat: Infinity, duration: 0.8, ease: "linear" }} />
      ) : (
        <>
          <motion.div className="dots absolute inset-y-0 left-0 text-leaf" initial={false} animate={{ width: `${Math.min(100, fraction * 100 + 3)}%` }} transition={{ ease: "easeOut", duration: 0.4 }} />
          <motion.div className="absolute inset-y-0 left-0 bg-gold" initial={false} animate={{ width: `${fraction * 100}%` }} transition={{ ease: "easeOut", duration: 0.4 }} />
        </>
      )}
    </div>
  )
}

/** Keys drawn as keycaps. They go down while the key is really held. */
export function Keys({ keys, down, large }: { keys: string; down?: boolean; large?: boolean }) {
  return (
    <span className="inline-flex items-center gap-[0.25em] whitespace-nowrap align-baseline">
      {keys.split(" + ").map((key) => (
        <kbd
          key={key}
          className={cn(
            "inline-block rounded-[0.28em] border border-shade bg-lift px-[0.42em] font-sans font-semibold text-text transition-[translate,box-shadow,background-color,color] duration-75",
            large ? "leading-[1.25] shadow-[0_0.14em_0_#0b1512,inset_0_1px_0_#48665b]" : "text-[0.92em] shadow-[0_2px_0_#0b1512,inset_0_1px_0_#48665b]",
            down && "translate-y-[0.11em] bg-gold text-ink shadow-[0_0.03em_0_#0b1512]"
          )}
        >
          {key}
        </kbd>
      ))}
    </span>
  )
}
