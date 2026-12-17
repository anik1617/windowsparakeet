// Based on the dialog from shadcn/ui (https://ui.shadcn.com), MIT License, Copyright (c) 2023 shadcn.
import { AnimatePresence, motion } from "motion/react"
import { Dialog as Radix } from "radix-ui"
import { useEffect, useState, type ReactNode } from "react"
import { Button } from "@/components/cult/texture-button"
import { Cancelled, call } from "@/lib/host"
import { Input, TextArea } from "./fields"

interface Field {
  label: string
  value: string
  long?: boolean
}

interface Request {
  title: string
  body?: ReactNode
  action: string
  danger?: boolean
  fields: Field[]
  done: (values: string[] | null) => void
}

let open: ((request: Request) => void) | undefined

/** Asks for one or more short texts. Gives null when cancelled. */
export const ask = (title: string, action: string, ...fields: Field[]) =>
  new Promise<string[] | null>((done) => open?.({ title, action, fields, done }))

export const confirm = (title: string, body: ReactNode, action: string, danger = true) =>
  new Promise<boolean>((done) => open?.({ title, body, action, danger, fields: [], done: (values) => done(values !== null) }))

/** Shows a short message in the same pill that dictation uses. */
export const notify = (text: string) => void call("notice", { text })

/** Runs a request and shows what went wrong, if anything. Gives undefined when it did not work. */
export async function attempt<T>(work: Promise<T>): Promise<T | undefined> {
  try {
    return await work
  } catch (error) {
    if (!(error instanceof Cancelled)) notify((error as Error).message)
    return undefined
  }
}

/** Put this once in each window. */
export function Dialogs() {
  const [request, setRequest] = useState<Request | null>(null)
  const [values, setValues] = useState<string[]>([])
  useEffect(() => {
    open = (next) => {
      setValues(next.fields.map((f) => f.value))
      setRequest(next)
    }
  }, [])
  const close = (result: string[] | null) => {
    request?.done(result)
    setRequest(null)
  }

  return (
    <Radix.Root open={request !== null} onOpenChange={(isOpen) => !isOpen && close(null)}>
      <AnimatePresence>
        {request && (
          <Radix.Portal forceMount>
            <Radix.Overlay asChild forceMount>
              <motion.div className="fixed inset-0 z-40 bg-shade/75" initial={{ opacity: 0 }} animate={{ opacity: 1 }} exit={{ opacity: 0 }} transition={{ duration: 0.15 }} />
            </Radix.Overlay>
            <div className="pointer-events-none fixed inset-0 z-50 grid place-items-center p-6">
              <Radix.Content asChild forceMount aria-describedby={undefined}>
                <motion.form
                  className="grain pointer-events-auto w-full max-w-md rounded-panel border border-line bg-panel p-5 shadow-[0_24px_60px_rgb(0_0_0/0.5)] outline-none"
                  initial={{ opacity: 0, scale: 0.96, y: 8 }} animate={{ opacity: 1, scale: 1, y: 0 }} exit={{ opacity: 0, scale: 0.98, transition: { duration: 0.1 } }}
                  transition={{ type: "spring", bounce: 0.2, duration: 0.3 }}
                  onSubmit={(e) => {
                    e.preventDefault()
                    close(values)
                  }}
                >
                  <Radix.Title className="text-lg font-semibold">{request.title}</Radix.Title>
                  {request.body && <div className="mt-2 text-soft">{request.body}</div>}
                  {request.fields.map((f, i) => {
                    const shared = {
                      value: values[i] ?? "", autoFocus: i === 0, className: "mt-1",
                      onFocus: (e: { target: { select(): void } }) => e.target.select(),
                      onChange: (e: { target: { value: string } }) => setValues(values.map((v, n) => (n === i ? e.target.value : v))),
                    }
                    return (
                      <label key={f.label} className="mt-4 block text-[14px] text-soft">
                        {f.label}
                        {f.long ? <TextArea rows={4} {...shared} /> : <Input {...shared} />}
                      </label>
                    )
                  })}
                  <div className="mt-6 flex justify-end gap-2">
                    <Button variant="quiet" onClick={() => close(null)}>Cancel</Button>
                    <Button type="submit" variant={request.danger ? "record" : "primary"} autoFocus={request.fields.length === 0}>{request.action}</Button>
                  </div>
                </motion.form>
              </Radix.Content>
            </div>
          </Radix.Portal>
        )}
      </AnimatePresence>
    </Radix.Root>
  )
}
