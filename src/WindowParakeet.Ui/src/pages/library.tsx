import { FileAudio, Link2, Star, Users } from "lucide-react"
import { AnimatePresence, motion } from "motion/react"
import { useDeferredValue, useState } from "react"
import { Empty, Keys, Page } from "@/components/parts"
import { SearchBox, Select } from "@/components/ui/fields"
import { useHost } from "@/lib/host"
import type { AppState, Row } from "@/lib/types"
import { clock, cn, when } from "@/lib/utils"

const icons = { file: FileAudio, url: Link2, meeting: Users }
const filters = [
  { value: "all", label: "Everything" }, { value: "favourite", label: "Favourites" }, { value: "file", label: "Files" },
  { value: "url", label: "Links" }, { value: "meeting", label: "Meetings" },
]

export function LibraryPage({ meetings, state, onOpen }: { meetings: boolean; state: AppState; onOpen: (id: string) => void }) {
  const [search, setSearch] = useState("")
  const [show, setShow] = useState("all")
  const [rows] = useHost<Row[]>("transcripts", { search: useDeferredValue(search), show: meetings ? "meeting" : show }, ["library"])

  return (
    <Page title={meetings ? "Meetings" : "Library"} fill>
      <div className="mb-3 flex gap-2">
        <SearchBox value={search} onChange={setSearch} label={meetings ? "Search meetings" : "Search titles, transcripts and notes"} />
        {!meetings && <Select value={show} options={filters} onChange={setShow} label="Show" className="w-38" />}
      </div>
      <div className="-mx-3 min-h-0 flex-1 overflow-y-auto pb-6">
        {rows?.length === 0 &&
          (search.trim() ? <Empty title="Nothing matches that search" />
            : meetings ? <Empty title="No meetings yet">{state.hasMeetingKey ? <>Press <Keys keys={state.keys.meeting} /> to record one.</> : "Start one from the Transcribe page."}</Empty>
            : show !== "all" ? <Empty title="Nothing here yet" />
            : <Empty title="No transcripts yet">Drop a file or paste a link on the Transcribe page.</Empty>)}
        <ul>
          <AnimatePresence initial={false} mode="popLayout">
            {rows?.map((row) => (
              <motion.li key={row.id} layout="position" initial={{ opacity: 0 }} animate={{ opacity: 1 }} exit={{ opacity: 0, transition: { duration: 0.1 } }} transition={{ type: "spring", bounce: 0, duration: 0.3 }}>
                <TranscriptRow row={row} onOpen={onOpen} />
              </motion.li>
            ))}
          </AnimatePresence>
        </ul>
      </div>
    </Page>
  )
}

export function TranscriptRow({ row, onOpen }: { row: Row; onOpen: (id: string) => void }) {
  const Icon = icons[row.kind]
  return (
    <button type="button" onClick={() => onOpen(row.id)} className="group flex w-full items-center gap-4 rounded-xl px-3 py-2.5 text-left transition-colors hover:bg-panel">
      <span className="grid size-10 shrink-0 place-items-center rounded-[11px] bg-panel text-soft transition-colors group-hover:bg-raised group-hover:text-gold">
        <Icon className="size-[18px]" strokeWidth={1.8} />
      </span>
      <span className="min-w-0 flex-1">
        <span className="flex items-center gap-1.5">
          <span className="truncate font-semibold">{row.title}</span>
          {row.isFavorite && <Star aria-label="Favourite" className="size-3.5 shrink-0 fill-gold text-gold" />}
        </span>
        <span className={cn("block truncate text-[14.5px]", row.status === "failed" ? "text-coral" : "text-soft")}>
          {row.status === "processing" ? "Transcribing..." : row.status === "failed" ? `Not transcribed: ${row.error}` : row.preview || "No speech found"}
        </span>
      </span>
      <span className="shrink-0 text-right text-[13.5px] text-soft tabular-nums">
        <span className="block">{when(row.createdAt)}</span>
        <span className="block">{row.durationSeconds > 0 && clock(row.durationSeconds)}</span>
      </span>
    </button>
  )
}
