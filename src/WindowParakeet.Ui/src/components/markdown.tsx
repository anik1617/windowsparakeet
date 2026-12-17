import { Fragment, type ReactNode } from "react"

/**
 * Shows the Markdown that AI answers use: headings, lists, bold, italics and code. It only ever makes text elements,
 * never raw HTML, because answers can repeat anything that was said in a recording.
 */
export function Markdown({ text }: { text: string }) {
  return <div className="readable space-y-2 leading-relaxed">{text.split(/\r?\n/).map((line, i) => <Line key={i} line={line.trimEnd()} />)}</div>
}

function Line({ line }: { line: string }) {
  if (!line.trim() || /^\s*(-{3,}|\*{3,})$/.test(line)) return null
  const heading = /^(#{1,6})\s+(.*)$/.exec(line)
  if (heading) return <p className={`pt-2 font-semibold ${heading[1]!.length === 1 ? "text-xl" : heading[1]!.length === 2 ? "text-lg" : "text-base"}`}>{inline(heading[2]!)}</p>
  const item = /^(\s*)([-*+]|\d+[.)])\s+(.*)$/.exec(line)
  if (item)
    return (
      <div className="flex gap-2.5" style={{ paddingLeft: item[1]!.length * 8 }}>
        <span className="min-w-3 shrink-0 text-soft">{/\d/.test(item[2]!) ? item[2] : "•"}</span>
        <span>{inline(item[3]!)}</span>
      </div>
    )
  return <p>{inline(line)}</p>
}

function inline(text: string): ReactNode {
  const parts: ReactNode[] = []
  let at = 0
  for (const match of text.matchAll(/\*\*(.+?)\*\*|(?<![\w*])\*(?!\s)(.+?)\*(?![\w*])|`([^`]+)`/g)) {
    parts.push(text.slice(at, match.index))
    if (match[1]) parts.push(<strong className="font-semibold">{match[1]}</strong>)
    else if (match[2]) parts.push(<em>{match[2]}</em>)
    else parts.push(<code className="rounded bg-shade px-1 py-0.5 text-[0.92em]">{match[3]}</code>)
    at = match.index + match[0].length
  }
  parts.push(text.slice(at))
  return parts.map((part, i) => <Fragment key={i}>{part}</Fragment>)
}
