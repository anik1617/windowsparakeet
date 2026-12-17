import { ArrowUp, Pause, Play, Square } from "lucide-react"
import { motion } from "motion/react"
import { useEffect, useRef, useState } from "react"
import { useElapsed } from "./app"
import { Tabs } from "./components/cult/tabs"
import { Button } from "./components/cult/texture-button"
import { Markdown } from "./components/markdown"
import { Plumage, loudness } from "./components/plumage"
import { attempt, confirm } from "./components/ui/dialogs"
import { Input, PeopleSelect, TextArea } from "./components/ui/fields"
import { call, useEvent, useHost, useStream } from "./lib/host"
import type { LiveLine, Meeting } from "./lib/types"
import { clock, cn } from "./lib/utils"
import { Question } from "./pages/transcript"

export function MeetingPanel() {
  const [meeting] = useHost<Meeting>("meeting", {}, ["state"])
  return meeting ? <Panel meeting={meeting} /> : null
}

function Panel({ meeting }: { meeting: Meeting }) {
  const [draft, setDraft] = useState({ title: meeting.title, notes: meeting.notes, people: meeting.people })
  const [tab, setTab] = useState("live")
  const elapsed = useElapsed(meeting)
  const answer = useStream()
  const [asked, setAsked] = useState("")
  const [answered, setAnswered] = useState("")
  const levels = useRef({ microphone: 0, system: 0 })
  useEvent<{ source: "microphone" | "system"; level: number }>("meetingLevel", ({ source, level }) => (levels.current[source] = loudness(level)))
  const paused = useRef(meeting.paused)
  paused.current = meeting.paused

  const change = (next: Partial<typeof draft>) => {
    const all = { ...draft, ...next }
    setDraft(all)
    void call("meeting.draft", all)
  }
  const stop = () => void call("meeting.stop")
  useEvent("confirmStop", async () => {
    if (await confirm("The meeting is still recording", "Stop it now and save the recording?", "Stop and save", false)) stop()
  })
  const discard = async () => {
    if (await confirm("Discard this recording?", "The recording and your notes are deleted. This cannot be undone.", "Discard")) void call("meeting.discard")
  }
  const latest = useRef("")
  useEffect(() => {
    if (answer.text) latest.current = answer.text
  }, [answer.text])
  const ask = async (question: string, shown = question) => {
    setAsked(shown)
    setAnswered("")
    latest.current = ""
    await attempt(answer.run("meeting.ask", { question }))
    setAnswered(latest.current)
  }

  return (
    <div className="flex h-full flex-col">
      <header className="relative overflow-hidden bg-shade px-5 pt-4 pb-3">
        <div className="relative z-10 flex items-center gap-3">
          <span className={cn("size-3 rounded-full bg-coral", meeting.paused ? "opacity-30" : "animate-blink")} />
          <span className="text-[30px] leading-none font-bold tracking-tight tabular-nums">{clock(elapsed)}</span>
          {meeting.paused && <span className="text-soft">Paused</span>}
          <span className="ml-auto flex gap-2">
            <Button size="icon" aria-label={meeting.paused ? "Resume" : "Pause"} title={meeting.paused ? "Resume" : "Pause"} onClick={() => void call("meeting.pause")}>
              {meeting.paused ? <Play className="fill-current" /> : <Pause className="fill-current" />}
            </Button>
            <Button variant="record" onClick={stop}><Square className="fill-current" /> Stop and save</Button>
          </span>
        </div>
        <div className="mt-3 flex gap-3">
          {meeting.hasMicrophone && <Voice name="You" read={() => (paused.current ? null : levels.current.microphone)} />}
          {meeting.hasSystem && <Voice name="Others" read={() => (paused.current ? null : levels.current.system)} other />}
        </div>
      </header>

      <div className="flex min-h-0 flex-1 flex-col px-5 pt-4">
        <Input value={draft.title} maxLength={300} onChange={(e) => change({ title: e.target.value })} aria-label="Meeting title" className="font-semibold" />
        <div className="my-3 flex items-center justify-between text-[14.5px] text-soft" title="Leave this on Automatic if you are not sure. You can change it after the meeting too.">
          How many other people?
          <PeopleSelect people={draft.people} onChange={(people) => change({ people })} label="How many other people" />
        </div>
        <Tabs
          className="flex-1" value={tab} onChange={setTab}
          tabs={[
            { id: "live", label: "Live", content: <Live initial={meeting.lines} /> },
            { id: "notes", label: "Notes", content: <TextArea value={draft.notes} onChange={(e) => change({ notes: e.target.value })} placeholder="Notes are saved with the transcript" aria-label="Notes" className="flex-1" /> },
            {
              id: "ask", label: "Ask",
              content: <AskMeeting quick={meeting.quick} asked={asked} text={answer.text ?? answered} isRunning={answer.isRunning} onAsk={(q, shown) => void ask(q, shown)} />,
            },
          ]}
        />
        <div className="py-2"><Button variant="quiet" size="sm" className="-ml-2" onClick={() => void discard()}>Discard recording</Button></div>
      </div>
    </div>
  )
}

