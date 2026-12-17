import { useCallback, useEffect, useRef, useState } from "react"

/** The connection to the Windows app. Method and event names match Api.cs. */

interface WebView {
  postMessage(message: unknown): void
  postMessageWithAdditionalObjects(message: unknown, objects: ArrayLike<unknown>): void
  addEventListener(type: "message", handler: (event: MessageEvent) => void): void
}

const webview = (window as unknown as { chrome: { webview: WebView } }).chrome.webview
const waiting = new Map<number, { resolve: (value: never) => void; reject: (error: Error) => void }>()
const listeners = new Map<string, Set<(data: never) => void>>()
let nextId = 1

export class Cancelled extends Error {}

webview.addEventListener("message", ({ data }) => {
  if (data.name) {
    listeners.get(data.name)?.forEach((handler) => handler(data.data as never))
    return
  }
  const request = waiting.get(data.id)
  waiting.delete(data.id)
  if (data.cancelled) request?.reject(new Cancelled("Cancelled"))
  else if (data.error) request?.reject(new Error(data.error))
  else request?.resolve(data.result as never)
})

export function call<T = void>(method: string, args: object = {}, files?: ArrayLike<File>): Promise<T> {
  const id = nextId++
  return new Promise<T>((resolve, reject) => {
    waiting.set(id, { resolve, reject })
    if (files) webview.postMessageWithAdditionalObjects({ id, method, args }, files)
    else webview.postMessage({ id, method, args })
  })
}

export function listen<T>(name: string, handler: (data: T) => void): () => void {
  const handlers = listeners.get(name) ?? new Set()
  listeners.set(name, handlers)
  handlers.add(handler)
  return () => void handlers.delete(handler)
}

export function useEvent<T>(name: string, handler: (data: T) => void) {
  const latest = useRef(handler)
  latest.current = handler
  useEffect(() => listen<T>(name, (data) => latest.current(data)), [name])
}

/** Loads something from the app, and again whenever one of the named events says it may have changed. */
export function useHost<T>(method: string, args: object = {}, events: string[] = []): [T | undefined, () => Promise<void>] {
  const [data, setData] = useState<T>()
  const key = JSON.stringify(args)
  const turn = useRef(0)
  const load = useCallback(() => {
    const mine = ++turn.current
    // An older answer that arrives late must not replace a newer one.
    return call<T>(method, JSON.parse(key)).then((value) => void (mine === turn.current && setData(value)), () => {})
  }, [method, key])
  const watched = events.join()
  useEffect(() => {
    void load()
    let timer = 0
    const soon = () => {
      clearTimeout(timer)
      timer = window.setTimeout(load, 60)
    }
    const stops = watched ? watched.split(",").map((name) => listen(name, soon)) : []
    return () => {
      clearTimeout(timer)
      stops.forEach((stop) => stop())
    }
  }, [load, watched])
  return [data, load]
}

/** An AI answer that is written while you watch. Leaving the page stops it. */
export function useStream() {
  const [text, setText] = useState<string | null>(null)
  const current = useRef<string | null>(null)
  const stop = useCallback(() => {
    if (current.current) void call("stream.cancel", { stream: current.current })
  }, [])
  useEffect(() => stop, [stop])
  useEvent<{ stream: string; text: string }>("text", (data) => data.stream === current.current && setText(data.text))

  /** @param reload Fetches the saved answer, so that it replaces the live one without a flicker. */
  const run = useCallback(async (method: string, args: object, reload?: () => Promise<void>) => {
    const stream = crypto.randomUUID()
    current.current = stream
    setText("")
    try {
      await call(method, { ...args, stream })
      await reload?.()
    } finally {
      current.current = null
      setText(null)
    }
  }, [])
  return { text, isRunning: text !== null, run, stop }
}

export const mediaUrl = (id: string, converted = false) =>
  `https://media.windowparakeet.example/${id}${converted ? "?converted" : ""}`
