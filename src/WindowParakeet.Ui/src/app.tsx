import { AudioLines, BookA, Library, MessageSquareText, Mic, Settings, Sparkles, Users, type LucideIcon } from "lucide-react"
import { motion } from "motion/react"
import { useEffect, useState } from "react"
import { useHost } from "./lib/host"
import type { AppState } from "./lib/types"
import { clock, cn } from "./lib/utils"
import { DictationsPage } from "./pages/dictations"
import { LibraryPage } from "./pages/library"
import { PromptsPage } from "./pages/prompts"
import { SettingsPage } from "./pages/settings"
import { TranscribePage } from "./pages/transcribe"
import { TranscriptPage } from "./pages/transcript"
import { VocabularyPage } from "./pages/vocabulary"

const sections = [
  { name: "Transcribe", icon: AudioLines },
  { name: "Library", icon: Library },
  { name: "Meetings", icon: Users },
  { name: "Dictations", icon: MessageSquareText },
  { name: "AI prompts", icon: Sparkles },
  { name: "Vocabulary", icon: BookA },
  { name: "Settings", icon: Settings },
] as const satisfies { name: string; icon: LucideIcon }[]

export type Section = (typeof sections)[number]["name"]

export function App() {
  const [section, setSection] = useState<Section>("Transcribe")
  const [transcript, setTranscript] = useState<string | null>(null)
  const [state] = useHost<AppState>("state", {}, ["state", "dictation"])

  const go = (to: Section) => {
    setTranscript(null)
    setSection(to)
  }
  if (!state) return null

  return (
    <div className="flex h-full">
      <nav aria-label="Sections" className="grain flex w-52 shrink-0 flex-col border-r border-line/50 bg-shade p-3 pt-5">
        {sections.map(({ name, icon: Icon }) => (
          <button
            key={name} type="button" onClick={() => go(name)} aria-current={name === section ? "page" : undefined}
            className={cn("group relative flex items-center gap-3 rounded-[10px] px-3 py-2 text-left transition-colors", name === section ? "text-text" : "text-soft hover:text-text")}
          >
            {name === section && (
              <motion.span layoutId="section" className="absolute inset-0 rounded-[10px] bg-raised" transition={{ type: "spring", bounce: 0.18, duration: 0.4 }}>
                <span className="absolute inset-y-2.5 left-0 w-[3px] rounded-full bg-gold" />
              </motion.span>
            )}
            <Icon className={cn("relative size-[18px] transition-colors", name === section && "text-gold")} strokeWidth={1.8} />
            <span className="relative font-medium">{name}</span>
          </button>
        ))}
        <div className="mt-auto px-3 pb-2">{state.meeting.recording && <Recording meeting={state.meeting} />}</div>
      </nav>

      <main className="relative min-w-0 flex-1">
        <motion.div key={transcript ?? section} className="h-full" initial={{ opacity: 0, y: 6 }} animate={{ opacity: 1, y: 0 }} transition={{ duration: 0.18, ease: "easeOut" }}>
          {transcript ? (
            <TranscriptPage key={transcript} id={transcript} hasAi={state.hasAi} onBack={() => setTranscript(null)} onRetry={() => go("Transcribe")} />
          ) : section === "Transcribe" ? (
            <TranscribePage state={state} onOpen={setTranscript} />
          ) : section === "Library" || section === "Meetings" ? (
            <LibraryPage key={section} meetings={section === "Meetings"} state={state} onOpen={setTranscript} />
          ) : section === "Dictations" ? (
            <DictationsPage state={state} />
          ) : section === "AI prompts" ? (
            <PromptsPage hasAi={state.hasAi} />
          ) : section === "Vocabulary" ? (
            <VocabularyPage />
          ) : (
            <SettingsPage />
          )}
        </motion.div>
      </main>
    </div>
  )
}

function Recording({ meeting }: { meeting: AppState["meeting"] }) {
  const elapsed = useElapsed(meeting)
  return (
    <div className="flex items-center gap-2 text-[14px] text-soft">
      <Mic className={cn("size-4 text-coral", !meeting.paused && "animate-blink")} />
      <span className="tabular-nums">{meeting.paused ? "Paused" : "Recording"} {clock(elapsed)}</span>
    </div>
  )
}

/** Counts on from the time the app last reported. */
export function useElapsed({ elapsed, paused }: { elapsed: number; paused: boolean }) {
  const [now, setNow] = useState(elapsed)
  useEffect(() => {
    setNow(elapsed)
    if (paused) return
    const start = performance.now()
    const timer = setInterval(() => setNow(elapsed + (performance.now() - start) / 1000), 250)
    return () => clearInterval(timer)
  }, [elapsed, paused])
  return now
}