function Voice({ name, read, other }: { name: string; read: () => number | null; other?: boolean }) {
  return (
    <div className="min-w-0 flex-1">
      <Plumage read={read} dot={2} className="h-14 w-full" {...(other && { inner: "#6cb4ee", outer: "#2d6f9f" })} />
      <div className="text-center text-[13px] text-soft">{name}</div>
    </div>
  )
}

function Live({ initial }: { initial: LiveLine[] }) {
  const [lines, setLines] = useState(() => new Map(initial.map((l) => [l.id, l])))
  const box = useRef<HTMLDivElement>(null)
  const follow = useRef(true)
  useEvent<LiveLine>("line", (line) =>
    setLines((now) => {
      const next = new Map(now)
      if (line.text) next.set(line.id, line)
      else next.delete(line.id)
      return next
    })
  )
  useEffect(() => {
    if (follow.current && box.current) box.current.scrollTop = box.current.scrollHeight
  }, [lines])

  return (
    <div
      ref={box} className="min-h-0 flex-1 space-y-2.5 overflow-y-auto"
      onScroll={(e) => {
        const b = e.currentTarget
        follow.current = b.scrollTop + b.clientHeight > b.scrollHeight - 40
      }}
    >
      {lines.size === 0 && <p className="text-soft">Speech appears here as people talk. Faded text may still change. The final transcript is made from the whole recording.</p>}
      {[...lines.values()].sort((a, b) => a.id - b.id).map((line) => (
        <motion.p key={line.id} initial={{ opacity: 0, y: 6 }} animate={{ opacity: 1, y: 0 }} className="readable flex gap-2.5">
          <span title={line.speaker} className={cn("mt-1.5 h-3.5 w-1 shrink-0 rounded-full", line.speaker === "Me" ? "bg-[#c08f14]" : "bg-[#3b8fd4]")} />
          <span className="min-w-0">
            <span className="mr-1.5 font-semibold">{line.speaker === "Me" ? "You" : line.speaker}</span>
            <span className={cn("transition-colors duration-500", !line.isFinal && "text-soft")}>
              {line.text.split(" ").map((word, i) => <span key={`${i}-${word}`} className="animate-appear">{word} </span>)}
            </span>
          </span>
        </motion.p>
      ))}
    </div>
  )
}

function AskMeeting({ quick, asked, text, isRunning, onAsk }: { quick: Meeting["quick"]; asked: string; text: string; isRunning: boolean; onAsk: (question: string, shown?: string) => void }) {
  const [question, setQuestion] = useState("")
  return (
    <>
      <div className="flex flex-wrap gap-1.5">
        {quick.map((q) => <Button key={q.label} size="sm" disabled={isRunning} onClick={() => onAsk(q.prompt, q.label)}>{q.label}</Button>)}
      </div>
      <div className="my-3 min-h-0 flex-1 space-y-3 overflow-y-auto">
        {asked && <Question live key={asked} text={asked} />}
        {text ? <Markdown text={text} /> : isRunning ? <span className="animate-blink text-soft">Thinking...</span> : !asked && <p className="text-soft">Ask about the meeting so far. Nothing you ask here is saved.</p>}
      </div>
      <form
        className="flex gap-2"
        onSubmit={(e) => {
          e.preventDefault()
          if (!question.trim() || isRunning) return
          onAsk(question.trim())
          setQuestion("")
        }}
      >
        <Input value={question} onChange={(e) => setQuestion(e.target.value)} placeholder="Ask about the meeting so far" aria-label="Ask about the meeting so far" />
        <Button type="submit" variant="primary" size="icon" aria-label="Ask" disabled={!question.trim() || isRunning}><ArrowUp /></Button>
      </form>
    </>
  )
}
