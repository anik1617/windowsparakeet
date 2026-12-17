import { memo, useCallback, useEffect, useMemo, useRef, type MouseEvent } from "react"
import type { Paragraph, Transcript } from "@/lib/types"
import { clock, cn } from "@/lib/utils"
import type { PlayerState } from "./player"

interface Props {
  t: Transcript
  colors: Map<string, string>
  player: PlayerState
  onRename: (speaker: string) => void
}

/** The transcript itself. While it plays, the spoken word is marked and the page follows along. */
export function Script({ t, colors, player, onRename }: Props) {
  const list = useRef<HTMLOListElement>(null)
  const { isPlaying, isReady, time, seek } = player
  const current = isPlaying || time > 0 ? t.paragraphs.findLastIndex((p) => p.start <= time + 0.05) : -1
  const word = current < 0 ? -1 : t.paragraphs[current]!.words.findLastIndex((w) => w[1] <= time + 0.05)
  const names = useMemo(() => new Map(t.speakers.map((s) => [s.id, s.name])), [t.speakers])

  const scrolled = useRef(-Infinity)
  useEffect(() => {
    // Do not pull the page away while the reader is looking somewhere else.
    if (!isPlaying || current < 0 || performance.now() - scrolled.current < 4000) return
    list.current?.children[current]?.scrollIntoView({ block: "center", behavior: "smooth" })
  }, [current, isPlaying])

  const rename = useRef(onRename)
  rename.current = onRename
  const onSpeaker = useCallback((speaker: string) => rename.current(speaker), [])

  if (t.paragraphs.length === 0)
    return <p className="text-soft">{t.status === "processing" ? "This is still being transcribed." : t.status === "failed" ? "There is no text yet." : "No speech was found."}</p>
  return (
    <ol ref={list} onWheel={() => (scrolled.current = performance.now())} className="-mx-3 min-h-0 flex-1 overflow-y-auto pb-6">
      {t.paragraphs.map((p, i) => (
        <Passage
          key={`${i}-${p.start}`} p={p} name={p.speaker && names.get(p.speaker)} color={(p.speaker && colors.get(p.speaker)) || undefined}
          word={i === current ? word : -1} canSeek={isReady} onSeek={seek} onSpeaker={onSpeaker}
        />
      ))}
    </ol>
  )
}

interface PassageProps {
  p: Paragraph
  name: string | null | undefined
  color: string | undefined
  /** The word being spoken, or -1. */
  word: number
  canSeek: boolean
  onSeek: (seconds: number, play?: boolean) => void
  onSpeaker: (speaker: string) => void
}

const Passage = memo(function Passage({ p, name, color, word, canSeek, onSeek, onSpeaker }: PassageProps) {
  // Pressing a word jumps to it. Selecting text to copy does not.
  const onWord = (e: MouseEvent) => {
    const index = (e.target as HTMLElement).dataset.i
    if (canSeek && index && getSelection()?.isCollapsed) onSeek(p.words[Number(index)]![1])
  }
  return (
    <li className={cn("rounded-xl px-3 py-2.5 transition-colors duration-300 [contain-intrinsic-size:auto_90px] [content-visibility:auto]", word >= 0 && "bg-panel")}>
      <div className="mb-0.5 flex items-baseline gap-2.5">
        {name && (
          <button type="button" onClick={() => onSpeaker(p.speaker!)} title="Rename this speaker" className="flex items-baseline gap-1.5 font-semibold hover:underline">
            <span className="size-2.5 rounded-[3px]" style={{ background: color }} />
            {name}
          </button>
        )}
        <button
          type="button" disabled={!canSeek} onClick={() => onSeek(p.start, true)} title={canSeek ? "Play from here" : undefined}
          className="text-[13px] text-soft tabular-nums enabled:hover:text-gold"
        >
          {clock(p.start)}
        </button>
      </div>
      <p onClick={onWord} className="readable max-w-[75ch] text-[16px] leading-[1.65]">
        {p.words.map(([text], i) => (
          <span key={i}>
            <span data-i={i} className={i === word ? "rounded-[4px] bg-gold text-ink shadow-[0_0_0_2px_var(--color-gold)]" : undefined}>{text}</span>{" "}
          </span>
        ))}
      </p>
    </li>
  )
})
