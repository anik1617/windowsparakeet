import { useEffect, useState } from "react"
import { Button } from "@/components/cult/texture-button"
import { call } from "@/lib/host"
import { notify } from "./ui/dialogs"

/** Windows key codes that tell the left and right key apart, which the browser's own code does not. */
const sided: Record<string, number> = {
  ControlLeft: 0xa2, ControlRight: 0xa3, AltLeft: 0xa4, AltRight: 0xa5, ShiftLeft: 0xa0, ShiftRight: 0xa1, MetaLeft: 0x5b, MetaRight: 0x5c,
}

interface Props {
  /** The shortcut as people read it, or "None". */
  shown: string
  name: string
  /** Hold-to-talk needs one key that can be held, such as Right Ctrl or F13. */
  single?: boolean
  onChange: (keys: string | null, label: string) => void
}

/** A button that shows a shortcut and, once pressed, records the next one. */
export function ShortcutButton({ shown, name, single = false, onChange }: Props) {
  const [recording, setRecording] = useState(false)

  useEffect(() => {
    if (!recording) return
    void call("shortcut.record", { on: true })
    const stop = () => setRecording(false)

    const accept = async (e: KeyboardEvent) => {
      const result = await call<{ keys?: string; label?: string; error?: string }>("shortcut.check", {
        key: sided[e.code] ?? e.keyCode, ctrl: e.ctrlKey, alt: e.altKey, shift: e.shiftKey, win: e.metaKey, single,
      })
      if (result.error) return notify(result.error)
      stop()
      onChange(result.keys!, result.label!)
    }
    const down = (e: KeyboardEvent) => {
      e.preventDefault()
      e.stopPropagation()
      if (e.repeat) return
      if (e.code === "Escape") stop()
      else if ((e.code === "Backspace" || e.code === "Delete") && !e.ctrlKey && !e.altKey && !e.shiftKey) {
        stop()
        onChange(null, "None")
      }
      // A lone modifier only counts when it is let go, because it may be the start of a combination.
      else if (!(e.code in sided)) void accept(e)
    }
    const up = (e: KeyboardEvent) => {
      e.preventDefault()
      e.stopPropagation()
      if (single && e.code in sided) void accept(e)
    }
    window.addEventListener("keydown", down, true)
    window.addEventListener("keyup", up, true)
    window.addEventListener("blur", stop)
    return () => {
      window.removeEventListener("keydown", down, true)
      window.removeEventListener("keyup", up, true)
      window.removeEventListener("blur", stop)
      void call("shortcut.record", { on: false })
    }
  }, [recording, single, onChange])

  return (
    <Button
      className="min-w-44" aria-label={`${name}: ${shown}. Press to change.`}
      title="Click, then press the new keys. Delete removes the shortcut, Esc cancels." onClick={() => setRecording(!recording)}
    >
      {recording ? <span className="animate-blink text-gold">Press the keys...</span> : shown}
    </Button>
  )
}
