import { Check } from "lucide-react"
import { useEffect, useState, type ReactNode } from "react"
import { TextureCard } from "@/components/cult/texture-card"
import { Button } from "@/components/cult/texture-button"
import { Page, Progress } from "@/components/parts"
import { ShortcutButton } from "@/components/shortcut"
import { attempt, confirm } from "@/components/ui/dialogs"
import { Input, Row, Select, Switch } from "@/components/ui/fields"
import { call, useHost } from "@/lib/host"
import type { Model, Settings } from "@/lib/types"

const set = (name: keyof Settings, value: unknown) => void attempt(call("setting", { name, value }))

export function SettingsPage() {
  const [s, reload] = useHost<Settings>("settings", {}, ["state"])
  const [microphones = []] = useHost<{ id: string; name: string }[]>("microphones")
  if (!s) return null

  const toggle = (name: keyof Settings, label: string, hint?: string) => (
    <Row label={label} hint={hint}><Switch checked={s[name] as boolean} onChange={(on) => set(name, on)} label={label} /></Row>
  )
  const shortcut = (name: "holdToTalkKey" | "handsFreeKey" | "meetingKey", shown: string, label: string, hint?: string) => (
    <Row label={label} hint={hint}><ShortcutButton name={label} shown={shown} single={name === "holdToTalkKey"} onChange={(keys) => set(name, keys ?? "")} /></Row>
  )

  return (
    <Page title="Settings">
      <div className="max-w-[780px] space-y-4">
        <Group title="Shortcuts">
          {shortcut("holdToTalkKey", s.labels.hold, "Hold to talk", "Double-tap it to talk hands-free")}
          {shortcut("handsFreeKey", s.labels.handsFree, "Start or stop hands-free dictation")}
          {shortcut("meetingKey", s.labels.meeting, "Start or stop a meeting")}
          {s.conflicts.length > 0 && <p role="alert" className="pt-1 text-coral">Off, because another feature uses the same keys: {s.conflicts.join(", ")}.</p>}
        </Group>

        <Group title="Dictation">
          <Row label="Microphone"><Select value={s.microphoneId} options={microphones.map((m) => ({ value: m.id, label: m.name }))} onChange={(v) => set("microphoneId", v)} label="Microphone" className="w-76" /></Row>
          <Row label="Text cleanup">
            <Select
              value={s.cleanup} options={[{ value: "clean", label: "Fix fillers, words and snippets" }, { value: "raw", label: "Exactly as heard" }]}
              onChange={(v) => set("cleanup", v)} label="Text cleanup" className="w-76"
            />
          </Row>
          <Row label="Write for the middle of a sentence" hint="No capital at the start or full stop at the end">
            <Switch checked={s.insertionStyle === "inline"} onChange={(on) => set("insertionStyle", on ? "inline" : "sentence")} label="Write for the middle of a sentence" />
          </Row>
          {toggle("spokenPunctuation", "Spoken punctuation", "\"Question mark\" becomes ? and \"exclamation mark\" becomes !")}
          {toggle("removeUm", "Remove \"um\"", "Turn this off for German or Portuguese")}
          {toggle("playSounds", "Play a sound when recording starts and stops")}
          {toggle("keepDictationHistory", "Keep a history of dictations on this PC")}
        </Group>

        <Group title="Meetings">
          {toggle("recordMicrophone", "Record my microphone")}
          {toggle("recordSystemAudio", "Record the PC's sound", "This is how the other people are heard")}
          {toggle("detectSpeakers", "Work out who is speaking")}
        </Group>

        <Group title="Speech models" about="These run on this PC. Audio is never sent anywhere."><Models /></Group>
        <Group title="AI" about="Optional, for summaries, questions and Transforms. The text involved is sent to the provider you choose. Audio never is. Ollama and LM Studio keep everything on this PC."><Ai s={s} /></Group>

        <Group title="App">
          <Row label="Start with Windows" hint="It opens in the tray, next to the clock">
            <Switch checked={s.startsWithWindows} onChange={(on) => void attempt(call("startup", { on })).then(reload)} label="Start with Windows" />
          </Row>
          <div className="mt-2 flex gap-2">
            <Button onClick={() => void call("openData")}>Open data folder</Button>
            <Button onClick={() => void call("quit")}>Quit WindowParakeet</Button>
          </div>
          <p className="mt-4 text-[14px] text-soft">WindowParakeet {s.version}. Free software under the GPL-3.0, based on MacParakeet by Daniel Moon.</p>
        </Group>
      </div>
    </Page>
  )
}

function Group({ title, about, children }: { title: string; about?: string; children: ReactNode }) {
  return (
    <TextureCard>
      <h2 className="text-[17px] font-semibold">{title}</h2>
      {about && <p className="mt-0.5 max-w-[62ch] text-[14.5px] text-soft">{about}</p>}
      <div className="mt-2">{children}</div>
    </TextureCard>
  )
}

