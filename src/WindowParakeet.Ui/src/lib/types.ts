export type Kind = "file" | "url" | "meeting"
export type Status = "processing" | "completed" | "failed"
export type DictationState = "idle" | "recording" | "handsFree" | "transcribing"

export interface Model {
  id: string
  name: string
  description: string
  megabytes: number
  installed: boolean
  isSpeech: boolean
  inUse: boolean
  progress: number | null
}

export interface AppState {
  hasModel: boolean
  model: Model
  dictation: DictationState
  keys: { hold: string; handsFree: string; meeting: string }
  hasHold: boolean
  hasHandsFree: boolean
  hasMeetingKey: boolean
  meeting: { recording: boolean; paused: boolean; elapsed: number }
  hasAi: boolean
  keepsHistory: boolean
}

export interface Job {
  id: string
  title: string
  kind: Kind
  stage: string
  fraction: number | null
}

export interface Row {
  id: string
  title: string
  kind: Kind
  status: Status
  error: string | null
  isFavorite: boolean
  createdAt: string
  durationSeconds: number
  preview: string
}

/** Text, start and end in seconds. */
export type Word = [string, number, number]

export interface Paragraph {
  speaker: string | null
  start: number
  end: number
  words: Word[]
}

export interface Speaker {
  id: string
  name: string
  seconds: number
  isMe: boolean
}

export interface Transcript extends Omit<Row, "preview"> {
  sourceUrl: string | null
  notes: string
  speakerCount: number | null
  speakers: Speaker[]
  paragraphs: Paragraph[]
  hasMedia: boolean
  deletesRecording: boolean
  results: { id: string; promptName: string; content: string }[]
  chat: { id: string; isUser: boolean; content: string }[]
}

export interface Dictation {
  id: string
  text: string
  createdAt: string
  wordCount: number
  app: string | null
}

export interface Stats {
  count: number
  words: number
  wordsPerMinute: number
  streak: number
  days: { date: string; words: number }[]
}

export interface Prompt {
  id: string
  name: string
  content: string
  category: "transform" | "result"
  isBuiltIn: boolean
  autoRun: boolean
  shortcut: string | null
  keys: string
}

export interface CustomWord {
  id: string
  word: string
  replacement: string | null
  isEnabled: boolean
}

export interface Snippet {
  id: string
  trigger: string
  expansion: string
  isEnabled: boolean
  action: "return" | null
}

export interface Settings {
  holdToTalkKey: string
  handsFreeKey: string
  meetingKey: string
  cleanup: "raw" | "clean"
  insertionStyle: "sentence" | "inline"
  spokenPunctuation: boolean
  removeUm: boolean
  keepDictationHistory: boolean
  playSounds: boolean
  microphoneId: string
  recordMicrophone: boolean
  recordSystemAudio: boolean
  detectSpeakers: boolean
  aiProvider: string
  aiModel: string
  aiBaseUrl: string
  aiCommand: string
  aiFormatDictation: boolean
  aiAutoRunPrompts: boolean
  labels: { hold: string; handsFree: string; meeting: string }
  conflicts: string[]
  hasKey: boolean
  providers: { id: string; name: string; baseUrl: string; showsKey: boolean; showsUrl: boolean; isCommand: boolean }[]
  startsWithWindows: boolean
  version: string
}

export interface LiveLine {
  id: number
  start: number
  speaker: string
  text: string
  isFinal: boolean
}

export interface Meeting {
  title: string
  notes: string
  people: number | null
  paused: boolean
  elapsed: number
  hasMicrophone: boolean
  hasSystem: boolean
  lines: LiveLine[]
  quick: { label: string; prompt: string }[]
}
