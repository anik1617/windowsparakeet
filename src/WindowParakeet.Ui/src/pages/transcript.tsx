import { ArrowLeft, ArrowUp, Copy, Ellipsis, FileOutput, FolderOpen, Replace, RotateCcw, Square, Star, Trash2, Users } from "lucide-react"
import { motion } from "motion/react"
import { useEffect, useMemo, useRef, useState, type ReactNode } from "react"
import { Tabs } from "@/components/cult/tabs"
import { Button } from "@/components/cult/texture-button"
import { Markdown } from "@/components/markdown"
import { Progress } from "@/components/parts"
import { Player, usePlayer } from "@/components/player"
import { Script } from "@/components/script"
import { ask, attempt, confirm, notify } from "@/components/ui/dialogs"
import { Input, Select, TextArea } from "@/components/ui/fields"
import { Menu, MenuChoice, MenuItem, MenuSeparator, SubMenu } from "@/components/ui/menu"
import { call, useHost, useStream } from "@/lib/host"
import type { Prompt, Transcript } from "@/lib/types"
import { clock, cn, colorsOf, when } from "@/lib/utils"

const formats = [
  ["txt", "Text"], ["md", "Markdown"], ["docx", "Word"], ["pdf", "PDF"], ["srt", "Subtitles"], ["vtt", "Web subtitles"], ["json", "Data"],
] as const

interface Props {
  hasAi: boolean
  onBack: () => void
  onRetry: () => void
}

export function TranscriptPage({ id, ...props }: Props & { id: string }) {
  const [t, reload] = useHost<Transcript | null>("transcript", { id }, ["library"])
  const { onBack } = props
  useEffect(() => {
    if (t === null) onBack() // it was deleted
  }, [t, onBack])
  return t ? <Loaded t={t} reload={reload} {...props} /> : null
}

