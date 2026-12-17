import { Circle, FolderOpen, Square, X } from "lucide-react"
import { AnimatePresence, motion } from "motion/react"
import { useEffect, useRef, useState } from "react"
import { TextureCard } from "@/components/cult/texture-card"
import { Button } from "@/components/cult/texture-button"
import { Keys, Progress } from "@/components/parts"
import { Plumage, loudness } from "@/components/plumage"
import { attempt } from "@/components/ui/dialogs"
import { Input, PeopleSelect } from "@/components/ui/fields"
import { call, useEvent, useHost } from "@/lib/host"
import type { AppState, Job, Kind, Row, Status } from "@/lib/types"
import { TranscriptRow } from "./library"

export function TranscribePage({ state, onOpen }: { state: AppState; onOpen: (id: string) => void }) {
  const [jobs = []] = useHost<Job[]>("jobs", {}, ["library", "progress"])
  const [recent = []] = useHost<Row[]>("transcripts", {}, ["library"])
  const [people, setPeople] = useState<number | null>(null)
  const [link, setLink] = useState("")
  const isLink = /^https?:\/\/\S+\.\S+/i.test(link.trim())
  const done = recent.filter((t) => t.status !== "processing").slice(0, 4)

  // Jump to the result when it is the only thing the user was waiting for.
  useEvent<{ id: string; kind: Kind; status: Status }>("finished", async (t) => {
    if (t.status !== "completed" || t.kind === "meeting") return
    if ((await call<Job[]>("jobs")).length === 0) onOpen(t.id)
  })

  const addLink = async () => {
    if (!isLink) return
    if ((await attempt(call("link.add", { url: link, people }).then(() => true))) === true) setLink("")
  }

  return (
    <div className="h-full overflow-y-auto">
      <DropAnywhere onDrop={(files) => void attempt(call("files.add", { people }, files))} />
      {state.hasModel ? <Hero state={state} /> : <Setup state={state} />}

      <div className="space-y-7 px-9 pb-9">
        <div className="grid grid-cols-[minmax(0,1.7fr)_minmax(230px,1fr)] gap-4 max-[1000px]:grid-cols-1">
          <TextureCard>
            <h2 className="text-[17px] font-semibold">Transcribe a file or link</h2>
            <p className="mt-0.5 text-soft">Drop audio, video or a folder anywhere in this window.</p>
            <form
              className="mt-4 flex gap-2"
              onSubmit={(e) => {
                e.preventDefault()
                void addLink()
              }}
            >
              <Input value={link} onChange={(e) => setLink(e.target.value)} placeholder="Paste a YouTube, podcast or video link" aria-label="Video or podcast link" />
              {link ? (
                <Button type="submit" variant="primary" disabled={!isLink || !state.hasModel}>Transcribe</Button>
              ) : (
                <Button onClick={() => void attempt(call("files.browse", { people }))} disabled={!state.hasModel}><FolderOpen /> Choose files</Button>
              )}
            </form>
            <div className="mt-3 flex items-center justify-between gap-3 text-[14.5px] text-soft">
              How many people are speaking?
              <PeopleSelect people={people} onChange={setPeople} label="How many people are speaking" />
            </div>
          </TextureCard>

          <TextureCard className="flex flex-col">
            <h2 className="text-[17px] font-semibold">Record a meeting</h2>
            <p className="mt-0.5 mb-4 text-soft">Captures your microphone and the PC's sound. Ask everyone first.</p>
            <div className="mt-auto flex flex-wrap items-center justify-between gap-2">
              <Button variant="record" onClick={() => void call("meeting.toggle")} disabled={!state.hasModel}>
                {state.meeting.recording ? <><Square className="fill-current" /> Stop and save</> : <><Circle className="fill-current" /> Start recording</>}
              </Button>
              {state.hasMeetingKey && <span className="text-[13px] text-soft"><Keys keys={state.keys.meeting} /></span>}
            </div>
          </TextureCard>
        </div>

        <AnimatePresence initial={false}>
          {jobs.length > 0 && (
            <motion.section initial={{ opacity: 0, height: 0 }} animate={{ opacity: 1, height: "auto" }} exit={{ opacity: 0, height: 0 }} className="overflow-hidden">
              <h2 className="mb-2 text-[17px] font-semibold">In progress</h2>
              <ul className="space-y-2">
                <AnimatePresence initial={false}>
                  {jobs.map((job) => (
                    <motion.li key={job.id} layout exit={{ opacity: 0, x: 24 }} className="flex items-center gap-4 rounded-xl bg-panel px-4 py-3">
                      <div className="min-w-0 flex-1">
                        <div className="flex justify-between gap-4">
                          <span className="truncate font-medium">{job.title}</span>
                          <span className="shrink-0 text-soft tabular-nums">{job.stage}{job.fraction !== null && ` ${Math.round(job.fraction * 100)}%`}</span>
                        </div>
                        <Progress fraction={job.stage === "Waiting" ? 0 : job.fraction} label={`${job.title}: ${job.stage}`} className="mt-2" />
                      </div>
                      <Button variant="quiet" size="icon" aria-label={`Cancel ${job.title}`} title="Cancel" onClick={() => void call("job.cancel", { id: job.id })}><X /></Button>
                    </motion.li>
                  ))}
                </AnimatePresence>
              </ul>
            </motion.section>
          )}
        </AnimatePresence>

        {done.length > 0 && (
          <section>
            <h2 className="mb-1 text-[17px] font-semibold">Latest transcripts</h2>
            <ul className="-mx-3">{done.map((t) => <li key={t.id}><TranscriptRow row={t} onOpen={onOpen} /></li>)}</ul>
          </section>
        )}
      </div>
    </div>
  )
}

