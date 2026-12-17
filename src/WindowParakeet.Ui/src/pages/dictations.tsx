import { Copy, Trash2 } from "lucide-react"
import { AnimatePresence, motion } from "motion/react"
import { Tooltip } from "radix-ui"
import { useDeferredValue, useState } from "react"
import { RollingNumber } from "@/components/cult/rolling-number"
import { TextureCard } from "@/components/cult/texture-card"
import { Button } from "@/components/cult/texture-button"
import { Empty, Page } from "@/components/parts"
import { attempt, confirm, notify } from "@/components/ui/dialogs"
import { SearchBox } from "@/components/ui/fields"
import { call, useHost } from "@/lib/host"
import type { AppState, Dictation, Stats } from "@/lib/types"
import { plural, when } from "@/lib/utils"

export function DictationsPage({ state }: { state: AppState }) {
  const [search, setSearch] = useState("")
  const [rows] = useHost<Dictation[]>("dictations", { search: useDeferredValue(search) }, ["library"])
  const [stats] = useHost<Stats>("dictation.stats", {}, ["library"])

  const clear = async () => {
    if (await confirm("Delete all dictation history?", "Your totals are kept. This cannot be undone.", "Delete history")) void attempt(call("dictation.clear"))
  }

  return (
    <Page title="Dictations" aside={rows && rows.length > 0 && <Button variant="quiet" size="sm" onClick={() => void clear()}>Clear history</Button>}>
      {stats && stats.count > 0 && <Summary stats={stats} />}
      <div className="mb-3 flex"><SearchBox value={search} onChange={setSearch} label="Search dictations" /></div>
      {rows?.length === 0 &&
        (search.trim() ? <Empty title="Nothing matches that search" />
          : state.keepsHistory ? <Empty title="No dictations yet">What you dictate appears here.</Empty>
          : <Empty title="Dictation history is off">You can turn it on in Settings.</Empty>)}
      <ul className="space-y-1.5">
        <AnimatePresence initial={false} mode="popLayout">
          {rows?.map((d) => (
            <motion.li key={d.id} layout="position" initial={{ opacity: 0, y: -8 }} animate={{ opacity: 1, y: 0 }} exit={{ opacity: 0, x: 24 }} transition={{ type: "spring", bounce: 0, duration: 0.3 }} className="group flex gap-3 rounded-xl bg-panel py-3 pr-2 pl-4">
              <div className="min-w-0 flex-1">
                <p className="readable break-words whitespace-pre-wrap">{d.text}</p>
                <p className="mt-1 text-[13.5px] text-soft">{when(d.createdAt)}, {plural(d.wordCount, "word")}{d.app && ` in ${d.app}`}</p>
              </div>
              <div className="flex gap-0.5 opacity-60 transition-opacity group-focus-within:opacity-100 group-hover:opacity-100">
                <Button variant="quiet" size="icon" aria-label="Copy" title="Copy" onClick={() => void attempt(call("copy", { text: d.text }).then(() => notify("Copied.")))}><Copy /></Button>
                <Button variant="quiet" size="icon" aria-label="Delete" title="Delete" onClick={() => void attempt(call("dictation.delete", { id: d.id }))}><Trash2 /></Button>
              </div>
            </motion.li>
          ))}
        </AnimatePresence>
      </ul>
    </Page>
  )
}

function Summary({ stats }: { stats: Stats }) {
  return (
    <TextureCard className="mb-0 grid grid-cols-[auto_minmax(0,1fr)] items-end gap-x-10 gap-y-4" style={{ marginBottom: 20 }}>
      <div>
        <div className="text-[44px] leading-none font-bold tracking-tight tabular-nums"><RollingNumber value={stats.words} /></div>
        <div className="mt-1.5 text-soft">words spoken instead of typed</div>
      </div>
      <Activity days={stats.days} />
      <p className="col-span-2 border-t border-line pt-3 text-soft">
        <Fact value={Math.round(stats.wordsPerMinute)} /> words a minute across <Fact value={stats.count} /> {stats.count === 1 ? "dictation" : "dictations"}.{" "}
        {stats.streak > 1 && <>You have dictated <Fact value={stats.streak} /> days in a row.</>}
      </p>
    </TextureCard>
  )
}

const Fact = ({ value }: { value: number }) => <span className="font-semibold text-text tabular-nums"><RollingNumber value={value} /></span>

/** Words per day over the last eight weeks. */
function Activity({ days }: { days: Stats["days"] }) {
  const most = Math.max(...days.map((d) => d.words), 1)
  const name = (date: string) => new Date(`${date}T12:00`).toLocaleDateString([], { weekday: "short", day: "numeric", month: "short" })
  return (
    <figure>
      <div role="img" aria-label={`Words a day over the last eight weeks. The most was ${plural(most, "word")}.`} className="flex h-20 items-end">
        {days.map((d, i) => (
          <Tooltip.Root key={d.date} delayDuration={0}>
            <Tooltip.Trigger asChild>
              <div className="group flex h-full min-w-0 flex-1 items-end px-px">
                <motion.div
                  className={d.words ? "w-full rounded-t-[4px] bg-leaf group-hover:bg-gold" : "h-0.5 w-full bg-line"}
                  initial={d.words ? { height: 0 } : false} animate={d.words ? { height: `${Math.max(6, (d.words / most) * 100)}%` } : undefined}
                  transition={{ type: "spring", bounce: 0.15, duration: 0.6, delay: i * 0.006 }}
                />
              </div>
            </Tooltip.Trigger>
            <Tooltip.Portal>
              <Tooltip.Content sideOffset={6} className="z-50 rounded-lg border border-line bg-raised px-2.5 py-1 text-[13.5px] shadow-lg">
                <span className="font-semibold">{plural(d.words, "word")}</span> <span className="text-soft">{name(d.date)}</span>
              </Tooltip.Content>
            </Tooltip.Portal>
          </Tooltip.Root>
        ))}
      </div>
      <figcaption className="mt-1.5 flex justify-between border-t border-line pt-1 text-[12.5px] text-soft"><span>8 weeks ago</span><span>Today</span></figcaption>
    </figure>
  )
}