function Loaded({ t, reload, hasAi, onBack, onRetry }: Props & { t: Transcript; reload: () => Promise<void> }) {
  const [tab, setTab] = useState("transcript")
  const [finding, setFinding] = useState(false)
  const player = usePlayer(t)
  const colors = useMemo(() => colorsOf(t.speakers, t.kind === "meeting"), [t.speakers, t.kind])
  // Kept here, so that an answer carries on while another tab is open.
  const summary = useStream()
  const answer = useStream()
  const [running, setRunning] = useState("")
  const [asked, setAsked] = useState("")

  const retry = async () => {
    if (t.paragraphs.length > 0 && !(await confirm("Transcribe this again?", "The new text replaces the current one, including your corrections.", "Transcribe again"))) return
    await attempt(call("transcript.retry", { id: t.id }))
    onRetry()
  }
  const remove = async () => {
    const what = t.deletesRecording ? "Its summaries, chat, notes and the recording are deleted too." : "Its summaries, chat and notes are deleted too. Your original file is not touched."
    if (!(await confirm(`Delete "${t.title}"?`, `${what} This cannot be undone.`, "Delete"))) return
    player.unload()
    await attempt(call("transcript.delete", { id: t.id }))
  }
  const replace = async () => {
    const values = await ask("Find and replace", "Replace all", { label: "Find", value: "" }, { label: "Replace with", value: "" })
    if (!values?.[0]?.trim()) return
    const count = await attempt(call<number>("transcript.replace", { id: t.id, find: values[0], replace: values[1] }))
    if (count !== undefined) notify(count === 0 ? "No matches found." : `Replaced ${count}.`)
  }
  const findSpeakers = async (people: number | null) => {
    if (t.speakers.some((s) => s.name !== s.id) && !(await confirm("Split the speakers again?", "This clears the names you gave them.", "Split again", false))) return
    setFinding(true)
    await attempt(call("transcript.people", { id: t.id, people }))
    setFinding(false)
  }
  const rename = async (speaker: string) => {
    const values = await ask("Rename speaker", "Rename", { label: "Name", value: t.speakers.find((s) => s.id === speaker)?.name ?? "" })
    if (values) void attempt(call("transcript.speaker", { id: t.id, speaker, name: values[0] }))
  }
  const save = async (format: string) => {
    const name = await attempt(call<string | null>("transcript.export", { id: t.id, format }))
    if (name) notify(`Saved ${name}.`)
  }
  const copy = () => void attempt(call("transcript.copy", { id: t.id }).then(() => notify("Transcript copied.")))
  const run = (prompt: Prompt) => {
    setRunning(prompt.name)
    void attempt(summary.run("prompt.run", { id: t.id, prompt: prompt.id }, reload))
  }
  const askAbout = async (question: string) => {
    setAsked(question)
    return (await attempt(answer.run("ask", { id: t.id, question }, reload).then(() => true))) === true
  }

  return (
    <div className="flex h-full flex-col px-9 pt-6">
      <header className="flex items-start gap-1">
        <Button variant="quiet" size="icon" aria-label="Back" title="Back" onClick={onBack} className="-ml-2.5"><ArrowLeft /></Button>
        <div className="min-w-0 flex-1">
          <Title t={t} />
          <p className="readable truncate px-2 text-[14px] text-soft tabular-nums">
            {when(t.createdAt)}{t.durationSeconds > 0 && `, ${clock(t.durationSeconds)} long`}{t.sourceUrl && `, ${t.sourceUrl}`}
          </p>
        </div>
        <Button
          variant="quiet" size="icon" aria-label="Favourite" aria-pressed={t.isFavorite} title={t.isFavorite ? "Remove from favourites" : "Add to favourites"}
          onClick={() => void call("transcript.favorite", { id: t.id })}
        >
          <motion.span key={String(t.isFavorite)} initial={{ scale: 0.6 }} animate={{ scale: 1 }} transition={{ type: "spring", bounce: 0.6, duration: 0.4 }}>
            <Star className={cn(t.isFavorite && "fill-gold text-gold")} />
          </motion.span>
        </Button>
        <Button variant="quiet" size="icon" aria-label="Copy transcript" title="Copy transcript" onClick={copy}><Copy /></Button>
        <Menu trigger={<Button variant="quiet" size="icon" aria-label="Export" title="Export"><FileOutput /></Button>}>
          {formats.map(([format, name]) => (
            <MenuItem key={format} onSelect={() => void save(format)}>{name} <span className="ml-auto text-soft">.{format}</span></MenuItem>
          ))}
        </Menu>
        <Menu trigger={<Button variant="quiet" size="icon" aria-label="More" title="More"><Ellipsis /></Button>}>
          <MenuItem onSelect={() => void replace()}><Replace /> Find and replace</MenuItem>
          <SubMenu
            label={<><Users /> How many {t.kind === "meeting" && "other "}people</>}
            disabled={finding || t.status !== "completed" || t.paragraphs.length === 0}
          >
            {[null, ...Array.from({ length: 10 }, (_, i) => i + 1)].map((n) => (
              <MenuChoice key={n ?? 0} checked={t.speakerCount === n} onSelect={() => void findSpeakers(n)}>{n ?? "Automatic"}</MenuChoice>
            ))}
          </SubMenu>
          <MenuItem onSelect={() => void retry()}><RotateCcw /> Transcribe again</MenuItem>
          <MenuItem onSelect={() => void attempt(call("transcript.showFile", { id: t.id }))}><FolderOpen /> Show the file</MenuItem>
          <MenuSeparator />
          <MenuItem danger onSelect={() => void remove()}><Trash2 /> Delete</MenuItem>
        </Menu>
      </header>

      {t.status === "failed" && (
        <div role="alert" className="mt-4 flex items-center justify-between gap-4 rounded-xl border border-coral/50 bg-coral/10 px-4 py-2.5">
          <span className="readable">This was not transcribed: {t.error}</span>
          <Button size="sm" onClick={() => void retry()}>Try again</Button>
        </div>
      )}
      {finding && (
        <div className="mt-4 text-soft">
          Working out who is speaking...
          <Progress fraction={null} label="Working out who is speaking" className="mt-2" />
        </div>
      )}

      <div className="mt-4 flex min-h-0 flex-1 gap-6">
        <Tabs
          className="min-w-0 flex-1" value={tab} onChange={setTab}
          aside={tab === "transcript" && t.speakers.length > 0 && <Speakers t={t} colors={colors} onRename={(s) => void rename(s)} />}
          tabs={[
            { id: "transcript", label: "Transcript", content: <Script t={t} colors={colors} player={player} onRename={(s) => void rename(s)} /> },
            { id: "summaries", label: "Summaries", content: <Summaries t={t} hasAi={hasAi} text={summary.text} running={running} onStop={summary.stop} onRun={run} /> },
            { id: "ask", label: "Ask", content: <Chat t={t} hasAi={hasAi} text={answer.text} asked={asked} onStop={answer.stop} onAsk={askAbout} /> },
            { id: "notes", label: "Notes", content: <Notes t={t} /> },
          ]}
        />
        {player.element}
      </div>
      <Player t={t} colors={colors} player={player} />
    </div>
  )
}