/** The real thing, live: the key goes down when you hold it, and the picture is drawn from your voice. */
function Hero({ state }: { state: AppState }) {
  const level = useRef(0)
  useEvent<number>("level", (value) => (level.current = loudness(value)))
  const listening = state.dictation === "recording" || state.dictation === "handsFree"
  const live = useRef(listening)
  live.current = listening
  const key = state.hasHold ? state.keys.hold : state.keys.handsFree
  const hasKey = state.hasHold || state.hasHandsFree

  return (
    <section className="relative flex h-72 flex-col justify-center overflow-hidden px-9">
      <Plumage read={() => (live.current ? level.current : null)} className="absolute inset-y-0 right-0 h-full w-[53%] max-[1040px]:opacity-25" />
      <div className="relative max-w-[400px]" aria-live="polite">
        <h1 className="text-[42px] leading-[1.18] font-bold tracking-[-0.02em]">
          {!hasKey ? "Talk in any app" : listening ? <>Listening. {state.dictation === "recording" ? "Let go of" : "Tap"} <Keys keys={key} large down={state.dictation === "recording"} /> to finish</>
            : state.dictation === "transcribing" ? "Writing it down..."
            : state.hasHold ? <>Hold <Keys keys={key} large /> and talk</> : <>Press <Keys keys={key} large /> and talk</>}
        </h1>
        <p className="mt-3 max-w-[340px] text-[16px] text-soft">
          {!hasKey ? "Choose a dictation shortcut in Settings to start."
            : listening ? "Esc cancels."
            : <>Your words appear where the cursor is, in any app.{state.hasHold && " Double-tap to talk hands-free."}</>}
        </p>
      </div>
    </section>
  )
}

function Setup({ state }: { state: AppState }) {
  const { model } = state
  return (
    <section className="relative flex h-80 flex-col justify-center overflow-hidden px-9">
      <Plumage read={() => null} className="absolute inset-y-0 right-0 h-full w-[46%] max-[1040px]:opacity-25" />
      <div className="relative max-w-[470px]">
        <h1 className="text-[36px] leading-tight font-bold tracking-[-0.02em]">One download to get started</h1>
        <p className="mt-3 text-[16px] text-soft">
          {model.name} turns speech into text on this PC, so your voice never leaves it. It is {model.megabytes} MB, from the sherpa-onnx project on GitHub.
        </p>
        {model.progress === null ? (
          <Button variant="primary" className="mt-5" onClick={() => void call("model.download", { id: model.id })}>Download</Button>
        ) : (
          <div className="mt-5 flex items-center gap-3">
            <Progress fraction={model.progress} label="Model download" className="w-56" />
            <span className="w-24 text-soft tabular-nums">{model.progress >= 0.999 ? "Unpacking..." : `${Math.floor(model.progress * 100)}%`}</span>
            <Button variant="quiet" size="sm" onClick={() => void call("model.cancel", { id: model.id })}>Cancel</Button>
          </div>
        )}
      </div>
    </section>
  )
}

function DropAnywhere({ onDrop }: { onDrop: (files: FileList) => void }) {
  const [over, setOver] = useState(false)
  const handler = useRef(onDrop)
  handler.current = onDrop
  useEffect(() => {
    let depth = 0 // moving between elements leaves one and enters the next
    const hasFiles = (e: DragEvent) => e.dataTransfer?.types.includes("Files")
    const enter = (e: DragEvent) => hasFiles(e) && ++depth && setOver(true)
    const leave = (e: DragEvent) => hasFiles(e) && --depth <= 0 && setOver(false)
    const drop = (e: DragEvent) => {
      depth = 0
      setOver(false)
      if (e.dataTransfer?.files.length) handler.current(e.dataTransfer.files)
    }
    window.addEventListener("dragenter", enter)
    window.addEventListener("dragleave", leave)
    window.addEventListener("drop", drop)
    return () => {
      window.removeEventListener("dragenter", enter)
      window.removeEventListener("dragleave", leave)
      window.removeEventListener("drop", drop)
    }
  }, [])
  return (
    <AnimatePresence>
      {over && (
        <motion.div className="pointer-events-none absolute inset-3 z-30 grid place-items-center rounded-2xl border-2 border-dashed border-gold bg-pine/92" initial={{ opacity: 0, scale: 0.98 }} animate={{ opacity: 1, scale: 1 }} exit={{ opacity: 0 }} transition={{ duration: 0.12 }}>
          <span className="text-2xl font-bold">Drop to transcribe</span>
        </motion.div>
      )}
    </AnimatePresence>
  )
}
