import { Plus } from "lucide-react"
import { motion } from "motion/react"
import { useEffect, useState } from "react"
import { Tabs } from "@/components/cult/tabs"
import { Button } from "@/components/cult/texture-button"
import { Page } from "@/components/parts"
import { ShortcutButton } from "@/components/shortcut"
import { attempt, confirm, notify } from "@/components/ui/dialogs"
import { Input, Row, Switch, TextArea } from "@/components/ui/fields"
import { call, useHost } from "@/lib/host"
import type { Prompt } from "@/lib/types"
import { cn } from "@/lib/utils"

type Category = Prompt["category"]

const about: Record<Category, string> = {
  transform: "Select text in any app and press the shortcut. The AI rewrites it in place.",
  result: "Run these on a transcript to get summaries, action items and more.",
}

export function PromptsPage({ hasAi }: { hasAi: boolean }) {
  const [category, setCategory] = useState<Category>("transform")
  const content = (c: Category) => (
    <>
      <p className="mb-4 text-soft">{about[c]}{!hasAi && " Choose an AI provider in Settings first."}</p>
      <Editor category={c} />
    </>
  )
  return (
    <Page title="AI prompts" fill>
      <Tabs
        className="flex-1" value={category} onChange={(c) => setCategory(c as Category)}
        tabs={[
          { id: "transform", label: "Transforms", content: content("transform") },
          { id: "result", label: "Transcript prompts", content: content("result") },
        ]}
      />
    </Page>
  )
}

const blank = (category: Category): Prompt => ({ id: "", name: "", content: "", category, isBuiltIn: false, autoRun: false, shortcut: null, keys: "None" })

function Editor({ category }: { category: Category }) {
  const [prompts, reload] = useHost<Prompt[]>("prompts", { category })
  const [selected, setSelected] = useState<string | null>(null) // "" is a new one that has not been saved
  const saved = selected === "" ? blank(category) : (prompts?.find((p) => p.id === selected) ?? prompts?.[0])
  const [draft, setDraft] = useState<Prompt>()
  useEffect(() => setDraft(saved), [saved?.id, prompts])
  if (!prompts || !draft || !saved) return null

  const isChanged = draft.name !== saved.name || draft.content !== saved.content || draft.autoRun !== saved.autoRun || draft.shortcut !== saved.shortcut
  const choose = async (id: string) => {
    if (isChanged && !(await confirm("Leave without saving?", `Your changes to "${draft.name || "New prompt"}" are lost.`, "Leave"))) return
    setSelected(id)
  }
  const done = (result?: { id: string; clash: boolean }) => {
    if (!result) return
    setSelected(result.id)
    void reload()
    notify(result.clash ? "Saved, but another feature already uses that shortcut." : "Saved.")
  }
  const save = async () => done(await attempt(call("prompt.save", { ...draft, id: draft.id || null })))
  const restore = async () => {
    if (await confirm(`Restore the original "${saved.name}"?`, "Your changes to it are lost.", "Restore")) done(await attempt(call("prompt.restore", { id: saved.id })))
  }
  const remove = async () => {
    if (!(await confirm(`Delete "${saved.name}"?`, "This cannot be undone.", "Delete"))) return
    await attempt(call("prompt.delete", { id: saved.id }))
    setSelected(null)
    void reload()
  }

  return (
    <div className="grid min-h-0 flex-1 grid-cols-[210px_minmax(0,1fr)] gap-7 pb-6">
      <div className="flex min-h-0 flex-col gap-2">
        <ul className="min-h-0 flex-1 overflow-y-auto">
          {prompts.map((p) => (
            <li key={p.id}>
              <button
                type="button" onClick={() => void choose(p.id)} aria-current={p.id === draft.id || undefined}
                className={cn("relative w-full rounded-lg px-3 py-1.5 text-left transition-colors", p.id === draft.id ? "text-text" : "text-soft hover:text-text")}
              >
                {p.id === draft.id && <motion.span layoutId={`prompt-${category}`} className="absolute inset-0 rounded-lg bg-raised" transition={{ type: "spring", bounce: 0.15, duration: 0.35 }} />}
                <span className="relative block truncate">{p.name}</span>
                {p.shortcut && <span className="relative block truncate text-[13px] text-soft">{p.keys}</span>}
              </button>
            </li>
          ))}
        </ul>
        <Button onClick={() => void choose("")}><Plus /> New prompt</Button>
      </div>

      <form
        className="flex min-h-0 flex-col"
        onSubmit={(e) => {
          e.preventDefault()
          void save()
        }}
      >
        <label className="text-[14px] text-soft">
          Name
          <Input value={draft.name} maxLength={80} onChange={(e) => setDraft({ ...draft, name: e.target.value })} className="mt-1 text-[15px]" />
        </label>
        <div className="my-2">
          {category === "transform" ? (
            <Row label="Shortcut">
              <ShortcutButton name="Shortcut" shown={draft.keys} onChange={(shortcut, keys) => setDraft((d) => d && { ...d, shortcut, keys })} />
            </Row>
          ) : (
            <Row label="Run automatically on every new transcript">
              <Switch checked={draft.autoRun} onChange={(autoRun) => setDraft({ ...draft, autoRun })} label="Run automatically on every new transcript" />
            </Row>
          )}
        </div>
        <label className="flex min-h-0 flex-1 flex-col text-[14px] text-soft">
          Instructions
          <TextArea value={draft.content} onChange={(e) => setDraft({ ...draft, content: e.target.value })} className="mt-1 min-h-32 flex-1 text-[15px]" />
        </label>
        <div className="mt-4 flex gap-2">
          <Button type="submit" variant="primary" disabled={!isChanged || !draft.name.trim() || !draft.content.trim()}>Save</Button>
          {draft.id && (saved.isBuiltIn ? <Button variant="quiet" onClick={() => void restore()}>Restore original</Button> : <Button variant="quiet" onClick={() => void remove()}>Delete</Button>)}
        </div>
      </form>
    </div>
  )
}