function Title({ t }: { t: Transcript }) {
  const [title, setTitle] = useState(t.title)
  const editing = useRef(false)
  useEffect(() => {
    if (!editing.current) setTitle(t.title)
  }, [t.title])
  const cancelled = useRef(false)
  return (
    <input
      value={title} maxLength={300} aria-label="Title" spellCheck={false}
      onFocus={() => (editing.current = true)} onChange={(e) => setTitle(e.target.value)}
      onKeyDown={(e) => {
        cancelled.current = e.key === "Escape"
        if (e.key === "Enter" || e.key === "Escape") e.currentTarget.blur()
      }}
      onBlur={() => {
        editing.current = false
        if (cancelled.current || !title.trim()) setTitle(t.title)
        else if (title.trim() !== t.title) void call("transcript.title", { id: t.id, text: title })
        cancelled.current = false
      }}
      className="w-full truncate rounded-lg bg-transparent px-2 text-[23px] leading-8 font-bold tracking-tight transition-colors select-text hover:bg-panel focus:bg-shade focus:outline-none"
    />
  )
}

function Speakers({ t, colors, onRename }: { t: Transcript; colors: Map<string, string>; onRename: (speaker: string) => void }) {
  const total = t.speakers.reduce((sum, s) => sum + s.seconds, 0) || 1
  return (
    <div className="flex min-w-0 flex-wrap justify-end gap-x-1">
      {t.speakers.map((s) => (
        <button
          key={s.id} type="button" onClick={() => onRename(s.id)} title={`Spoke for ${clock(s.seconds)}. Click to rename.`}
          className="flex items-center gap-1.5 rounded-lg px-2 py-0.5 text-[14px] transition-colors hover:bg-panel"
        >
          <span className="size-2.5 rounded-[3px]" style={{ background: colors.get(s.id) }} />
          <span className="max-w-36 truncate">{s.name}</span>
          {t.speakers.length > 1 && <span className="text-soft tabular-nums">{Math.round((s.seconds / total) * 100)}%</span>}
        </button>
      ))}
    </div>
  )
}

const NeedsAi = () => <p className="text-soft">Choose an AI provider in Settings to use this. Only text is sent to it, never audio.</p>
const Thinking = () => <span className="animate-blink text-soft">Thinking...</span>

function Answer({ title, action, live, children }: { title?: string; action?: ReactNode; live?: boolean; children: ReactNode }) {
  return (
    <motion.article initial={live ? { opacity: 0, y: 8 } : false} animate={{ opacity: 1, y: 0 }} className="rounded-xl bg-panel px-5 py-4">
      {title && (
        <div className="mb-2 flex items-center justify-between">
          <h3 className="text-[17px] font-semibold">{title}</h3>
          {action}
        </div>
      )}
      {children}
    </motion.article>
  )
}

interface SummariesProps {
  t: Transcript
  hasAi: boolean
  /** What has been written so far, or null when nothing is running. */
  text: string | null
  running: string
  onRun: (prompt: Prompt) => void
  onStop: () => void
}