function Models() {
  const [models = []] = useHost<Model[]>("models", {}, ["state"])
  return models.map((m) => (
    <Row key={m.id} label={<span className="font-medium">{m.name}</span>} hint={m.description}>
      {m.progress !== null ? (
        <span className="flex items-center gap-3">
          <Progress fraction={m.progress} label={`${m.name} download`} className="w-36" />
          <span className="text-soft tabular-nums">{m.progress >= 0.999 ? "Unpacking..." : `${Math.floor(m.progress * 100)}%`}</span>
          <Button variant="quiet" size="sm" onClick={() => void call("model.cancel", { id: m.id })}>Cancel</Button>
        </span>
      ) : !m.installed ? (
        <Button onClick={() => void call("model.download", { id: m.id })}>Download ({m.megabytes} MB)</Button>
      ) : m.inUse ? (
        <span className="flex items-center gap-1.5 text-soft"><Check className="size-4 text-leaf" /> In use</span>
      ) : (
        <span className="flex gap-2">
          {m.isSpeech && <Button onClick={() => void attempt(call("model.use", { id: m.id }))} aria-label={`Use ${m.name}`}>Use</Button>}
          <Button
            variant="quiet" aria-label={`Remove ${m.name}`}
            onClick={async () => (await confirm(`Remove ${m.name}?`, "You can download it again.", "Remove")) && void attempt(call("model.remove", { id: m.id }))}
          >Remove</Button>
        </span>
      )}
    </Row>
  ))
}

function Ai({ s }: { s: Settings }) {
  const provider = s.providers.find((p) => p.id === s.aiProvider)
  const [key, setKey] = useState("")
  const [models, setModels] = useState<string[]>([])
  const [status, setStatus] = useState("")
  const [testing, setTesting] = useState(false)
  useEffect(() => {
    setKey("")
    setModels([])
    setStatus("")
  }, [s.aiProvider])

  const saveKey = async () => {
    if (!key) return
    await attempt(call("ai.key", { text: key }))
    setKey("")
  }
  const loadModels = async () => {
    if (models.length === 0) await call<string[]>("ai.models").then(setModels, (e: Error) => setStatus(e.message))
  }
  const test = async () => {
    await saveKey()
    setTesting(true)
    setStatus("Testing...")
    await call("ai.test").then(() => setStatus("It works."), (e: Error) => setStatus(e.message))
    setTesting(false)
  }

  return (
    <>
      <Row label="Provider">
        <Select value={s.aiProvider} options={[{ value: "", label: "None" }, ...s.providers.map((p) => ({ value: p.id, label: p.name }))]} onChange={(v) => set("aiProvider", v)} label="Provider" className="w-76" />
      </Row>
      {provider && (
        <div key={provider.id} className="animate-appear">
          {provider.showsKey && (
            <Row label="API key" hint={s.hasKey ? "Saved and encrypted. Type to replace it." : undefined}>
              <Input type="password" value={key} onChange={(e) => setKey(e.target.value)} onBlur={() => void saveKey()} placeholder={s.hasKey ? "••••••••••••" : ""} aria-label="API key" className="w-76" />
            </Row>
          )}
          {provider.showsUrl && <Row label="Server address"><Saved value={s.aiBaseUrl || provider.baseUrl} onSave={(v) => set("aiBaseUrl", v)} label="Server address" /></Row>}
          {provider.isCommand ? (
            <Row
              label="Command"
              hint="For example: claude -p. Claude Code and Codex run with their tools switched off, because transcripts can contain text from strangers. Any other command runs exactly as you type it, so only use one that cannot change files. Automatic summaries are off with this option."
            >
              <Saved value={s.aiCommand} onSave={(v) => set("aiCommand", v)} label="Command" />
            </Row>
          ) : (
            <Row label="Model">
              <Saved value={s.aiModel} onSave={(v) => set("aiModel", v)} onFocus={() => void loadModels()} label="Model" list="models" />
              <datalist id="models">{models.map((m) => <option key={m} value={m} />)}</datalist>
            </Row>
          )}
          <Row label="Polish each dictation before pasting" hint="Slower, because the AI answers first"><Switch checked={s.aiFormatDictation} onChange={(on) => set("aiFormatDictation", on)} label="Polish each dictation before pasting" /></Row>
          <Row label="Summarise new transcripts automatically"><Switch checked={s.aiAutoRunPrompts && !provider.isCommand} disabled={provider.isCommand} onChange={(on) => set("aiAutoRunPrompts", on)} label="Summarise new transcripts automatically" /></Row>
          <div className="mt-2 flex items-center gap-3">
            <Button onClick={() => void test()} disabled={testing}>Test connection</Button>
            <span className="readable text-soft" aria-live="polite">{status}</span>
          </div>
        </div>
      )}
    </>
  )
}

/** A text box that saves when you leave it. */
function Saved({ value, onSave, label, ...props }: { value: string; onSave: (value: string) => void; label: string; onFocus?: () => void; list?: string }) {
  const [text, setText] = useState(value)
  useEffect(() => setText(value), [value])
  return (
    <Input
      value={text} onChange={(e) => setText(e.target.value)} aria-label={label} className="w-76 shrink-0" {...props}
      onKeyDown={(e) => e.key === "Enter" && e.currentTarget.blur()} onBlur={() => text.trim() !== value && onSave(text)}
    />
  )
}
