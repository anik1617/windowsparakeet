import { ArrowRight, CornerDownLeft, Pencil, Plus, Trash2 } from "lucide-react"
import { AnimatePresence, motion } from "motion/react"
import { useState, type ReactNode } from "react"
import { Tabs } from "@/components/cult/tabs"
import { TextureCard } from "@/components/cult/texture-card"
import { Button } from "@/components/cult/texture-button"
import { Page } from "@/components/parts"
import { ask, attempt, confirm } from "@/components/ui/dialogs"
import { Input, Switch } from "@/components/ui/fields"
import { call, useHost } from "@/lib/host"
import type { CustomWord, Snippet } from "@/lib/types"

interface Vocabulary {
  words: CustomWord[]
  snippets: Snippet[]
}

export function VocabularyPage() {
  const [tab, setTab] = useState("words")
  const [data] = useHost<Vocabulary>("vocabulary", {}, ["library"])
  if (!data) return null

  const editWord = async (w?: CustomWord) => {
    const values = await ask(
      w ? "Edit word" : "Add word", "Save",
      { label: "When this is heard", value: w?.word ?? "" }, { label: "Write this (leave empty to only fix capitals)", value: w?.replacement ?? "" }
    )
    if (values) void attempt(call("word.save", { id: w?.id ?? null, word: values[0], replacement: values[1], isEnabled: w?.isEnabled ?? true }))
  }
  const saveSnippet = (s: Snippet | undefined, trigger: string, expansion: string, action: "return" | null) =>
    void attempt(call("snippet.save", { id: s?.id ?? null, trigger, expansion, isEnabled: s?.isEnabled ?? true, action }))
  const editSnippet = async (s?: Snippet) => {
    const values = await ask(s ? "Edit snippet" : "Add snippet", "Save", { label: "When you say", value: s?.trigger ?? "" }, { label: "Insert this", value: s?.expansion ?? "", long: true })
    if (values) saveSnippet(s, values[0]!, values[1]!, null)
  }
  const editAction = async (s?: Snippet) => {
    const values = await ask("Voice Return", "Save", { label: "Press Enter when I finish with", value: s?.trigger ?? "press return" })
    if (values) saveSnippet(s, values[0]!, "", "return")
  }
  const remove = async (method: string, id: string, name: string) => {
    if (await confirm(`Delete "${name}"?`, "This cannot be undone.", "Delete")) void attempt(call(method, { id }))
  }

  const snippetRows = (isAction: boolean, edit: (s: Snippet) => Promise<void>, to: (s: Snippet) => ReactNode) =>
    data.snippets.filter((s) => (s.action !== null) === isAction).map((s) => (
      <Entry
        key={s.id} from={s.trigger} to={to(s)} enabled={s.isEnabled} onToggle={(isEnabled) => void call("snippet.save", { ...s, isEnabled })}
        onEdit={() => void edit(s)} onDelete={() => void remove("snippet.delete", s.id, s.trigger)}
      />
    ))

  return (
    <Page title="Vocabulary" fill>
      <Tabs
        className="flex-1" value={tab} onChange={setTab}
        tabs={[
          {
            id: "words", label: "Words",
            content: (
              <List about="Fix names and terms that are often misheard or wrongly capitalised." add="Add word" onAdd={() => void editWord()}>
                {data.words.map((w) => (
                  <Entry
                    key={w.id} from={w.word} to={w.replacement || w.word} enabled={w.isEnabled} onToggle={(isEnabled) => void call("word.save", { ...w, isEnabled })}
                    onEdit={() => void editWord(w)} onDelete={() => void remove("word.delete", w.id, w.word)}
                  />
                ))}
              </List>
            ),
          },
          {
            id: "snippets", label: "Snippets",
            content: (
              <List about="Say a short phrase to insert longer text, like an address or a signature." add="Add snippet" onAdd={() => void editSnippet()}>
                {snippetRows(false, editSnippet, (s) => s.expansion.replace(/\s*\n\s*/g, " / "))}
              </List>
            ),
          },
          {
            id: "actions", label: "Voice Return",
            content: (
              <List about="End a dictation with one of these phrases to press Enter afterwards, for example to send a message." add="Add phrase" onAdd={() => void editAction()}>
                {snippetRows(true, editAction, () => <span className="inline-flex items-center gap-1.5"><CornerDownLeft className="size-4" /> Enter</span>)}
              </List>
            ),
          },
        ]}
      />
      <TryIt version={data} />
    </Page>
  )
}

function List({ about, add, onAdd, children }: { about: string; add: string; onAdd: () => void; children: ReactNode }) {
  return (
    <>
      <div className="mb-3 flex items-center justify-between gap-6">
        <p className="text-soft">{about}</p>
        <Button onClick={onAdd}><Plus /> {add}</Button>
      </div>
      <ul className="min-h-0 flex-1 space-y-1.5 overflow-y-auto pb-4">
        <AnimatePresence initial={false} mode="popLayout">{children}</AnimatePresence>
      </ul>
    </>
  )
}

interface EntryProps {
  from: string
  to: ReactNode
  enabled: boolean
  onToggle: (on: boolean) => void
  onEdit: () => void
  onDelete: () => void
}

function Entry({ from, to, enabled, onToggle, onEdit, onDelete }: EntryProps) {
  return (
    <motion.li
      layout="position" initial={{ opacity: 0, y: -8 }} animate={{ opacity: 1, y: 0 }} exit={{ opacity: 0, x: 24 }} transition={{ type: "spring", bounce: 0, duration: 0.3 }}
      className="flex items-center gap-4 rounded-xl bg-panel py-2 pr-2 pl-4"
    >
      <Switch checked={enabled} onChange={onToggle} label={`Use ${from}`} />
      <div className={`flex min-w-0 flex-1 items-center gap-3 transition-opacity ${enabled ? "" : "opacity-50"}`}>
        <span className="max-w-[45%] truncate font-semibold">{from}</span>
        <ArrowRight aria-label="becomes" className="size-4 shrink-0 text-soft" />
        <span className="truncate">{to}</span>
      </div>
      <div className="flex">
        <Button variant="quiet" size="icon" aria-label={`Edit ${from}`} title="Edit" onClick={onEdit}><Pencil /></Button>
        <Button variant="quiet" size="icon" aria-label={`Delete ${from}`} title="Delete" onClick={onDelete}><Trash2 /></Button>
      </div>
    </motion.li>
  )
}

function TryIt({ version }: { version: Vocabulary }) {
  const [text, setText] = useState("")
  // The version is part of the request only so that the answer refreshes when the vocabulary changes.
  const [result] = useHost<{ text: string; pressesEnter: boolean }>("vocabulary.try", { text, version })
  return (
    <TextureCard className="py-4" style={{ marginBlock: "12px 24px" }}>
      <div className="flex items-center gap-4">
        <span className="shrink-0 font-semibold">Try it</span>
        <Input value={text} onChange={(e) => setText(e.target.value)} placeholder="Type what you would say" aria-label="Text to try" />
      </div>
      <p className="readable mt-2.5 min-h-6 text-soft" aria-live="polite">
        {text ? <><span className="text-text">{result?.text}</span>{result?.pressesEnter && " (then presses Enter)"}</> : "The cleaned-up text appears here."}
      </p>
    </TextureCard>
  )
}
