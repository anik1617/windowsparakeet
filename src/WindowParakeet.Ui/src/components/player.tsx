import { Pause, Play } from "lucide-react"
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react"
import { Button } from "@/components/cult/texture-button"
import { Select } from "@/components/ui/fields"
import { mediaUrl } from "@/lib/host"
import type { Transcript } from "@/lib/types"
import { clock, cn } from "@/lib/utils"

const speeds = ["0.75", "1", "1.25", "1.5", "2"].map((s) => ({ value: s, label: `${s}x` }))

export interface PlayerState {
  /** The video itself. For plain audio it stays hidden. */
  element: ReactNode
  isReady: boolean
  isPlaying: boolean
  time: number
  duration: number
  speed: string
  toggle: () => void
  seek: (seconds: number, play?: boolean) => void
  setSpeed: (speed: string) => void
  unload: () => void
}

export function usePlayer(t: Transcript): PlayerState {
  const media = useRef<HTMLVideoElement>(null)
  const [source, setSource] = useState(t.hasMedia ? mediaUrl(t.id) : undefined)
  const [isReady, setReady] = useState(false)
  const [isPlaying, setPlaying] = useState(false)
  const [time, setTime] = useState(0)
  const [duration, setDuration] = useState(t.durationSeconds)
  const [speed, setSpeed] = useState("1")
  const [hasPicture, setHasPicture] = useState(false)

  useEffect(() => {
    if (media.current) media.current.playbackRate = Number(speed)
  }, [speed, isReady])

  useEffect(() => {
    if (!isPlaying) return
    // The browser reports the time only four times a second, which is too coarse to follow single words.
    let frame = requestAnimationFrame(function follow() {
      if (media.current) setTime(media.current.currentTime)
      frame = requestAnimationFrame(follow)
    })
    return () => cancelAnimationFrame(frame)
  }, [isPlaying])

  const toggle = useCallback(() => {
    const m = media.current
    if (m?.paused) void m.play().catch(() => {})
    else m?.pause()
  }, [])
  const seek = useCallback((seconds: number, play = false) => {
    const m = media.current
    if (!m) return
    m.currentTime = seconds
    setTime(seconds)
    if (play && m.paused) void m.play().catch(() => {})
  }, [])
  const unload = useCallback(() => setSource(undefined), [])

  const element = source && (
    <video
      ref={media} src={source} preload="metadata" onClick={toggle}
      className={cn("max-h-72 w-[34%] shrink-0 self-start rounded-xl bg-shade", !hasPicture && "hidden")}
      onLoadedMetadata={(e) => {
        const m = e.currentTarget
        setReady(true)
        setHasPicture(m.videoWidth > 0)
        if (Number.isFinite(m.duration)) setDuration(m.duration)
      }}
      onPlay={() => setPlaying(true)}
      onPause={() => setPlaying(false)}
      onEnded={() => seek(0)}
      onError={() => {
        setReady(false)
        // Some formats only Windows can read. The app then makes a copy that plays here.
        setSource((now) => (now === mediaUrl(t.id) ? mediaUrl(t.id, true) : undefined))
      }}
    />
  )
  return { element, isReady, isPlaying, time, duration, speed, toggle, seek, setSpeed, unload }
}

interface PlayerProps {
  t: Transcript
  colors: Map<string, string>
  player: PlayerState
}

/** The position bar doubles as a map of the conversation: each stretch has the colour of whoever is speaking. */
export function Player({ t, colors, player }: PlayerProps) {
  const { isReady, isPlaying, time, duration, toggle } = player
  const total = duration || 1

  const map = useMemo(() => {
    const stretches: { speaker: string | null; start: number; end: number }[] = []
    for (const p of t.paragraphs) {
      const last = stretches.at(-1)
      if (last && last.speaker === p.speaker && p.start - last.end < total / 200) last.end = p.end
      else stretches.push({ speaker: p.speaker, start: p.start, end: p.end })
    }
    return stretches.map((s) => (
      <span
        key={s.start} className="absolute inset-y-0 min-w-0.5 rounded-[3px]"
        style={{
          left: `${(s.start / total) * 100}%`, width: `calc(${((s.end - s.start) / total) * 100}% - 2px)`,
          background: (s.speaker && colors.get(s.speaker)) || "#7fae3f",
        }}
      />
    ))
  }, [t.paragraphs, colors, total])

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const busy = (e.target as Element).closest("input, textarea, button, [role=menu], [role=dialog], [role=tab]")
      if (e.code !== "Space" || !isReady || busy) return
      e.preventDefault()
      toggle()
    }
    window.addEventListener("keydown", onKey)
    return () => window.removeEventListener("keydown", onKey)
  }, [isReady, toggle])

  if (!isReady) return null
  const at = Math.min(100, (time / total) * 100)
  const label = isPlaying ? "Pause" : "Play"
  return (
    <div className="animate-appear -mx-9 flex items-center gap-4 border-t border-line bg-shade px-9 py-3">
      <Button variant="primary" size="icon" aria-label={label} title={label} onClick={toggle}>
        {isPlaying ? <Pause className="fill-current" /> : <Play className="fill-current" />}
      </Button>
      <div className="relative h-7 flex-1 rounded-md has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-gold">
        <div aria-hidden className="absolute inset-x-0 top-1/2 h-3 -translate-y-1/2 overflow-hidden rounded-[4px] bg-raised">
          <div className="absolute inset-0 opacity-40">{map}</div>
          <div className="absolute inset-0" style={{ clipPath: `inset(0 ${100 - at}% 0 0)` }}>{map}</div>
        </div>
        <div aria-hidden className="pointer-events-none absolute inset-y-0.5 w-[3px] -translate-x-1/2 rounded-full bg-text shadow-[0_0_0_2px_#0b1512]" style={{ left: `${at}%` }} />
        <input
          type="range" min={0} max={total} step={0.1} value={Math.min(time, total)} aria-label="Position" aria-valuetext={`${clock(time)} of ${clock(total)}`}
          onChange={(e) => player.seek(Number(e.target.value))} className="absolute inset-0 w-full cursor-pointer opacity-0"
        />
      </div>
      <span className="text-[14px] text-soft tabular-nums">{clock(time)} / {clock(total)}</span>
      <Select value={player.speed} options={speeds} onChange={player.setSpeed} label="Speed" className="w-22" />
    </div>
  )
}