function Summaries({ t, hasAi, text, running, onRun, onStop }: SummariesProps) {
  const [prompts = []] = useHost<Prompt[]>("prompts", { category: "result" }, ["library"])
  const [chosen, setChosen] = useState("")
  const prompt = prompts.find((p) => p.id === chosen) ?? prompts[0]
  if (!hasAi && t.results.length === 0) return <NeedsAi />

  const remove = async (id: string, name: string) => {
    if (await confirm(`Delete this "${name}"?`, "This cannot be undone.", "Delete")) void attempt(call("result.delete", { id }))
  }
  return (
    <>
      <div className="flex gap-2">
        <Select value={prompt?.id ?? ""} options={prompts.map((p) => ({ value: p.id, label: p.name }))} onChange={setChosen} label="Prompt" className="max-w-80" />
        {text === null ? (
          <Button variant="primary" disabled={!prompt || !hasAi} onClick={() => prompt && onRun(prompt)}>Run</Button>
        ) : (
          <Button onClick={onStop}><Square className="fill-current" /> Stop</Button>
        )}
      </div>
      <div className="mt-4 min-h-0 flex-1 space-y-3 overflow-y-auto pb-6">
        {text !== null && <Answer live title={running}>{text ? <Markdown text={text} /> : <Thinking />}</Answer>}
        {t.results.map((r) => (
          <Answer
            key={r.id} title={r.promptName}
            action={
              <span className="flex">
                <Button variant="quiet" size="icon" aria-label={`Copy ${r.promptName}`} title="Copy" onClick={() => void attempt(call("copy", { text: r.content }).then(() => notify("Copied.")))}><Copy /></Button>
                <Button variant="quiet" size="icon" aria-label={`Delete ${r.promptName}`} title="Delete" onClick={() => void remove(r.id, r.promptName)}><Trash2 /></Button>
              </span>
            }
          >
            <Markdown text={r.content} />
          </Answer>
        ))}
        {text === null && t.results.length === 0 && <p className="text-soft">Choose a prompt and press Run.</p>}
      </div>
    </>
  )
}

interface ChatProps {
  t: Transcript
  hasAi: boolean
  text: string | null
  asked: string
  /** Gives false when there was no answer, so the question can be put back. */
  onAsk: (question: string) => Promise<boolean>
  onStop: () => void
}

function Chat({ t, hasAi, text, asked, onAsk, onStop }: ChatProps) {
  const [question, setQuestion] = useState("")
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => {
    if (box.current) box.current.scrollTop = box.current.scrollHeight
  }, [t.chat.length, text])
  if (!hasAi && t.chat.length === 0) return <NeedsAi />

  const send = async () => {
    const asking = question.trim()
    if (!asking || text !== null) return
    setQuestion("")
    if (!(await onAsk(asking))) setQuestion(asking)
  }
  const clear = async () => {
    if (await confirm("Clear this conversation?", "This cannot be undone.", "Clear")) void attempt(call("chat.clear", { id: t.id }))
  }
  return (
    <>
      <div ref={box} className="min-h-0 flex-1 space-y-3 overflow-y-auto pb-3">
        {t.chat.length === 0 && text === null && <p className="text-soft">Ask anything about this transcript.</p>}
        {t.chat.map((m) => (m.isUser ? <Question key={m.id} text={m.content} /> : <Answer key={m.id}><Markdown text={m.content} /></Answer>))}
        {text !== null && (
          <>
            <Question live text={asked} />
            <Answer live>{text ? <Markdown text={text} /> : <Thinking />}</Answer>
          </>
        )}
      </div>
      <form
        className="flex gap-2 pb-5"
        onSubmit={(e) => {
          e.preventDefault()
          void send()
        }}
      >
        <Input value={question} onChange={(e) => setQuestion(e.target.value)} placeholder="Ask about this transcript" aria-label="Ask about this transcript" disabled={!hasAi} />
        {text === null ? (
          <Button type="submit" variant="primary" disabled={!question.trim()}><ArrowUp /> Ask</Button>
        ) : (
          <Button onClick={onStop}><Square className="fill-current" /> Stop</Button>
        )}
        {t.chat.length > 0 && text === null && <Button variant="quiet" onClick={() => void clear()}>Clear</Button>}
      </form>
    </>
  )
}

export const Question = ({ text, live }: { text: string; live?: boolean }) => (
  <motion.p initial={live ? { opacity: 0, y: 8 } : false} animate={{ opacity: 1, y: 0 }} className="readable ml-auto w-fit max-w-[75%] rounded-xl rounded-br-sm bg-lift px-4 py-2 whitespace-pre-wrap">
    {text}
  </motion.p>
)

/** Saves shortly after typing stops, and at once when the tab or page is left. */
function Notes({ t }: { t: Transcript }) {
  const [notes, setNotes] = useState(t.notes)
  const saved = useRef(t.notes)
  const save = useRef(() => {})
  save.current = () => {
    if (notes === saved.current) return
    saved.current = notes
    void call("transcript.notes", { id: t.id, text: notes })
  }
  useEffect(() => {
    const timer = setTimeout(() => save.current(), 400)
    return () => clearTimeout(timer)
  }, [notes])
  useEffect(() => () => save.current(), [])
  return <TextArea value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="Write anything you want to keep with this transcript" aria-label="Notes" className="mb-5 flex-1" />
}
