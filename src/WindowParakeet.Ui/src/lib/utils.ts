import { clsx, type ClassValue } from "clsx"
import { twMerge } from "tailwind-merge"
import type { Speaker } from "./types"

export const cn = (...inputs: ClassValue[]) => twMerge(clsx(inputs))

export function clock(seconds: number) {
  const s = Math.max(0, Math.floor(seconds))
  const two = (n: number) => String(n).padStart(2, "0")
  const [h, m] = [Math.floor(s / 3600), Math.floor(s / 60) % 60]
  return h > 0 ? `${h}:${two(m)}:${two(s % 60)}` : `${m}:${two(s % 60)}`
}

export function when(iso: string) {
  const date = new Date(iso)
  const time = date.toLocaleTimeString([], { hour: "numeric", minute: "2-digit" })
  const days = Math.round((new Date().setHours(0, 0, 0, 0) - new Date(date).setHours(0, 0, 0, 0)) / 86_400_000)
  if (days === 0) return `Today, ${time}`
  if (days === 1) return `Yesterday, ${time}`
  const sameYear = date.getFullYear() === new Date().getFullYear()
  return `${date.toLocaleDateString([], { day: "numeric", month: "short", year: sameYear ? undefined : "numeric" })}, ${time}`
}

export const plural = (n: number, one: string, many = `${one}s`) => `${n.toLocaleString()} ${n === 1 ? one : many}`

/**
 * Checked for colour blindness against the panel colour. Only four hues stay clearly apart, so further speakers
 * share a neutral one. Their names are always shown too.
 */
const speakerColors = ["#c08f14", "#3b8fd4", "#d95f43", "#1fa58a"]
const neutral = "#8f9c93"

/** In a meeting gold belongs to the user. Everyone else takes the next colour, in order of appearance. */
export function colorsOf(speakers: Speaker[], isMeeting: boolean) {
  const others = speakers.filter((s) => !s.isMe)
  const free = isMeeting ? speakerColors.slice(1) : speakerColors
  return new Map(speakers.map((s) => [s.id, s.isMe ? speakerColors[0]! : (free[others.indexOf(s)] ?? neutral)]))
}
